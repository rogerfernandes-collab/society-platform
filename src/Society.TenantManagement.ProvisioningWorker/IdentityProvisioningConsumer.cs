using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Society.TenantManagement.Infrastructure.Identity;
using Society.TenantManagement.Infrastructure.Provisioning;

namespace Society.TenantManagement.ProvisioningWorker;

internal sealed class KeycloakIdentityProvisioner(HttpClient http, IConfiguration config)
{
    public async Task<(string Subject, bool Created)> EnsureUserAsync(Guid invitation, string email, string first, string last, string password, CancellationToken ct)
    {
        var tokenUrl = config["IdentityProvisioning:TokenUrl"] ?? throw new InvalidOperationException();
        var client = config["IdentityProvisioning:ClientId"] ?? throw new InvalidOperationException();
        var secret = config["IdentityProvisioning:ClientSecret"] ?? throw new InvalidOperationException();
        var usersUrl = config["IdentityProvisioning:UsersUrl"]?.TrimEnd('/') ?? throw new InvalidOperationException();
        using var tokenResponse = await http.PostAsync(tokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        { ["grant_type"] = "client_credentials", ["client_id"] = client, ["client_secret"] = secret }), ct);
        tokenResponse.EnsureSuccessStatusCode();
        using var tokenJson = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(ct));
        var token = tokenJson.RootElement.GetProperty("access_token").GetString() ?? throw new InvalidOperationException();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var search = await http.GetAsync(usersUrl + "?exact=true&email=" + Uri.EscapeDataString(email), ct);
        search.EnsureSuccessStatusCode();
        using var users = JsonDocument.Parse(await search.Content.ReadAsStringAsync(ct));
        var matches = users.RootElement.EnumerateArray().Where(u =>
            u.TryGetProperty("email", out var e) && string.Equals(e.GetString(), email, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length > 1) throw new InvalidOperationException("Ambiguous identity.");
        if (matches.Length == 1)
        {
            var user = matches[0];
            var owned = user.TryGetProperty("attributes", out var attrs) && attrs.TryGetProperty("society_provisioning_id", out var marker)
                && marker.ValueKind == JsonValueKind.Array && marker.EnumerateArray().Any(x => x.GetString() == invitation.ToString());
            var verified = user.TryGetProperty("emailVerified", out var verifiedValue) && verifiedValue.GetBoolean();
            if (!owned && !verified) throw new InvalidOperationException("Existing identity needs manual verification.");
            return (user.GetProperty("id").GetString() ?? throw new InvalidOperationException(), owned);
        }
        using var response = await http.PostAsJsonAsync(usersUrl, new
        {
            username = email, email, firstName = first, lastName = last, enabled = true, emailVerified = false,
            requiredActions = new[] { "UPDATE_PASSWORD" },
            credentials = new[] { new { type = "password", value = password, temporary = true } },
            attributes = new Dictionary<string, string[]> { ["society_provisioning_id"] = [invitation.ToString()] }
        }, ct);
        // Never reset an existing user's password, including on a concurrent create conflict.
        response.EnsureSuccessStatusCode();
        return (response.Headers.Location?.Segments.Last().TrimEnd('/') ?? throw new InvalidOperationException(), true);
    }
}

internal sealed class IdentityProvisioningConsumer(NpgsqlDataSource db, IConfiguration config, InitialPasswordProtector protector,
    KeycloakIdentityProvisioner keycloak, ILogger<IdentityProvisioningConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var connection = await ProvisioningBroker.ConnectAsync(config, ct);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
                await IdentityProvisioningBroker.DeclareAsync(channel, ct);
                await channel.BasicQosAsync(0, 1, false, ct);
                var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                channel.ChannelShutdownAsync += (_, _) => { stopped.TrySetResult(); return Task.CompletedTask; };
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    try
                    {
                        var message = ProvisioningBroker.Parse(delivery.Body.Span);
                        if (message is null) { await channel.BasicRejectAsync(delivery.DeliveryTag, false, ct); return; }
                        await ProcessAsync(message.MessageId, ct);
                        await channel.BasicAckAsync(delivery.DeliveryTag, false, ct);
                    }
                    catch (Exception)
                    {
                        logger.LogWarning("Identity provisioning delivery interrupted. Reconnecting for redelivery.");
                        stopped.TrySetResult();
                    }
                };
                await channel.BasicConsumeAsync(IdentityProvisioningBroker.Queue, false, consumer, ct);
                await stopped.Task.WaitAsync(ct);
                if (!ct.IsCancellationRequested) await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception)
            {
                logger.LogWarning("Identity provisioning consumer unavailable.");
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
        }
    }

    private async Task ProcessAsync(Guid id, CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        string email, first, last, encrypted;
        int attempts;
        await using (var claim = new NpgsqlCommand("""
            SELECT i.email,j.first_name,j.last_name,j.encrypted_password,j.attempts
            FROM identity_provisioning_outbox j JOIN tenant_invitations i USING(invitation_id)
            JOIN tenants t ON t.tenant_id=j.tenant_id JOIN tenant_statuses s USING(tenant_status_id)
            WHERE j.invitation_id=@id AND j.completed_at IS NULL AND j.failed_at IS NULL
              AND j.next_attempt_at <= now() AND i.invitation_state=1 AND s.code <> 'disabled'
            FOR UPDATE OF j, i
            """, connection, tx))
        {
            claim.Parameters.AddWithValue("id", id);
            await using var reader = await claim.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) return;
            email = reader.GetString(0); first = reader.GetString(1); last = reader.GetString(2);
            encrypted = reader.GetString(3); attempts = reader.GetInt32(4);
        }
        if (!await ProcessedMessageInbox.TryClaimAsync(connection, tx, id, "identity-provisioning", ct)) return;
        string? subject = null;
        bool created = false;
        try
        {
            var password = protector.Unprotect(id, encrypted);
            (subject, created) = await keycloak.EnsureUserAsync(id, email, first, last, password, ct);
        }
        catch (HttpRequestException ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Identity provisioning HTTP failure {Status} for invitation {InvitationId}.", ex.StatusCode, id);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Identity provisioning failed with {ErrorType} for invitation {InvitationId}.", ex.GetType().Name, id);
        }
        if (subject is not null)
        {
            await using var complete = new NpgsqlCommand("""
                UPDATE tenant_invitations SET provisioned_subject=@subject WHERE invitation_id=@id;
                UPDATE identity_provisioning_outbox SET completed_at=now(), encrypted_password=NULL, identity_created=@created WHERE invitation_id=@id
                """, connection, tx);
            complete.Parameters.AddWithValue("subject", subject); complete.Parameters.AddWithValue("id", id); complete.Parameters.AddWithValue("created", created);
            await complete.ExecuteNonQueryAsync(ct);
        }
        else
        {
            await ProcessedMessageInbox.ReleaseAsync(connection, tx, id, ct);
            await using var fail = new NpgsqlCommand("""
                UPDATE identity_provisioning_outbox SET attempts=attempts+1, published_at=NULL,
                  next_attempt_at=now()+interval '30 seconds',
                  failed_at=CASE WHEN attempts+1 >= 5 THEN now() ELSE NULL END,
                  encrypted_password=CASE WHEN attempts+1 >= 5 THEN NULL ELSE encrypted_password END
                WHERE invitation_id=@id
                """, connection, tx);
            fail.Parameters.AddWithValue("id", id); await fail.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }
}

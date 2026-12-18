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
using Society.TenantManagement.Application.Provisioning;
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
                await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
                await IdentityProvisioningBroker.DeclareAsync(channel, ct);
                await channel.BasicQosAsync(0, 1, false, ct);
                var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                channel.ChannelShutdownAsync += (_, _) => { stopped.TrySetResult(); return Task.CompletedTask; };
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    try
                    {
                        await DeliveryHandling.HandleAsync(channel, delivery, IdentityProvisioningBroker.Queue, async () =>
                        {
                            var message = ProvisioningBroker.Parse(delivery.Body.Span);
                            return message is null || await ProcessAsync(message.MessageId, ct);
                        }, ct);
                    }
                    catch (Exception)
                    {
                        logger.LogWarning("Identity provisioning delivery interrupted. Reconnecting for redelivery.");
                        stopped.TrySetResult();
                    }                };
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

    private async Task<bool> ProcessAsync(Guid id, CancellationToken ct)
    {
        await using var execution = await Society.TenantManagement.Infrastructure.Persistence.MessageExecutionLock
            .TryAcquireAsync(db, id, 202, ct);
        string email, first, last, encrypted;
        int attempts;
        await using (var claim = db.CreateCommand("""
            SELECT i.email,j.first_name,j.last_name,j.encrypted_password,j.attempts
            FROM identity_provisioning_outbox j JOIN tenant_invitations i USING(invitation_id)
            JOIN tenants t ON t.tenant_id=j.tenant_id JOIN tenant_statuses s USING(tenant_status_id)
            WHERE j.invitation_id=@id AND j.completed_at IS NULL AND j.failed_at IS NULL
              AND j.next_attempt_at <= now() AND i.invitation_state=1 AND s.code <> 'disabled'
            """))
        {
            claim.Parameters.AddWithValue("id", id);
            await using var reader = await claim.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                await reader.DisposeAsync();
                await using var failed = db.CreateCommand(
                    "SELECT EXISTS(SELECT 1 FROM identity_provisioning_outbox WHERE invitation_id=@id AND failed_at IS NOT NULL)");
                failed.Parameters.AddWithValue("id", id);
                return (bool)(await failed.ExecuteScalarAsync(ct) ?? false);
            }
            email = reader.GetString(0); first = reader.GetString(1); last = reader.GetString(2);
            encrypted = reader.GetString(3); attempts = reader.GetInt32(4);
        }

        string? subject = null;
        bool created = false;
        bool permanent = false;
        try
        {
            var password = protector.Unprotect(id, encrypted);
            (subject, created) = await keycloak.EnsureUserAsync(id, email, first, last, password, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            permanent = ProvisioningFailure.IsPermanent(ex);
            logger.LogWarning("Identity provisioning failed with {ErrorType} for invitation {InvitationId}.", ex.GetType().Name, id);
        }

        var dead = permanent || MessageRetryPolicy.Exhausted(attempts + 1);
        var work = new Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork(db);
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var tx = lease.Transaction;
        if (subject is not null)
        {
            if (!await ProcessedMessageInbox.TryClaimAsync(connection, tx, id, "identity-provisioning", ct)) return false;
            await using var complete = new NpgsqlCommand("""
                UPDATE tenant_invitations SET provisioned_subject=@subject WHERE invitation_id=@id;
                UPDATE identity_provisioning_outbox SET completed_at=now(), encrypted_password=NULL, identity_created=@created WHERE invitation_id=@id
                """, connection, tx);
            complete.Parameters.AddWithValue("subject", subject); complete.Parameters.AddWithValue("id", id); complete.Parameters.AddWithValue("created", created);
            await complete.ExecuteNonQueryAsync(ct);
        }
        else
        {
            await using var fail = new NpgsqlCommand("""
                UPDATE identity_provisioning_outbox SET attempts=attempts+1, published_at=NULL,
                  next_attempt_at=now()+@delay,
                  failed_at=CASE WHEN @dead THEN now() ELSE NULL END,
                  encrypted_password=CASE WHEN @dead THEN NULL ELSE encrypted_password END
                WHERE invitation_id=@id
                """, connection, tx);
            fail.Parameters.AddWithValue("id", id);
            fail.Parameters.AddWithValue("dead", dead);
            fail.Parameters.AddWithValue("delay", MessageRetryPolicy.DelayAfter(attempts + 1));
            await fail.ExecuteNonQueryAsync(ct);
        }
        await lease.CommitAsync(ct);
        return subject is null && dead;
    }
}
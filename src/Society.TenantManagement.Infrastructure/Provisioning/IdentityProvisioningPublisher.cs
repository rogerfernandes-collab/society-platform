using System.Text.Json;
using Society.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;
using Society.TenantManagement.Infrastructure.Provisioning;

namespace Society.TenantManagement.Infrastructure.Identity;

public static class IdentityProvisioningBroker
{
    public const string Queue = "society.identity-provisioning.v1";
    public const string DeadQueue = Queue + ".dead";
    public static async Task DeclareAsync(IChannel channel, CancellationToken ct)
    {
        await channel.QueueDeclareAsync(DeadQueue, true, false, false, cancellationToken: ct);
        await channel.QueueDeclareAsync(Queue + ".dlq", true, false, false, cancellationToken: ct);
        await channel.QueueDeclareAsync(Queue, true, false, false,
            new Dictionary<string, object?> { ["x-dead-letter-exchange"] = "", ["x-dead-letter-routing-key"] = DeadQueue }, cancellationToken: ct);
    }
}

internal sealed class IdentityProvisioningPublisher(NpgsqlDataSource db, IConfiguration config, ILogger<IdentityProvisioningPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var connection = await ProvisioningBroker.ConnectAsync(config, ct);
                await using var channel = await connection.CreateChannelAsync(
                    new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
                await IdentityProvisioningBroker.DeclareAsync(channel, ct);
                while (!ct.IsCancellationRequested)
                    if (!await PublishOneAsync(channel, ct)) await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Identity provisioning publisher unavailable.");
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
        }
    }

    private async Task<bool> PublishOneAsync(IChannel channel, CancellationToken ct)
    {
        var work = new Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork(db);
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var tx = lease.Transaction;
        await using var claim = new NpgsqlCommand("""
            SELECT j.invitation_id, j.traceparent FROM identity_provisioning_outbox j
            JOIN tenant_invitations i USING(invitation_id) JOIN tenants t ON t.tenant_id=j.tenant_id
            JOIN tenant_statuses s USING(tenant_status_id)
            WHERE j.published_at IS NULL AND j.completed_at IS NULL AND j.failed_at IS NULL
              AND j.next_attempt_at <= now() AND i.invitation_state=1 AND s.code <> 'disabled'
            ORDER BY j.next_attempt_at LIMIT 1 FOR UPDATE OF j SKIP LOCKED
            """, connection, tx);
        Guid id;
        string? trace;
        await using (var reader = await claim.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct)) return false;
            id = reader.GetGuid(0);
            trace = reader.IsDBNull(1) ? null : reader.GetString(1);
        }
        using var activity = MessagingTelemetry.StartPublish(IdentityProvisioningBroker.Queue, trace);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.message.id", id.ToString());
        var body = JsonSerializer.SerializeToUtf8Bytes(new ProvisioningMessage(id));
        await channel.BasicPublishAsync("", IdentityProvisioningBroker.Queue, true,
            new BasicProperties { Persistent = true, ContentType = "application/json", MessageId = id.ToString(), Headers = MessagingTelemetry.Headers(trace) }, body, ct);
        await using var mark = new NpgsqlCommand("UPDATE identity_provisioning_outbox SET published_at=now() WHERE invitation_id=@id", connection, tx);
        mark.Parameters.AddWithValue("id", id);
        await mark.ExecuteNonQueryAsync(ct);
        await lease.CommitAsync(ct);
        return true;
    }
}

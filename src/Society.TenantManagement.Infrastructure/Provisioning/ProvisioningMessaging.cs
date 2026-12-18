using System.Text.Json;
using Society.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Society.TenantManagement.Application.Provisioning;

namespace Society.TenantManagement.Infrastructure.Provisioning;

internal sealed record ProvisioningMessage(Guid MessageId, int Version = 1);

internal static class ProvisioningBroker
{
    internal const string Queue = "society.tenant-provisioning.v1";
    internal const string DeadQueue = Queue + ".dead";

    internal static async Task<IConnection> ConnectAsync(IConfiguration config, CancellationToken ct)
    {
        var uri = config["Messaging:RabbitMqUri"] ?? throw new InvalidOperationException("RabbitMQ URI is required.");
        var factory = new ConnectionFactory { Uri = new Uri(uri), AutomaticRecoveryEnabled = false };
        return await factory.CreateConnectionAsync(cancellationToken: ct);
    }

    internal static async Task DeclareAsync(IChannel channel, CancellationToken ct)
    {
        await channel.QueueDeclareAsync(DeadQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(Queue + ".dlq", durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-dead-letter-exchange"] = "", ["x-dead-letter-routing-key"] = DeadQueue }, cancellationToken: ct);
    }

    internal static ProvisioningMessage? Parse(ReadOnlySpan<byte> body)
    {
        try
        {
            var message = JsonSerializer.Deserialize<ProvisioningMessage>(body);
            return message is { Version: 1 } && message.MessageId != Guid.Empty ? message : null;
        }
        catch (JsonException) { return null; }
    }
}

internal sealed class ProvisioningOutboxPublisher(NpgsqlDataSource db, IConfiguration config, ILogger<ProvisioningOutboxPublisher> logger) : BackgroundService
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
                await ProvisioningBroker.DeclareAsync(channel, ct);
                while (!ct.IsCancellationRequested)
                {
                    if (!await PublishOneAsync(channel, ct)) await Task.Delay(TimeSpan.FromSeconds(2), ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Provisioning outbox publisher unavailable. Will reconnect.");
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
        }
    }

    private async Task<bool> PublishOneAsync(IChannel channel, CancellationToken ct)
    {
        var work = new Society.TenantManagement.Infrastructure.Persistence.PostgresUnitOfWork(db);
        await using var lease = await work.OpenAsync(ct);
        var connection = lease.Connection;
        var transaction = lease.Transaction;
        await using var claim = new NpgsqlCommand("""
            SELECT o.message_id, o.traceparent FROM provisioning_outbox o
            JOIN tenants t USING(tenant_id) JOIN tenant_statuses s USING(tenant_status_id)
            WHERE o.dispatched_at IS NULL AND o.published_at IS NULL AND o.next_attempt_at <= now()
              AND t.accounting_provisioning_state=1 AND s.code <> 'disabled'
            ORDER BY o.created_at LIMIT 1 FOR UPDATE OF o SKIP LOCKED
            """, connection, transaction);
        Guid id;
        string? trace;
        await using (var reader = await claim.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct)) return false;
            id = reader.GetGuid(0);
            trace = reader.IsDBNull(1) ? null : reader.GetString(1);
        }
        using var activity = MessagingTelemetry.StartPublish(ProvisioningBroker.Queue, trace);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.message.id", id.ToString());
        var body = JsonSerializer.SerializeToUtf8Bytes(new ProvisioningMessage(id));
        var properties = new BasicProperties { Persistent = true, ContentType = "application/json", MessageId = id.ToString(), Headers = MessagingTelemetry.Headers(trace) };
        await channel.BasicPublishAsync("", ProvisioningBroker.Queue, mandatory: true, properties, body, ct);
        await using var mark = new NpgsqlCommand("UPDATE provisioning_outbox SET published_at=now() WHERE message_id=@id", connection, transaction);
        mark.Parameters.AddWithValue("id", id);
        await mark.ExecuteNonQueryAsync(ct);
        await lease.CommitAsync(ct);
        return true;
    }
}

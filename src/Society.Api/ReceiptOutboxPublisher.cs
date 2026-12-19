using System.Text.Json;
using Npgsql;
using RabbitMQ.Client;

namespace Society.Api;

public sealed class ReceiptOutboxPublisher(NpgsqlDataSource db, IConfiguration config, ILogger<ReceiptOutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var uri = config["RabbitMQ:Uri"];
        if (string.IsNullOrWhiteSpace(uri)) return;
        var queue = config["RabbitMQ:ReceiptQueue"] ?? "society.receipts";
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var connection = await new ConnectionFactory { Uri = new Uri(uri) }.CreateConnectionAsync(ct);
                await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled:true, publisherConfirmationTrackingEnabled:true),ct);
                await channel.QueueDeclareAsync(queue, durable:true, exclusive:false, autoDelete:false,
                    arguments:new Dictionary<string,object?> { ["x-dead-letter-exchange"]="", ["x-dead-letter-routing-key"]=queue+".dlq" }, cancellationToken:ct);
                await channel.QueueDeclareAsync(queue+".dlq",durable:true,exclusive:false,autoDelete:false,cancellationToken:ct);
                await using var conn = await db.OpenConnectionAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);
                var messages = new List<(Guid Tenant,Guid Message,Guid Batch)>();
                await using (var cmd = new NpgsqlCommand("SELECT tenant_id,message_id,receipt_id FROM receipt_outbox WHERE published_at IS NULL LIMIT 50 FOR UPDATE SKIP LOCKED",conn,tx))
                await using (var r = await cmd.ExecuteReaderAsync(ct))
                    while (await r.ReadAsync(ct)) messages.Add((r.GetGuid(0),r.GetGuid(1),r.GetGuid(2)));
                foreach (var m in messages)
                {
                    await channel.BasicPublishAsync("", queue, mandatory:true,
                        basicProperties:new BasicProperties { MessageId=m.Message.ToString(), Persistent=true },
                        body:JsonSerializer.SerializeToUtf8Bytes(new { tenantId=m.Tenant,messageId=m.Message,receiptId=m.Batch }), cancellationToken:ct);
                    await using var cmd = new NpgsqlCommand("UPDATE receipt_outbox SET published_at=now() WHERE tenant_id=@tenant AND message_id=@message",conn,tx);
                    cmd.Parameters.AddWithValue("tenant",m.Tenant); cmd.Parameters.AddWithValue("message",m.Message);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
                await tx.CommitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Receipt outbox publication failed; retrying."); }
            await Task.Delay(TimeSpan.FromSeconds(5),ct);
        }
    }
}

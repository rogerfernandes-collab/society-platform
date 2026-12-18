using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Society.TenantManagement.Application.Provisioning;
using Society.TenantManagement.Infrastructure.Provisioning;

namespace Society.TenantManagement.ProvisioningWorker;

internal static class DeliveryHandling
{
    public static async Task HandleAsync(IChannel channel, BasicDeliverEventArgs delivery, string queue,
        Func<Task<bool>> process, CancellationToken ct)
    {
        // true means the business operation has permanently failed.
        bool dead;
        try
        {
            dead = await process();
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            var attempt = delivery.BasicProperties.Headers?.TryGetValue("x-retry-attempt", out var value) == true
                && value is int number ? number : 0;
            if (ProvisioningFailure.IsPermanent(error) || MessageRetryPolicy.Exhausted(attempt + 1))
                dead = true;
            else
            {
                await Task.Delay(MessageRetryPolicy.DelayAfter(attempt + 1), ct);
                await PublishAsync(channel, queue, delivery, attempt + 1, ct);
                await channel.BasicAckAsync(delivery.DeliveryTag, false, ct);
                return;
            }
        }
        if (dead) await PublishAsync(channel, queue + ".dlq", delivery, 0, ct);
        await channel.BasicAckAsync(delivery.DeliveryTag, false, ct);
    }

    private static Task PublishAsync(IChannel channel, string destination, BasicDeliverEventArgs delivery, int attempt, CancellationToken ct)
    {
        var properties = new BasicProperties
        {
            Persistent = true, ContentType = delivery.BasicProperties.ContentType ?? "application/json",
            MessageId = delivery.BasicProperties.MessageId,
            Headers = new Dictionary<string, object?> { ["x-retry-attempt"] = attempt }
        };
        return channel.BasicPublishAsync("", destination, mandatory: true, properties, delivery.Body, ct).AsTask();
    }
}

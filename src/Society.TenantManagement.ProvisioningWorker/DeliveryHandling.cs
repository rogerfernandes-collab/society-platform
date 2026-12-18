using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Society.Observability;
using Society.TenantManagement.Application.Provisioning;
using Society.TenantManagement.Infrastructure.Provisioning;

namespace Society.TenantManagement.ProvisioningWorker;

internal static class DeliveryHandling
{
    public static async Task HandleAsync(IChannel channel, BasicDeliverEventArgs delivery, string queue,
        Func<Task<bool>> process, CancellationToken ct)
    {
        using var activity = MessagingTelemetry.StartConsume(queue, delivery.BasicProperties.Headers);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.message.id", delivery.BasicProperties.MessageId);
        // true means the business operation has permanently failed.
        bool dead;
        try
        {
            dead = await process();
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error, error.GetType().Name);
            var attempt = delivery.BasicProperties.Headers?.TryGetValue("x-retry-attempt", out var value) == true
                && value is int number ? number : 0;
            if (ProvisioningFailure.IsPermanent(error) || MessageRetryPolicy.Exhausted(attempt + 1))
                dead = true;
            else
            {
                await Task.Delay(MessageRetryPolicy.DelayAfter(attempt + 1), ct);
                await PublishAsync(channel, queue, delivery, attempt + 1, ct);
                MessagingTelemetry.Record(queue, "retry");
                await channel.BasicAckAsync(delivery.DeliveryTag, false, ct);
                return;
            }
        }
        if (dead) await PublishAsync(channel, queue + ".dlq", delivery, 0, ct);
        MessagingTelemetry.Record(queue, dead ? "dead_letter" : "completed");
        await channel.BasicAckAsync(delivery.DeliveryTag, false, ct);
    }

    private static Task PublishAsync(IChannel channel, string destination, BasicDeliverEventArgs delivery, int attempt, CancellationToken ct)
    {
        var properties = new BasicProperties
        {
            Persistent = true, ContentType = delivery.BasicProperties.ContentType ?? "application/json",
            MessageId = delivery.BasicProperties.MessageId,
            Headers = MessagingTelemetry.Headers()
        };
        properties.Headers["x-retry-attempt"] = attempt;
        return channel.BasicPublishAsync("", destination, mandatory: true, properties, delivery.Body, ct).AsTask();
    }
}

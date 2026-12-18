using RabbitMQ.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client.Events;
using Society.TenantManagement.Application.Provisioning;
using Society.TenantManagement.Infrastructure.Provisioning;

namespace Society.TenantManagement.ProvisioningWorker;
internal sealed class ProvisioningMessageConsumer(IServiceScopeFactory scopes, IConfiguration config, ILogger<ProvisioningMessageConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var connection = await ProvisioningBroker.ConnectAsync(config, ct);
                await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
                await ProvisioningBroker.DeclareAsync(channel, ct);
                await channel.BasicQosAsync(0, 1, global: false, ct);
                var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                channel.ChannelShutdownAsync += (_, _) => { stopped.TrySetResult(); return Task.CompletedTask; };
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    try
                    {
                        await DeliveryHandling.HandleAsync(channel, delivery, ProvisioningBroker.Queue, async () =>
                        {
                            var message = ProvisioningBroker.Parse(delivery.Body.Span);
                            if (message is null) return true;
                            using var scope = scopes.CreateScope();
                            var result = await scope.ServiceProvider.GetRequiredService<TenantProvisioningService>().ProcessAsync(message.MessageId, ct);
                            return result == ProvisioningAttempt.DeadLetter;
                        }, ct);
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Provisioning delivery interrupted. Reconnecting for redelivery.");
                        stopped.TrySetResult();
                    }                };
                await channel.BasicConsumeAsync(ProvisioningBroker.Queue, autoAck: false, consumer, ct);
                await stopped.Task.WaitAsync(ct);
                if (!ct.IsCancellationRequested) await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // Closing the channel requeues any unacknowledged delivery.
                logger.LogWarning(ex, "Provisioning consumer unavailable. Will reconnect.");
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
        }
    }
}

using System.Text;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Society.TenantManagement.ProvisioningWorker;

namespace Society.TenantManagement.Tests.Infrastructure;

public sealed class DeliveryHandlingTests
{
    [BrokerFact]
    public async Task HandleAsync_PoisonAndExhaustedMessages_RoutesToDeadLetterQueue()
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(Environment.GetEnvironmentVariable("SOCIETY_TEST_RABBITMQ")!),
            AutomaticRecoveryEnabled = false
        };
        await using var broker = await factory.CreateConnectionAsync();
        await using var channel = await broker.CreateChannelAsync(new CreateChannelOptions(true, true));
        await using var reader = await broker.CreateChannelAsync();
        var queue = "society.test.delivery." + Guid.NewGuid().ToString("N");
        await channel.QueueDeclareAsync(queue, true, false, false);
        await channel.QueueDeclareAsync(queue + ".dlq", true, false, false);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumer = new AsyncEventingBasicConsumer(channel);
        var count = 0;
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                await DeliveryHandling.HandleAsync(channel, delivery, queue, () =>
                    delivery.BasicProperties.MessageId == "poison"
                        ? Task.FromException<bool>(new ArgumentException("Invalid payload"))
                        : Task.FromException<bool>(new HttpRequestException("Unavailable")), timeout.Token);
                if (Interlocked.Increment(ref count) == 2) completed.TrySetResult();
            }
            catch (Exception error) { completed.TrySetException(error); }
        };
        try
        {
            await channel.BasicConsumeAsync(queue, false, consumer, timeout.Token);
            var body = Encoding.UTF8.GetBytes("test");
            await channel.BasicPublishAsync("", queue, true, new BasicProperties { MessageId = "poison" }, body, timeout.Token);
            await channel.BasicPublishAsync("", queue, true, new BasicProperties
            {
                MessageId = "exhausted", Headers = new Dictionary<string, object?> { ["x-retry-attempt"] = 4 }
            }, body, timeout.Token);
            await completed.Task.WaitAsync(timeout.Token);
            var first = await reader.BasicGetAsync(queue + ".dlq", true, timeout.Token);
            var second = await reader.BasicGetAsync(queue + ".dlq", true, timeout.Token);
            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.Equal(new[] { "exhausted", "poison" }, new[] { first.BasicProperties.MessageId, second.BasicProperties.MessageId }.OrderBy(x => x));
            Assert.Equal(body, first.Body.ToArray());
            Assert.Null(await reader.BasicGetAsync(queue, true, timeout.Token));
        }
        finally
        {
            await reader.QueueDeleteAsync(queue, false, false);
            await reader.QueueDeleteAsync(queue + ".dlq", false, false);
        }
    }
}

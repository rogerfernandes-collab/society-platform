using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;
using Society.Import.Api;
using Xunit;

namespace Society.TenantManagement.Tests.Infrastructure;

public sealed class ImportConsumerTests
{
    private sealed class FakeServices : HttpMessageHandler, IHttpClientFactory
    {
        public readonly ConcurrentDictionary<string, byte> Effects = new();
        public int Completions;
        public bool FatalSubmitted;
        public string FileName = "test.csv";
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("http://localhost/") };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/token")
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = "test" }) };
            if (request.Method == HttpMethod.Get)
            {
                var csv = "date,type,amount,description,settlementAccountId,destinationAccountId,allocations\n" +
                    $"2026-05-01,Income,25,Donation,{Guid.NewGuid()},,";
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { fileName = FileName, contentType = "text/csv", content = Encoding.UTF8.GetBytes(csv) }) };
            }
            var body = await request.Content!.ReadAsStringAsync(ct);
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("fatalError", out var error) && error.ValueKind == JsonValueKind.String)
                FatalSubmitted = true;
            Effects.TryAdd(request.RequestUri.AbsolutePath, 0);
            Interlocked.Increment(ref Completions);
            return new(HttpStatusCode.NoContent);
        }
    }

    [BrokerFact]
    public async Task Consumer_DuplicateAndPoison_DeduplicatesAtAccountingAndRoutesToDlq()
    {
        var uri = Environment.GetEnvironmentVariable("SOCIETY_TEST_RABBITMQ")!;
        var queue = "society.test.import." + Guid.NewGuid().ToString("N");
        await using var broker = await new ConnectionFactory { Uri = new Uri(uri), AutomaticRecoveryEnabled = false }.CreateConnectionAsync();
        await using var channel = await broker.CreateChannelAsync(new CreateChannelOptions(true, true));
        await channel.QueueDeclareAsync(queue + ".dlq", true, false, false);
        await channel.QueueDeclareAsync(queue, true, false, false, new Dictionary<string, object?> {
            ["x-dead-letter-exchange"] = "", ["x-dead-letter-routing-key"] = queue + ".dlq" });
        using var services = new ServiceCollection().AddLogging().AddSignalR().Services.BuildServiceProvider();
        var fake = new FakeServices();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["RabbitMQ:Uri"] = uri, ["RabbitMQ:ImportQueue"] = queue, ["ImportWorker:TokenUrl"] = "http://localhost/token",
            ["ImportWorker:ClientId"] = "test", ["ImportWorker:ClientSecret"] = "test" }).Build();
        using var worker = new ImportConsumer(config, fake, services.GetRequiredService<IHubContext<ImportHub>>(), NullLogger<ImportConsumer>.Instance);
        try
        {
            await worker.StartAsync(default);
            var message = JsonSerializer.SerializeToUtf8Bytes(new { tenantId = Guid.NewGuid(), batchId = Guid.NewGuid(), messageId = Guid.NewGuid() });
            await channel.BasicPublishAsync("", queue, true, new BasicProperties(), message);
            await channel.BasicPublishAsync("", queue, true, new BasicProperties(), message);
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (Volatile.Read(ref fake.Completions) < 2 && DateTime.UtcNow < deadline) await Task.Delay(100);
            Assert.Equal(2, fake.Completions);
            Assert.Single(fake.Effects);
            await channel.BasicPublishAsync("", queue, true, new BasicProperties(), Encoding.UTF8.GetBytes("invalid json"));
            BasicGetResult? dead = null;
            while (dead is null && DateTime.UtcNow < deadline) { dead = await channel.BasicGetAsync(queue + ".dlq", true); if (dead is null) await Task.Delay(100); }
            Assert.NotNull(dead);
            Assert.Equal("invalid json", Encoding.UTF8.GetString(dead!.Body.Span));
            fake.FileName = "invalid.xlsx";
            var poison = JsonSerializer.SerializeToUtf8Bytes(new { tenantId = Guid.NewGuid(), batchId = Guid.NewGuid(), messageId = Guid.NewGuid() });
            await channel.BasicPublishAsync("", queue, true, new BasicProperties(), poison);
            deadline = DateTime.UtcNow.AddSeconds(20); dead = null;
            while (dead is null && DateTime.UtcNow < deadline) { dead = await channel.BasicGetAsync(queue + ".dlq", true); if (dead is null) await Task.Delay(100); }
            Assert.NotNull(dead);
            Assert.Equal(poison, dead!.Body.ToArray());
            Assert.True(fake.FatalSubmitted);
        }
        finally
        {
            await worker.StopAsync(default);
            await channel.QueueDeleteAsync(queue, false, false);
            await channel.QueueDeleteAsync(queue + ".dlq", false, false);
        }
    }
}

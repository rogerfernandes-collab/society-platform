using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Society.Application.Receipts;
using Society.Domain.Receipts;
using Society.ReceiptWorker;
using Xunit;

namespace Society.TenantManagement.Tests.Infrastructure;

public sealed class OllamaReceiptTests
{
    private sealed class TimeoutOllama : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, false) { BaseAddress = new Uri("http://localhost/") };
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromException<HttpResponseMessage>(new TaskCanceledException("Model timed out"));
    }

    [Fact]
    public async Task Extract_ModelTimeout_PropagatesForWorkerRetry()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Ollama:Model"] = "test" }).Build();
        var extractor = new OllamaReceiptExtractor(new TimeoutOllama(), config);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => extractor.ExtractAsync(
            new(Guid.NewGuid(), Guid.NewGuid(), "receipt.png", "image/png", [1]), default));
    }
    private sealed class FakeOllama(string content) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, false) { BaseAddress = new Uri("http://localhost/") };
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { message = new { content } }) });
    }

    private static OllamaReceiptExtractor Extractor(string response) => new(new FakeOllama(response),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Ollama:Model"] = "test" }).Build());

    [Fact]
    public async Task Extract_ValidStructuredResponse_ReturnsFields()
    {
        var extractor = Extractor("""{"date":"2026-05-01","amount":25,"description":"Rent","counterparty":null,"reference":null,"confidence":0.8}""");
        var fields = await extractor.ExtractAsync(new(Guid.NewGuid(), Guid.NewGuid(), "receipt.png", "image/png", [1]), default);
        Assert.Equal(25m, fields.Amount);
        Assert.Equal(0.8m, fields.Confidence);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"date":"2026-05-01","amount":25,"description":null,"counterparty":null,"reference":null,"confidence":2}""")]
    [InlineData("""{"date":"bad","amount":25,"description":null,"counterparty":null,"reference":null,"confidence":0.5}""")]
    public async Task Extract_InvalidResponse_Rejects(string response)
    {
        await Assert.ThrowsAsync<ReceiptRuleException>(() => Extractor(response).ExtractAsync(
            new(Guid.NewGuid(), Guid.NewGuid(), "receipt.png", "image/png", [1]), default));
    }
}

using System.Diagnostics;
using System.Text;
using Society.Observability;

namespace Society.TenantManagement.Tests.Infrastructure;

public sealed class MessagingTelemetryTests
{
    [Fact]
    public void Publish_and_consume_preserve_the_request_trace()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == MessagingTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        using var request = new Activity("request").SetIdFormat(ActivityIdFormat.W3C).Start();
        using var publish = MessagingTelemetry.StartPublish("provisioning", request.Id);
        Assert.NotNull(publish);
        var headers = MessagingTelemetry.Headers();
        var wireHeaders = new Dictionary<string, object?>
        {
            ["traceparent"] = Encoding.UTF8.GetBytes(Assert.IsType<string>(headers["traceparent"]))
        };
        using var consume = MessagingTelemetry.StartConsume("provisioning", wireHeaders);
        Assert.NotNull(consume);
        Assert.Equal(request.TraceId, consume.TraceId);
        Assert.Equal(publish.SpanId, consume.ParentSpanId);
    }

    [Fact]
    public void Invalid_context_does_not_throw()
    {
        using var activity = MessagingTelemetry.StartConsume("provisioning",
            new Dictionary<string, object?> { ["traceparent"] = "invalid" });
    }
}

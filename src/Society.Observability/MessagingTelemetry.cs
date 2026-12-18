using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;

namespace Society.Observability;

public static class MessagingTelemetry
{
    public const string SourceName = "Society.Messaging";
    private static readonly ActivitySource Source = new(SourceName);
    private static readonly Meter Meter = new(SourceName);
    private static readonly Counter<long> Outcomes = Meter.CreateCounter<long>("society.messaging.deliveries");

    public static string? CurrentTraceParent => Activity.Current?.Id;

    public static Activity? StartPublish(string queue, string? traceParent)
    {
        var parent = Parse(traceParent);
        return Source.StartActivity("publish " + queue, ActivityKind.Producer, parent);
    }

    public static Activity? StartConsume(string queue, IDictionary<string, object?>? headers)
    {
        string? parent = null;
        if (headers?.TryGetValue("traceparent", out var value) == true)
            parent = value switch { byte[] bytes => Encoding.UTF8.GetString(bytes), string text => text, _ => null };
        return Source.StartActivity("consume " + queue, ActivityKind.Consumer, Parse(parent));
    }

    public static Dictionary<string, object?> Headers(string? fallback = null)
    {
        var headers = new Dictionary<string, object?>();
        var parent = Activity.Current?.Id ?? fallback;
        if (parent is not null) headers["traceparent"] = parent;
        return headers;
    }

    public static void Record(string queue, string outcome) =>
        Outcomes.Add(1, new KeyValuePair<string, object?>("queue", queue), new("outcome", outcome));

    private static ActivityContext Parse(string? value) =>
        ActivityContext.TryParse(value, null, out var context) ? context : default;
}

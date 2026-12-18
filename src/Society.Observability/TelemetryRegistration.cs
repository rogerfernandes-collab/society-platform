using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Society.Observability;

public static class TelemetryRegistration
{
    public static void AddSocietyTelemetry(this IHostApplicationBuilder builder, string serviceName, bool web = false)
    {
        var endpoint = builder.Configuration["OpenTelemetry:Endpoint"]
            ?? Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT")
            ?? (builder.Environment.IsDevelopment() ? "http://localhost:4317" : null);
        var resource = ResourceBuilder.CreateDefault().AddService(serviceName, serviceVersion: "1.0")
            .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)]);

        // HTTP client framework logs can include request URLs with identity query parameters.
        builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        builder.Logging.AddOpenTelemetry(options =>
        {
            options.SetResourceBuilder(resource);
            options.IncludeFormattedMessage = true;
            options.IncludeScopes = true;
            if (endpoint is not null) options.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(endpoint));
        });

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName, serviceVersion: "1.0")
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)]))
            .WithTracing(tracing =>
            {
                if (web) tracing.AddAspNetCoreInstrumentation(options => options.RecordException = false);
                tracing.AddHttpClientInstrumentation(options => options.RecordException = false)
                    .AddSource("Npgsql", MessagingTelemetry.SourceName)
                    .AddProcessor(new SensitiveTagProcessor());
                if (endpoint is not null) tracing.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(endpoint));
            })
            .WithMetrics(metrics =>
            {
                if (web) metrics.AddAspNetCoreInstrumentation();
                metrics.AddHttpClientInstrumentation().AddRuntimeInstrumentation()
                    .AddMeter(MessagingTelemetry.SourceName, "Npgsql");
                if (endpoint is not null) metrics.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(endpoint));
            });
    }

    private sealed class SensitiveTagProcessor : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity activity)
        {
            foreach (var key in new[] { "db.statement", "db.query.text", "exception.message", "exception.stacktrace",
                "http.request.header.authorization", "http.request.header.cookie", "url.query" })
                activity.SetTag(key, null);
            foreach (var key in new[] { "url.full", "http.url", "http.target" })
            {
                if (activity.GetTagItem(key) is string value)
                    activity.SetTag(key, value.Split('?', '#')[0]);
            }
        }
    }
}

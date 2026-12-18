# Local observability

## Architecture

The Gateway, Tenant Management API, Accounting API and provisioning worker use
the shared `Society.Observability` library. OpenTelemetry exports structured
application logs, HTTP and PostgreSQL traces, runtime/HTTP/database metrics,
and messaging counters over OTLP/gRPC. The local Aspire dashboard receives
these signals. It runs independently of the application services.

```mermaid
flowchart LR
  UI[Angular portal] --> Gateway[API Gateway]
  Gateway --> Tenant[Tenant Management API]
  Gateway --> Accounting[Accounting API]
  Tenant --> Outbox[(PostgreSQL outbox)]
  Outbox --> Publisher[Outbox publisher]
  Publisher --> Broker[RabbitMQ]
  Broker --> Worker[Provisioning worker]
  Worker --> Accounting
  Gateway -. OTLP .-> Dashboard[Local Aspire dashboard]
  Tenant -. OTLP .-> Dashboard
  Accounting -. OTLP .-> Dashboard
  Worker -. OTLP .-> Dashboard
```

The outbox stores W3C `traceparent` with each new provisioning job. Publishers
and consumers create spans and carry context in RabbitMQ headers, including on
retry and dead-letter routing. Older outbox rows without context start a new
trace. The message ID is a span attribute for investigation. The messaging
counter uses only queue and outcome labels.

Browser-side telemetry and future import/report/AI workers are not instrumented
yet. Browser requests begin a server trace at the gateway.

## Start and inspect

1. Run `docker compose up -d observability-dashboard` from the repository root.
2. Start the APIs and worker in Development as described in the README.
3. Run `docker compose logs observability-dashboard` and open the login URL
   printed by the dashboard. It contains a temporary access token.
4. Open the portal or call a health endpoint, then inspect **Traces**, **Structured
   logs** and **Metrics** in the dashboard. Tenant provisioning exercises the
   asynchronous path. Search by service and trace ID; use the message ID to
   correlate a job across retries.

The dashboard is at http://localhost:18888 and OTLP/gRPC at
http://localhost:4317. Both ports bind to loopback. Development defaults to
that endpoint. Override it with `OpenTelemetry__Endpoint` or
`OTEL_EXPORTER_OTLP_ENDPOINT`. Outside Development, export is enabled only
when an endpoint is configured. Dashboard data is ephemeral by default.

The standalone OTLP receiver is unauthenticated. Keep it on loopback and never
expose this Compose configuration to a shared network. Treat the dashboard login
URL and telemetry as sensitive. Microsoft documents the dashboard's security
model in the [standalone dashboard guide](https://learn.microsoft.com/dotnet/aspire/fundamentals/dashboard/standalone).

## Troubleshooting and data handling

- Look for failed HTTP spans, dependency latency, worker retry/dead-letter
  outcomes and associated structured logs. Check service logs if the dashboard
  is empty, then verify the endpoint and container status.
- SQL statement and URL query tags are removed from exported spans. HTTP client
  and request-start framework logs are filtered to reduce sensitive URL exposure.
  Do not add credentials, tokens, request bodies, account details, document
  contents, prompts or extracted text to logs or span attributes.
- Review custom log messages and exception data before enabling production
  export. Production requires approved access controls, retention, sampling,
  alert ownership and a verified regional data destination.
- Operational telemetry is best effort and remains separate from durable
  financial audit records.

## Production direction

Use OpenTelemetry with Azure Monitor/Application Insights after confirming
region, data residency, cost, access and retention requirements. Configure
export through approved secure endpoints. Add alerts for API error rates,
latency, queue age/depth, failed jobs and DLQ growth. Broker infrastructure
metrics and alerting require separate deployment configuration.

The responsible agent is [07-observability-coder](../../.codex/agents/07-observability-coder.md).

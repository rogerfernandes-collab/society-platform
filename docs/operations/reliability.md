# Operations and reliability

**Status:** Draft

## Environments and deployment

- Local development: PostgreSQL and RabbitMQ plus Azurite for blob-compatible development storage.
- Production: managed PostgreSQL, managed/deployed RabbitMQ decision pending, Azure object storage, Angular frontend, and supported .NET runtime.
- Keep secrets out of source control; define environment-specific configuration and deployment ownership.

## Background jobs

Report and import jobs need durable status, bounded retries, dead-letter handling, tenant-scoped authorization, and trace/correlation IDs. Workers must handle duplicate delivery safely. Import worker retry safety is per batch/row; this technical safeguard is distinct from cross-upload transaction duplicate detection, which is excluded from V1.

## Backups and recovery

Define database and object-storage backup policy, retention, encryption, restore tests, and recovery time/point objectives. Ensure backups preserve relationships between ledger records and evidence files.

## Monitoring and support

Define service health, queue depth, failed report jobs, storage errors, security events, and support ownership. Avoid logging sensitive document contents or unnecessary personal data.

## Financial close and release controls

Define period close/reopen permissions, report reproducibility, template/rules versioning, schema migration and release procedure, and how a corrected report is identified versus the earlier generated version.

## Data portability

Plan tenant export and exit process, including ledger data, evidence, reports, and audit history.

## Application logging and diagnostics

The implemented local OpenTelemetry setup and production considerations are
described in [Local observability](observability.md).

Provide structured application logs so authorized operators can troubleshoot failed requests, posting errors, report jobs, document processing, and AI extraction without exposing society data.

### Log fields

Capture only operational metadata needed for diagnosis, such as timestamp, severity, service/component, environment, request/trace/correlation ID, job ID, operation name, outcome, duration, sanitized error code, and software/rules/template version. Tenant ID and a pseudonymous actor identifier may be included only under an approved access and retention policy so an authorized operator can trace one tenant's issue. Do not log access tokens, credentials, full bank/member details, document contents, raw prompts, extracted text, or complete request/response bodies.

### Trace continuity

Propagate a trace/correlation ID from the web/API request into queued RabbitMQ work, report generation, document processing, and AI assistance. Keep retry attempts and failure reasons connected to the originating request while ensuring queue payloads contain only the minimum IDs and metadata required.

### Access, retention, and support

Restrict production log access to named operational roles, audit searches/exports of tenant-identifiable logs, define retention and deletion periods, and sanitize data before forwarding to any external monitoring service. Support workflows should scope searches to the affected tenant and issue; any temporary access to tenant content is separately authorized and audited.

### Separate diagnostic logs from accounting audit events

Diagnostic logs are best-effort operational records and may be sampled or expire under a short retention policy. Accounting audit events are durable business records for entry creation, confirmation, posting, reversal, report generation, and period changes. Never rely on application logs as the accounting audit trail, and never put full accounting/document content into diagnostics just to make troubleshooting easier.

### Metrics and alerts

Track request error rate/latency, posting validation failures, queue depth/age, report job failures, document-processing failures, AI extraction latency/failure rate, and storage/database health. Metrics should avoid high-cardinality or sensitive labels such as member names, account numbers, document names, or raw tenant inputs.

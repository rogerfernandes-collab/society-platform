# Phase 5 — Queued Imports

Branch `feat/phase-5-queued-imports` implements tenant-scoped historical spreadsheet imports. The Accounting service owns batch data and ledger writes. The Import service owns queue consumption and progress notifications.

## Delivery sequence

| Stage | Scope |
| --- | --- |
| Domain | Import batch and row transitions, validation, authorized commands and queries. |
| Infrastructure | Stage the upload and outbox atomically. Publish references to RabbitMQ. The worker parses and submits results through a restricted Accounting API. The inbox deduplicates delivery in the same transaction as the results. |
| UI | Upload CSV/XLSX, inspect validation and control totals, download invalid rows, and confirm valid rows as ledger drafts. SignalR signals changes and polling reads authoritative state. |
| Tests | Exercise duplicate delivery, rollback, poison routing, tenant isolation, validation and UI states. |
| Gatekeeper | Run clean/upgrade migrations, Release build, integration and frontend tests, and production UI build. Record the outcome in the verification report. |

## Import behavior

- Files are limited to 2 MB and 10,000 data rows. See [local setup and template format](local-import-service.md).
- Tenant members can download an Excel template from Transaction imports. It includes the transaction headers, instructions and the selected tenant's active postable account IDs. The template contains no transactions.
- Validation checks tenant account eligibility and ledger rules. Invalid rows remain available for correction and reupload. Exported CSV includes the original template columns and an error column.
- Optional declared income, expense, debit and credit totals are compared with validated rows. Mismatches block confirmation. Opening and closing cash/bank reconciliation remains pending.
- Confirmation creates drafts atomically and repeated confirmation returns the existing result. Post drafts through the normal ledger workflow. Separate uploads are not deduplicated.
- Malformed files are marked failed and routed to the import dead-letter queue. Transient failures receive bounded retries. Broker messages contain identifiers rather than file contents.
- SignalR notifications are advisory. Clients poll after connection failures. Multiple Import replicas need a shared SignalR backplane for cross-replica notifications, with polling as fallback.

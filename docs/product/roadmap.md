# Roadmap

**Status:** Draft; local-first implementation plan. Cloud deployment is a separate project.

## Working delivery boundary

See [V1 implementation phases](implementation-phases.md) for the feature-by-feature sequence and review gates.

Build and verify the complete application locally, including its required integrations, before planning cloud hosting. Keep provider-specific production deployment, cloud networking, and production operations out of this implementation roadmap; capture them in a separate deployment project after the local solution is validated. This is a delivery sequence, not an acceptance of every proposed technology.

## 0. Local development foundation

- Establish the repository layout, local run instructions, and repeatable configuration for Angular, the .NET API/worker, PostgreSQL, and local object storage (Azurite).
- Choose and implement the background-job integration for local use. RabbitMQ remains the architecture proposal; Kafka and HTTP-managed queue services are options to evaluate, not decisions. Keep job handling behind an application boundary so the choice can be revisited.
- Define how identity, email/other external services, and the V1 local Ollama/OCR pipeline will be exercised locally (development identity, provider sandbox, local emulator, or explicit stub as appropriate). Do not put real society data or production credentials in local fixtures.
- Create synthetic sample societies, users, transactions, evidence, and expected reports for repeatable end-to-end checks.

## 1. Discovery and rule validation

Confirm profile fields, roles, accounting practices, sample transactions, historical-import rules, basic-report examples, and pilot users. Agree expected outputs for the V1 Income & Expense and Balance Sheet reports. Eligibility verification and statutory schedules are later-phase discovery.

## 2. Product and platform foundation

Tenant provisioning, authentication/authorization, society profile and committee history, audit events, local run/configuration baseline, and validated supported runtime.

## 3. Ledger and manual workflows

Chart of accounts, balanced journal posting, receipt/expense/transfer entry, evidence upload, correction controls, and period handling.

## 4. Accountant workpapers

V1 Income & Expense and basic Balance Sheet reports, approved CY/PY behavior and sign-off fields, PDF/Excel exports, and basic review workflow.

## 5. Assisted entry pilot

Receipt and paid-bill extraction through local Ollama/OCR to a structured draft, rule validation, user confirmation, error/uncertainty measurement, and privacy review. Keep manual entry fully supported.

## Later opportunities (currently deferred)

Trial balance, general ledger, cash/bank books, Receipt & Payment, statutory schedules and diagnostics, template editor, automated bank reconciliation, direct filing integration, broader state/entity support, and additional member workflows.

## Separate follow-up project: cloud deployment

Start this only after the local application and integrations work end to end. It will choose a cloud/provider and hosting services, estimate and control costs, configure secrets and environments, deploy the API/worker/web app, provision production data and object storage, and define backups, monitoring, security review, recovery, and release operations. No cloud provider is selected by this roadmap.

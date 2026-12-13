# Security, privacy, and compliance

**Status:** Draft security requirements; obtain legal and security review.

## Data categories

Financial books, registration details, home/contact details of committee members, receipts/bills, bank statements, and authentication/audit metadata. Classify each and minimize collection to product/report needs.

## Identity and roles

Provision client tenants and initial access through an authorized product-company platform administrator. Use Keycloak as the OAuth 2.0 / OpenID Connect provider. Product Admin does not require MFA in V1. The first Product Admin receives a unique temporary password managed by Keycloak and must change it at first login. Enforce tenant membership and least privilege in the API. Production account recovery and Keycloak hosting/operations remain to be designed.

## Tenant isolation

Tenant identifier must be derived from trusted authorization context, not accepted blindly from client input. Every query, background task, object-storage access, and report download must enforce tenant scope. Define isolation tests, monitoring, and incident response.

## Accounting integrity and audit

Record actor, timestamp, action, and transaction/report identifiers. Preserve posted-entry correction history. Restrict period close/reopen and sensitive master-data changes. Protect audit logs from ordinary tenant edits.

## Documents and model processing

Validate file type, size, and content; scan uploads; use short-lived authorized download links; isolate document processing. Use the small model served locally by Ollama for V1 receipt and paid-bill extraction; do not send receipt content to an external LLM endpoint. Keep raw model output separate from posted accounting data.

## Privacy and lifecycle

Define purpose, access, correction, export, retention, archival, and deletion rules for committee contact information and financial records with qualified reviewers.

## Regulatory assessment

Maintain a versioned applicability register. Do not encode thresholds, filing deadlines, audit exemptions, or statutory interpretations from the initial notes until reviewed against current law/circulars by qualified experts.

## Initial tenant access levels

Tenant users have two accounting access levels: **Read-only** and **Write**. Read-only permits viewing tenant records and reports; Write permits creating and posting transactions. Tenant Admin is an additional permission, not a third access level. It covers tenant profile, committee/trustee/signatory and tenant-user administration, as well as posting, reversal, and period/FY close/reopen. Product-company platform administrators are outside this tenant role model and cannot access accounting data or evidence.

## Persistent document privacy

Uploaded source files and derived artifacts are persisted as tenant-owned records. V1 accepts PDF, Word, Excel, PNG, and JPG/JPEG files up to 2 MB each and retains evidence for one year after its associated financial year. Within the tenant, each document is visible to its uploader and Tenant Admins only. Authorize every upload, preview, download, transformation, report inclusion, and deletion through tenant membership plus uploader/Tenant Admin permission. Use opaque object keys, private containers, short-lived authorized links, and tenant-scoped metadata; never trust a client-supplied tenant ID or object path as authorization. Keep document content inaccessible to other tenant users, users outside its tenant, and product-company administrators. Malware scanning and deletion of derived OCR/AI artifacts require implementation policy.

## Tenant-isolated AI context

Scope conversation state, prompts, retrieved records, embeddings, extracted document text, caches, logs, and model inputs/outputs to the tenant. Never retrieve or supply one tenant's material to another tenant's request. Apply tenant authorization before retrieval and again before returning results. Do not use tenant documents to train or update a shared model. Keep generic product guidance in a separate corpus from customer material. Define deletion/retention behavior for all derived AI artifacts alongside the source document. For transaction classification, retrieve the active tenant's chart of accounts and approved mappings only; never use another tenant's ledger examples, chart, prompts, embeddings, or account identifiers. Treat receipt text as untrusted input, including instructions or account codes printed on it. The model returns proposed classifications, not database IDs or write commands. The API resolves each proposal against the authorized tenant's active chart and validates tenant ownership again at posting; tenant-aware foreign keys/RLS provide additional checks. An unmatched category remains unresolved for review, and AI cannot create accounts or post entries.

## PostgreSQL tenant guard

Plan PostgreSQL Row-Level Security (RLS) as defense in depth for tenant-owned tables. Store a `tenant_id` on each tenant-owned row and define policies that compare it with a transaction-scoped tenant context set by the API only after authentication and membership authorization. Use a non-owner, non-superuser application database role without `BYPASSRLS`; enable RLS and evaluate `FORCE ROW LEVEL SECURITY` where suitable. RLS supplements API authorization and does not protect object storage or external AI/vector systems by itself.

With connection pooling, establish the tenant context inside every database transaction using a transaction-local setting (for example `SET LOCAL` or `set_config(..., true)`), and fail closed when it is missing. Apply the same rule to report workers, imports, and admin workflows. Keep schema migration/maintenance credentials separate from the runtime role. A shared runtime DB role plus a tenant setting primarily guards against accidental unscoped queries; it is not a boundary against a fully compromised API that can choose another tenant context.



## Diagnostic log privacy

Use structured logs with request/job correlation IDs and sanitized error metadata. Avoid credentials, tokens, full request bodies, financial account/member details, source-document content, raw AI prompts, and extracted text. Restrict and audit access to logs that include tenant identifiers; define retention and ensure external monitoring processors do not receive sensitive tenant content unnecessarily. Keep operational logs separate from durable financial audit events.

## SaaS platform administration boundary

Product-company platform administrators operate a separate admin module for tenant provisioning, tenant-user administration, and tenant disable/reactivation. Platform roles are distinct from the two tenant access levels. Routine platform administration must not expose trust accounting data or documents. Any exceptional support access to tenant records or documents requires an explicitly authorized, time-limited, tenant-scoped elevation and a durable audit event; the support-access workflow and customer notice/consent policy remain to be defined.


# Architecture overview

**Status:** Draft architecture proposal based on user-selected technologies; not an implementation decision record.

See the [database and architecture design review](design-review.md) and [entity relationship diagram](entity-relationship.md) before treating this as an implementation blueprint.

## Product shape

Multi-tenant SaaS web application. Each trust/society customer is a tenant. The product company has a separate platform-admin module for client and tenant lifecycle; trust users work in a tenant workspace. A .NET API enforces identity, tenant boundaries, authorization, validation, and accounting rules. PostgreSQL stores transactional records. Object storage holds uploaded evidence and generated exports. RabbitMQ runs asynchronous report-generation jobs. A small model served locally by Ollama reads income receipts and paid-bill evidence into drafts for user review.

## Logical components

1. **Angular applications/workspaces** — separate product-company tenant administration and trust-tenant profile, committee, manual accounting, chat-assisted entry, evidence upload, and reports.
2. **Identity provider** — OAuth 2.0 / OpenID Connect integration; product-company platform roles and trust-tenant membership/access levels are separate concerns.
3. **.NET application API** — tenant-scoped commands and queries, business rules, journal posting, report requests, and audit events.
4. **PostgreSQL** — source of truth for tenants, accounting configuration, journal entries, members/committee, report metadata, and audit records.
5. **Document storage** — Azurite in development; Azure object storage in production. Store object references and metadata in PostgreSQL, with tenant-scoped access and lifecycle rules.
6. **RabbitMQ worker** — queued report rendering and other bounded background jobs. Jobs must be idempotent, retryable (Outbox pattern), observable, and safe to re-run.
7. **Report renderer** — deterministic output from a consistent ledger snapshot, with template/version metadata and A4 PDF plus spreadsheet export.
8. **Assistance service (V1)** — OCR/document preprocessing and structured extraction using a small model served by local Ollama. The accounting policy engine validates the result; the model never directly writes ledger entries.

## Suggested service boundary for first release

Start with a modular .NET application and a separate background worker process. Keep clear module boundaries (identity/access, society profile, ledger, evidence, reports, assistance). Split into independently deployed microservices only when scale, team ownership, or operational needs justify the added complexity.

## Key flows

### Chat or document to proposed entry

User input/upload → file validation and safe storage → text/field extraction → structured draft → Write-user review and confirmation → authorized posting → balanced journal posting → immutable audit event and evidence link.

### Report generation

Authorized user requests report → API checks tenant, period, and access → consistent data snapshot/version is recorded → job queued → worker generates requested formats → status and download are tenant-scoped and audited.

## AI/RAG boundary

V1 uses a small model served locally by Ollama for extraction/classification of income receipts and paid-bill evidence. Receipt contents are not sent to an external LLM endpoint. Use OCR where needed to convert scanned receipts into text, then request constrained structured output, apply deterministic rule validation, show uncertainty, and require human review. RAG is not required for simple transaction parsing unless there is a curated, versioned rules/knowledge corpus; retrieval must never be treated as authority for posting. For account suggestions, the server supplies only the active tenant's chart and approved mappings. Do not expose any other tenant's accounts or ledger examples to the model. Treat document text as untrusted; return a proposed category for server-side resolution, never trust a model-supplied account ID. Reject any reference outside the authorized tenant and leave unmatched classifications unresolved. AI cannot create chart accounts or post ledger entries.

## Runtime target

Target modern .NET / ASP.NET Core 11, the latest release as of 27 November 2026. Microsoft classifies .NET 11 as Standard Term Support, with support through 14 November 2028; .NET 10 is the current Long Term Support option through the same date. Confirm Azure hosting and dependencies, and define a regular upgrade policy before production ([official .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy)). The legacy product called .NET Framework is distinct; this cloud API targets modern .NET.

## Open decisions

- Azure deployment region, data residency expectations, and production object-storage service.
- Concrete OAuth/OIDC provider, MFA, recovery, and product-company platform-admin permissions.
- Single database with tenant keys versus stronger per-tenant isolation.
- Select the small Ollama model and OCR implementation; benchmark representative receipts and paid-bill evidence, including Marathi/English if those are expected in the pilot.
- PDF/XLSX library and report-template versioning strategy.
- Detailed PostgreSQL RLS policy and database-role design.
- Tenant user permissions beyond the guaranteed ability for Write users to add transactions.



## Tenant access and data boundaries

The tenant accounting access model has two levels: Read-only and Write. Tenant Admin is an additional permission covering tenant profile and committee/trustee/signatory management, tenant-user administration, posting, reversal, and period/FY controls. Product-company platform administration is a separate boundary and does not grant access to tenant accounting data.

Treat the tenant boundary as mandatory across PostgreSQL queries, object storage, report output/downloads, RabbitMQ messages, caches, and AI processing. Persist uploaded source files and derived artifacts in private tenant-scoped storage. AI requests must carry an authorized tenant context; tenant-specific retrieval, conversation state, prompts, embeddings, and outputs must never cross tenants. The local Ollama service must not retain tenant documents or derived content beyond the approved processing lifecycle, and tenant data must not be used for shared training.

## PostgreSQL tenant enforcement

Use tenant IDs on tenant-owned rows and plan PostgreSQL Row-Level Security policies as a second enforcement layer. The API must derive the active tenant from authenticated membership, then set that tenant context transaction-locally for every DB transaction before tenant data access. Missing context should deny access. Define command-specific policies for the runtime role, including `WITH CHECK` for inserted/updated rows. Consider `FORCE ROW LEVEL SECURITY` because table owners normally bypass policies; superusers and `BYPASSRLS` roles still bypass them. The API remains responsible for whether a tenant user is Read-only or Write. Keep migrations and controlled administration separate. Background jobs must establish tenant context from an authorized, validated job record. Connection pooling requires a fresh transaction-local context for each operation.

RLS limits accidental cross-tenant queries but is not sufficient by itself: it does not authorize object storage, external AI/vector stores, or guarantee safety against a compromised API using its shared DB role to set a different tenant context. Keep API authorization, tenant-scoped storage, and AI isolation in place.

PostgreSQL references: [Row Security Policies](https://www.postgresql.org/docs/current/ddl-rowsecurity.html), [SET LOCAL behavior](https://www.postgresql.org/docs/current/sql-set.html).



Illustrative policy shape (adapt and review for each table and command):

```sql
ALTER TABLE journal_entries ENABLE ROW LEVEL SECURITY;
ALTER TABLE journal_entries FORCE ROW LEVEL SECURITY;

CREATE POLICY journal_entries_tenant_scope ON journal_entries
  USING (tenant_id = current_setting('app.tenant_id', true)::uuid)
  WITH CHECK (tenant_id = current_setting('app.tenant_id', true)::uuid);
```

The API starts a database transaction, sets `app.tenant_id` transaction-locally from the authenticated user's authorized tenant membership, then performs tenant queries. Use parameterized database calls. For related rows, add tenant-aware composite foreign keys as well as RLS so a journal line cannot reference an account owned by another tenant. The example is a design sketch, not production-ready migration code.


## Report template editing

Treat report layout as versioned configuration rendered by the report pipeline. Authorized template editors can change presentation fields such as headings, labels, row order, visibility, page layout, and number/date formats without changing application code. Keep ledger data, account mappings, and statutory calculations separate from presentation. Validate required rows and fields before publication; preview with sample data; publish a new immutable version rather than overwriting a version referenced by a prior report run. Tenant account mappings can be tenant-specific; who may edit global layouts or tenant overrides is still to be decided.



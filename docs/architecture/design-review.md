# Database and architecture design review

**Status:** Draft assessment against the current requirements; not an implementation sign-off.

## Summary

The proposed direction suits the first SaaS release with refinements: a modular .NET application and one background worker, PostgreSQL as the accounting source of truth, private object storage for evidence/exports, and deterministic report generation. Do not split into microservices initially.

The journal header plus balanced journal lines is the right foundation for books and financial statements. The main risks are incomplete accounting and statutory decisions, ambiguous permissions, and report reproducibility, rather than the database choice. See the [logical ERD](entity-relationship.md).

The latest product direction adds a meaningful access boundary: Product Admin can manage tenant lifecycle and users but must not access accounting data or evidence. The identity/control-plane and accounting stores should therefore be separated logically and authorized independently. Whether that requires separate PostgreSQL databases, separate clusters, or a control-plane store plus shared tenant-scoped accounting database is an operational decision still open.

## Database review

### Keep

- Use posted journal lines as the source for cash/bank books, general ledger, trial balance, and mapped statements.
- Use tenant-aware composite primary/foreign keys and PostgreSQL Row-Level Security (RLS) as defense in depth.
- Store file bytes in private object storage and tenant-scoped metadata/links in PostgreSQL.
- Preserve posted history; correct entries with linked reversal/replacement rather than edits.

### Refine before migrations

1. **Separate identity, membership, and platform administration.** Global login identities, tenant memberships, and product-company role assignments are separate entities. The membership carries Read-only or Write. A platform role must not grant access to trust books.
2. **Capture statutory purpose at line level.** Account-to-report mapping alone cannot split an expense account across the five Schedule IX object heads. Capture the relevant object/purpose code on each applicable journal line or allocation; review and version the code set.
3. **Define report snapshots.** “Ledger version” is currently vague. Add a committed, immutable posting sequence/cutoff. A report run stores that cutoff, period/as-of date, template version, mapping/rule versions, and generated output reference.
4. **Separate three kinds of versioning.** Layout/template versions, account-to-statutory-row mappings, and calculation/legal rule versions have different review and effective-date lifecycles. Editing a layout must not change accounting results.
5. **Model receipt controls.** If treasurer receipts are in scope, add controlled receipt number, issue/cancel state, and linkage to the journal entry. Prevent duplicate numbers within the tenant/series.
6. **Enforce posting protections.** Validate balanced totals and period status in one DB transaction; ordinary app operations must not edit/delete posted entries. Consider a deferred constraint trigger or tightly scoped posting function for alternate write paths because a row CHECK cannot sum sibling lines.
7. **Keep operational and financial audit trails distinct.** Durable business audit events record who did what to accounting records. Structured diagnostic logs/traces go to a monitoring service with correlation IDs, redaction, restricted access, and retention.
8. **Do not over-generalize prematurely.** Use explicit constrained fields for known requirements such as object-head classifications. Add flexible dimensions only with a clear validation and reporting model.
9. **Model registers with effective dates and review state.** Trustee appointments, investments, property events, budget versions/lines, tax metadata, and source evidence need tenant keys and reviewer/source provenance. The ERD includes their logical starting shape; reconciliation and filing workflows still need detail.
10. **Use designation master data.** Committee appointments reference a stable designation code from a master table. Store effective-dated designation rules separately so holder limits or eligibility changes do not require a database enum/schema change. Confirm whether clients may add tenant-specific designations and how rules that span multiple designations are configured.
11. **Constrain lifecycle states.** Tenant, identity, and membership lifecycle values use controlled status reference tables. Other application-owned workflow states must use approved codes enforced by database constraints and explicit transition rules; never persist unconstrained status labels.

### RLS boundary

In a shared database, a tenant setting checked by RLS guards against accidental unscoped queries. It is not a boundary against a compromised API that can set another tenant's context. The API remains the authorization boundary. RLS does not protect object storage, queue payloads, AI/vector stores, caches, or logs; each needs tenant authorization and data minimization. Consider separate database credentials or databases for tenants needing stronger isolation.

### Product control plane and accounting data

The product-company administration capability should have no routine credentials or query path into accounting tables. Recommended starting design:

- Keep product tenant provisioning, platform-admin assignments, and tenant-user lifecycle in an identity/control-plane store or schema with separate service credentials.
- Keep tenant profiles needed for accounting, chart of accounts, opening balances, journals, evidence metadata, and reports in the accounting data store, guarded by tenant-aware keys and PostgreSQL RLS.
- Provision or deactivate tenant access through a narrow service/API boundary; do not expose accounting rows to the Product Admin UI. Tenant user administration can update identity/membership state without granting product staff access to financial content.
- Store evidence in private object storage with API-mediated authorization; use tenant-scoped job references for AI and report processing. Product Admin must not receive signed object URLs or document content.

For the first deployment, a separate control-plane database and accounting database provide a clear credential and backup/restore boundary, at modest operational cost. If deployment simplicity is more important, separate schemas and database roles on one PostgreSQL cluster are a reasonable interim step, but they are a weaker operational boundary and still share cluster-level administrators, backups, and failure domains. A separate database per tenant is not recommended by default for V1; reserve it for customers with stronger isolation or recovery requirements. Confirm cost, recovery objectives, support model, and data residency before selecting the physical topology.

## Architecture review

| Area | Assessment | Recommendation |
|---|---|---|
| Angular | Fits browser experiences for tenant users and product administrators. | Keep separate authorization boundaries in UI and API; the UI is not the security boundary. |
| ASP.NET Core / .NET 11 | Suitable for the modular API. [Microsoft lists .NET 11](https://dotnet.microsoft.com/en-us/platform/support/policy) as released 10 November 2026, STS through 14 November 2028; .NET 10 is LTS through the same date. | The selected latest-version preference supports .NET 11; plan annual upgrades and verify runtime support for the selected Azure hosting service. |
| PostgreSQL | Strong fit for relational accounting, transactions, constraints, and RLS. | Shared schema/database with tenant keys and RLS is reasonable for V1; keep migration and runtime roles separate. |
| Background work | Report rendering and document processing can be slow and should be asynchronous. | One worker plus transactional outbox; idempotent retries and dead-letter handling. Store only tenant ID and authorized resource references in messages. |
| RabbitMQ | Capable, but adds broker operation/patching work if the deployment is Azure-only. | Keep if already operated or portability is important; otherwise compare [managed Azure Service Bus](https://learn.microsoft.com/azure/well-architected/service-guides/azure-service-bus) for cost, delivery/retry needs, and team operations before selecting. |
| Object storage | Required for durable private evidence and generated exports. | Private containers, opaque keys, malware scanning, one-year-after-FY evidence retention, deletion workflow, and short-lived links after API authorization. |
| AI assistance | Required in V1 for income receipts and paid-bill evidence, while remaining separable from accounting correctness. | Sequence after the manual path is usable. Scope chart retrieval to the active tenant; treat receipt text as untrusted; resolve proposals against that tenant's chart; reject foreign references and require explicit Write-user review before posting. |
| Observability | Needed for troubleshooting and operational support. | Structured logs, metrics, traces, API/worker correlation, redaction, access controls, and retention; never log document content or credentials. |

A modular monolith keeps journal posting, audit, and outbox writes atomic in one database transaction. The worker handles slow jobs asynchronously. Split modules only when scale, independent deployment, or team ownership justify the added operational burden.

## Decisions still needed

- V1 cash basis, FY default/initial lock, opening-balance FY-start date, 2/4 precision (default 2), and optional midyear import/backdating are decided. Confirm account applicability and accountant treatment. Accrual/hybrid treatment, receivables/payables, restricted/corpus funds, taxes, depreciation, and FD accruals are later-phase scope.
- Read-only and Write are the accounting access levels. Tenant Admin can manage profile/users/signatories, post/reverse transactions, and control periods/FYs. Define transition rules, close checks, and audit requirements; accountant direct login remains open.
- Tenant-level transaction defaults with per-booking override are decided. The accountant still needs to approve chart accounts, default mappings, and report groupings.
- Evidence formats, 2 MB maximum, uploader/Tenant Admin visibility, and one-year-after-FY retention are decided. Malware scanning, deletion behavior, and derived AI artifact retention need operational design.
- AI-assisted receipt and paid-bill reading is in V1; hosting, OCR/model provider, and processing retention remain to be selected.
- Receipt numbering/cancellation rules are deferred; within-tenant document visibility is limited to the uploader and Tenant Admin.
- Statutory registration eligibility, schedule versions, and exemptions are future-scope decisions, not V1 onboarding gates.
- Accountant approval of chart accounts, mappings, report groupings, and the source P&L discrepancy; signature-footer interpretation.
- Physical separation topology for identity/control-plane and accounting stores, plus recovery and support-access procedures.
- Retention, backup/restore, RPO/RTO, data residency, and archival/deletion rules.
- Azure hosting service, identity provider, broker, report library, and monitoring service.

## Next step

Review the ERD and remaining accountant decisions with the product owner and pilot accountant. Then draw the architecture diagram from the agreed components and flows, showing the control-plane/accounting boundary and selected Azure hosting and messaging services.


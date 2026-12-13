# Database and architecture design review

**Status:** Draft assessment against the current requirements; not an implementation sign-off.

## Summary

The selected direction is an API Gateway with separate Tenant Management, Accounting, Import, and Reporting microservices. Tenant Management owns the tenant database; Accounting owns the accounting database and remains the source of truth for financial records. Import and Reporting use Accounting service contracts and do not connect directly to the Accounting database. See the [technical architecture diagrams](technical-architecture-diagrams.md).

The journal header plus balanced journal lines is the right foundation for books and financial statements. The ERD now separates Tenant Management and Accounting into two diagrams. Shared tenant/user identifiers are UUIDs validated at the service boundary, with only local database FKs. The ERD contains V1 entities; statutory/governance candidates are explicitly deferred rather than shown as current V1 tables. See the [logical ERD](entity-relationship.md).

The product owner has decided on two databases: a Control Plane database for tenant/user/access administration and an Accounting database for tenant profiles and financial records. Product Admin must not access the Accounting database or evidence. Production hosting is Azure in India; choose an available India region and Azure services during deployment design.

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
9. **Keep future registers out of the V1 schema.** Trustee appointments, investments, property events, budget versions/lines, and tax metadata need tenant keys and reviewer/source provenance if and when those later workflows are approved. They are intentionally not part of the V1 ERD; reconciliation and filing workflows still need separate design.
10. **Use designation master data.** Committee appointments reference a stable designation code from a master table. Store effective-dated designation rules separately so holder limits or eligibility changes do not require a database enum/schema change. Confirm whether clients may add tenant-specific designations and how rules that span multiple designations are configured.
11. **Constrain lifecycle states.** Tenant, identity, and membership lifecycle values use controlled status reference tables. Other application-owned workflow states must use approved codes enforced by database constraints and explicit transition rules; never persist unconstrained status labels.

### RLS boundary

In a shared database, a tenant setting checked by RLS guards against accidental unscoped queries. It is not a boundary against a compromised API that can set another tenant's context. The API remains the authorization boundary. RLS does not protect object storage, queue payloads, AI/vector stores, caches, or logs; each needs tenant authorization and data minimization. Consider separate database credentials or databases for tenants needing stronger isolation.

### Product control plane and accounting data

The product-company administration capability should have no routine credentials or query path into accounting tables. Recommended starting design:

- **Control Plane database:** tenant registry and lifecycle, platform-admin role assignments, tenant-user membership/invitation/deactivation, and the access level plus Tenant Admin flag. Authentication credentials remain with the identity provider; store only provider subject identifiers and application authorization metadata.
- **Accounting database:** tenant accounting profile and registration data, committee/trustee/signatory profile, FY and precision settings, chart/default mappings, opening journals, transactions/journal lines, evidence metadata, import batches, and report data. Protect tenant rows with tenant-aware keys and PostgreSQL RLS.
- Control Plane generates the canonical `tenant_id`; copy the same UUID into the Accounting tenant-root row. Each database enforces its own foreign keys. Cross-database references are checked by the API and a resumable provisioning/reconciliation workflow, not by cross-database constraints.
- Give the Product Admin module credentials only for the Control Plane database. Tenant APIs may use both stores through separate repositories/credentials: first authorize identity and tenant membership in the Control Plane, then set tenant context and query the Accounting database.
- Use the immutable tenant UUID from the Control Plane as the shared identifier. Do not create cross-database foreign keys; validate tenant references in the application and provisioning workflow.
- Provision or deactivate tenant access through a narrow service/API boundary; do not expose accounting rows to the Product Admin UI. Tenant user administration can update identity/membership state without granting product staff access to financial content.
- Store evidence in private object storage with API-mediated authorization; use tenant-scoped job references for AI and report processing. Product Admin must not receive signed object URLs or document content.

For V1, use these two separate databases on one Azure Database for PostgreSQL Flexible Server, with distinct database roles and credentials. A database is a logical container within one PostgreSQL server: both databases share server compute, storage capacity, network endpoint, and server-level administration. A separate PostgreSQL server provides stronger resource, credential, network, and backup/HA isolation, but adds cost and operations. Start with two databases on one server; revisit separate servers if compliance, recovery, scale, or threat-model requirements call for stronger isolation. Azure Flexible Server supports multiple databases per server. [Azure PostgreSQL server concepts](https://learn.microsoft.com/en-us/azure/postgresql/configure-maintain/concepts-servers)

Tenant provisioning spans both databases and is not one atomic database transaction. Create a provisioning state and canonical UUID in Control Plane, seed the tenant root/settings/chart in Accounting using that UUID, then activate the tenant and send the initial-admin invitation. Make provisioning resumable by tenant ID and operation ID; failures remain pending for retry/reconciliation. Disable first blocks access in Control Plane and invalidates active application sessions, then updates the Accounting tenant state. Authorization checks current tenant status on requests so a still-valid identity-provider token cannot restore access to a disabled tenant. Reactivation is a Product Admin action. Product Admin never needs to query accounting rows to manage lifecycle. No cross-database foreign key can enforce the shared tenant reference.

## Architecture review

| Area | Assessment | Recommendation |
|---|---|---|
| Angular | Fits browser experiences for tenant users and product administrators. | Keep separate authorization boundaries in UI and API; the UI is not the security boundary. |
| ASP.NET Core / .NET 11 | Suitable for the gateway and independently deployed APIs. [Microsoft lists .NET 11](https://dotnet.microsoft.com/en-us/platform/support/policy) as released 10 November 2026, STS through 14 November 2028; .NET 10 is LTS through the same date. | Use .NET 11 as selected; plan annual upgrades and verify runtime support for the selected Azure hosting service. |
| PostgreSQL | Strong fit for relational accounting, transactions, constraints, and RLS. | Two databases on one Azure Flexible Server: Control Plane and Accounting. Use distinct credentials/roles; apply tenant keys and RLS in Accounting. |
| Service topology | Tenant Management, Accounting, Import, and Reporting have distinct responsibilities. | Put an API Gateway in front. Tenant Management owns the tenant DB; Accounting owns the accounting DB. Import and Reporting call Accounting contracts and never access its DB directly. Keep journal posting atomic inside Accounting. |
| Background work | Import, report rendering, and document processing can be slow and should be asynchronous. | Service-owned workers plus transactional outbox; idempotent queue retries and dead-letter handling. Store only tenant ID and authorized resource references in messages. |
| RabbitMQ | Capable, but adds broker operation/patching work if the deployment is Azure-only. | Keep if already operated or portability is important; otherwise compare [managed Azure Service Bus](https://learn.microsoft.com/azure/well-architected/service-guides/azure-service-bus) for cost, delivery/retry needs, and team operations before selecting. |
| Object storage | Required for durable private evidence and generated exports. | Private containers, opaque keys, malware scanning, one-year-after-FY evidence retention, deletion workflow, and short-lived links after API authorization. |
| AI assistance | Required in V1 for income receipts and paid-bill evidence, while remaining separable from accounting correctness. | Sequence after the manual path is usable. Scope chart retrieval to the active tenant; treat receipt text as untrusted; resolve proposals against that tenant's chart; reject foreign references and require explicit Write-user review before posting. |
| Observability | Needed for troubleshooting and operational support. | Structured logs, metrics, traces, API/worker correlation, redaction, access controls, and retention; never log document content or credentials. |

Keep all journal validation and posting inside the Accounting service so each journal and its lines commit atomically in one database transaction. Import and Reporting remain separate services but use versioned Accounting API/event contracts for financial reads and writes. No service may directly modify another service's tables.

### Microservice boundaries and caching

The service split is a selected product architecture. It brings independent deployment/scaling and clear data-access boundaries, with added operational work: network failure handling, versioned contracts, distributed tracing, deployment/monitoring, and repeated tenant authorization. Keep journal-line creation and posting atomic within Accounting; do not distribute one journal transaction across services.

Caching is not required for the first tenant/profile increment. Start without Redis and measure. If a cache becomes useful, limit it to versioned reference data or report/read-model results with tenant-scoped keys and explicit invalidation. Do not cache credentials, tenant authorization decisions, document/AI context, or live ledger balances. Tenant disable and membership changes must take effect immediately; Accounting remains the financial source of truth.

Do not add further services unless independent scaling, release cadence, fault isolation, or a distinct security boundary justifies them. Use versioned message/API contracts, transactional outbox, tenant-scoped job references, and explicit data ownership. Import and Reporting must use Accounting APIs rather than shared-table access. The two-database V1 choice means the Accounting service owns import batch/report-run persistence exposed through narrow service contracts; revisit service-owned workflow stores only if operational evidence justifies more databases.

## Decisions still needed

- V1 cash basis, FY default/initial lock, opening-balance FY-start date, 2/4 precision (default 2), and optional midyear import/backdating are decided. Confirm account applicability and accountant treatment. Accrual/hybrid treatment, receivables/payables, restricted/corpus funds, taxes, depreciation, and FD accruals are later-phase scope.
- Read-only and Write are the accounting access levels. Tenant Admin can manage profile/users/signatories, post/reverse transactions, and control periods/FYs. Define state-transition rules and any reopen reason/notification behavior; durable accounting audit events are deferred, while operational diagnostics remain required. Accountant direct login remains open.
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


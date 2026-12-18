# V1 module implementation plan

**Status:** Increment 1A and Phases 2A–2C are implemented for local verification. Manual transactions and ledger posting are next.

Complete the [Phase 0 refactor and baseline gate](phase-0-refactor-baseline.md) before starting Increment 3.

## Current implementation checkpoint (2026-12-15)

- Angular Product Admin sign-in boundary, tenant directory, and create form are implemented.
- Local Keycloak realm, YARP gateway, and Tenant Management API now exist as separate deployables. The API validates OIDC bearer tokens and checks Product Admin subjects against its Control Plane database.
- Tenant create/list is persisted in the Control Plane. Creation records the initial Write + Tenant Admin invitation and an Accounting-provisioning outbox message in the same transaction.
- Tenant invitation acceptance, membership administration, the Accounting provisioning worker, disable/reactivate controls, and the core profile API/UI are implemented. The local smoke script exercises provisioning, profile edits, lifecycle access checks, and retry safety.
- Email delivery and invitation expiry, production migrations/credentials, and production deployment remain follow-up work.

See the [Phase 1A API contract and implementation boundary](../architecture/tenant-management-api-v1.md).

## Recommended architecture shape

Build an API microservice architecture: one Angular application with separate Product Admin and Tenant workspaces, an ASP.NET Core API Gateway, and separate Tenant Management, Accounting, Import, and Reporting services. Tenant Management owns the Tenant Management PostgreSQL database; Accounting owns the Accounting PostgreSQL database. Import and Reporting call Accounting service contracts and never connect directly to its database. Use separate credentials for the two database owners. Product Admin routes go only to Tenant Management; accounting endpoints enforce tenant membership and RLS. The technical component view is in [the architecture diagrams](../architecture/technical-architecture-diagrams.md).

Keep the gateway and service APIs independently deployable, with versioned HTTP/event contracts. Keep accounting posting rules together inside the Accounting service. Do not create additional services per feature. Add queue workers with Import and Reporting, then Document AI, in their planned increments.

Suggested backend modules:

1. **Identity and access:** login integration, platform roles, tenant memberships, Read-only/Write access, Tenant Admin permission, invitations and deactivation.
2. **Product Admin:** tenant directory, create tenant, provision initial Tenant Admin, disable/reactivate tenant.
3. **Tenant profile and setup:** profile, registration details, committee/trustees/signatories, financial-year setup and lock, precision, chart seed/configuration, account mappings, opening journal.
4. **Ledger:** transaction drafts, posting, balanced journal lines, transfers, reversals, FY close/reopen.
5. **Evidence and assistance:** private document metadata/storage, scanning, OCR, local Ollama extraction drafts, access checks and retention.
6. **Reporting:** Income & Expense and Balance Sheet from posted ledger data, comparative values, export generation.
7. **Operations:** structured troubleshooting logs, correlation IDs, health/readiness, backup and recovery procedures.

## Implementation increments

### Increment 1A — Product Admin provisioning and core tenant profile

- Create a pending Trust/Society record in Control Plane with its canonical UUID, provision its matching Accounting tenant root with the same UUID, then activate and invite the initial Tenant Admin. Provisioning must be retryable and reconciled if either DB step fails.
- Tenant Admin completes core organization profile and descriptive registration details. Governance profile records are a separate Phase 1B pending agreement on fields and rules.
- Product Admin directory displays only approved Control Plane metadata and does not query Accounting.
- Enforce Product Admin / tenant boundary and initial user permissions. Product Admin must not read accounting data or evidence.

**Exit criteria:** Product Admin can create a tenant; the initial Tenant Admin can accept an invitation and complete the agreed profile; lifecycle/access boundaries are enforced across both databases.

### Increment 1B — Governance profile records (if included in the first profile milestone)

- Add committee members, trustees, designation references, effective dates, and signatories after required fields and rules are confirmed.

### Increment 2 — Accounting setup and opening balances

- Configure the tenant's chart, account defaults, financial year, and precision.
- Enter opening balances as one balanced opening journal; transactions stay unavailable until setup completes.
- Deliverable: accounting setup is ready for manual transactions.

#### Phase 2A — Financial-year settings

- Accounting stores one tenant-scoped settings row with INR, cash basis, precision 2 or 4, and an annual start month/day. Defaults are 1 April and precision 2.
- Tenant members can view settings. Tenant Admins can edit and explicitly lock the annual start date. A lock cannot be reversed through the application.
- The commencement flag is stored against the financial-year start and affects comparative presentation only. Current FY dates use the India calendar date.
- Settings updates use a version check to prevent overwriting concurrent changes. Recurring 29 February starts are rejected.
- The posting increment must lock the financial-year dates in the same database transaction as the first booked journal, including the opening journal. No journal posting exists yet.
- Existing tenants receive defaults on first settings access. New tenants receive defaults during Accounting provisioning.

#### Phase 2B — Chart of Accounts

- Each tenant receives a 32-account starter chart on first access, including 5910 Reimbursement. Classification and report-group catalogs are controlled references. Multiple bank accounts can share the Bank classification with distinct tenant account codes.
- Tenant Admins manage accounts and transaction defaults. Members can view the chart. Defaults are validated against the tenant, account type and posting status.
- Deletion sets a flag and preserves the account. System-controlled accounts and accounts used as defaults cannot be deleted. 3310 and 4220 remain protected and non-postable pending the relevant system or accountant workflow.
- Account changes use version checks. Tenant chart data is protected by PostgreSQL RLS and tenant-aware foreign keys. Normal debit/credit sides are defined by classification, including accumulated depreciation as credit.
- The opening journal and transaction posting are still pending. The posting increment must enforce account eligibility and retain historical references.

#### Phase 2C — Opening balances

- Tenant Admins post one opening journal dated at the current financial-year start. Members can view the posted journal.
- Use active balance-sheet accounts, including the system-controlled accumulated-results account for opening surplus or deficit. Income and expense accounts are excluded.
- Each account appears once with a debit or credit at the configured precision. Totals must balance. An explicit zero-balance confirmation creates an empty opening journal.
- Posting, journal lines and the financial-year lock are saved in one transaction. Duplicate submissions are rejected. Referenced accounts cannot be deleted or recoded.
- Posted opening journals are immutable in this increment. Correction and reversal workflows remain for Increment 3. Future normal posting must require an opening journal for the relevant financial year.

### Increment 3 — Manual transaction capture and ledger

- Transaction list, details, date/type/amount/description, account split, tenant defaults with per-booking override.
- Save unposted, post during booking, or post from dashboard. Generate balanced lines server-side.
- Tenant Admin can reverse posted transactions; corrections preserve the original entry.
- Full FY close; only Tenant Admin can reopen. No close validation checklist in V1.
- Operational troubleshooting logs only; durable accounting audit trail deferred.

### Increment 4 — V1 reports

- Conventional Income & Expense and simplified Balance Sheet.
- CY/PY columns using available imported history; unavailable/not-applicable states.
- Initial sign-off fields, with additional signatories deferred.
- PDF/Excel export; repeatable output from posted data.

### Increment 5 — Queued historical import

- Template upload creates a tenant-scoped import batch and transactional outbox record; RabbitMQ dispatches it to the background import worker.
- Worker processes asynchronously, reports batch progress/status, validates rows/control totals, stores accepted rows and row errors, and exposes invalid-row export/correction in the UI.
- Use SignalR for live status notifications. Persist status first; clients fetch authoritative state from the API and poll while disconnected/reconnect.
- Control totals for income, expenses, cash/bank opening and closing, and debits/credits.
- Make retries/redelivery safe within a batch so queue delivery does not post a row twice. Do not implement cross-upload duplicate detection in V1; re-uploading accepted rows may duplicate them.

### Increment 6 — Receipt and bill assistance

- Private upload, scanning, OCR as needed, small local Ollama model, structured extraction, human review, then ordinary posting flow.
- Do not send receipt contents to external LLM endpoints. Validate every account reference against the active tenant.

## V1 release boundary and sequencing

V1 is the release containing Increments 1A through 6; “Increment 1A” is only the first build slice. The order deliberately puts profile/provisioning, accounting setup, and manual posting before AI, imports, and reports, but does not remove those later increments from V1. The V1 report set is limited to Income & Expense and simplified Balance Sheet. Comparative prior-year values depend on imported history and display Unavailable/Not Applicable if the conditions in the requirements apply.

The profile data and reporting dependencies are separated by phase: core tenant profile/address/contact/registration fields are Increment 1A; committee, trustee, designation, and signatory records are Increment 1B. They are not dependencies for transaction posting. Report-footer fields still need a minimum V1 sign-off decision before report acceptance.

Import spreadsheet uploads are persisted as a batch plus per-row results in Accounting before queue dispatch; receipt/bill files remain individual private evidence documents. The same `tenant_id` UUID and actor/user UUIDs cross the service boundary, but no database foreign key crosses the Tenant Management and Accounting databases. Service authorization and provisioning/reconciliation enforce those references.

## Build sequencing notes

- Keep Increment 1A limited to Product Admin, tenant identity/membership, the agreed core profile, and cross-database provisioning. Keep accounting settings, chart defaults, and the opening journal for Increment 2.
- Implement API authorization and tenant scoping before adding accounting workflows.
- Use migrations and seeded reference data for statuses, entity types, access levels, and chart defaults.
- Avoid adding more microservices than the four agreed business services; add supporting workers only for asynchronous workloads.
- Keycloak is the selected identity provider. Record production hosting/recovery, report rendering, and database topology decisions before production deployment.

# V1 module implementation plan

**Status:** Proposed build plan based on current product decisions. Start with tenant provisioning and accounting setup; do not begin with AI or reporting.

## Recommended architecture shape

Build a modular monolith: one Angular application with separate Product Admin and Tenant workspaces, one ASP.NET Core API organized by business modules, PostgreSQL for application/accounting data, private object storage for evidence, and a background worker for document extraction and report exports. Keep Product Admin authorization and data access separate from tenant accounting authorization. Begin with separate schemas/roles or databases only after selecting the deployment boundary; never give Product Admin routes access to accounting queries.

Suggested backend modules:

1. **Identity and access:** login integration, platform roles, tenant memberships, Read-only/Write access, Tenant Admin permission, invitations and deactivation.
2. **Product Admin:** tenant directory, create tenant, provision initial Tenant Admin, disable/reactivate tenant.
3. **Tenant profile and setup:** profile, registration details, committee/trustees/signatories, financial-year setup and lock, precision, chart seed/configuration, account mappings, opening journal.
4. **Ledger:** transaction drafts, posting, balanced journal lines, transfers, reversals, FY close/reopen.
5. **Evidence and assistance:** private document metadata/storage, scanning, OCR, local Ollama extraction drafts, access checks and retention.
6. **Reporting:** Income & Expense and Balance Sheet from posted ledger data, comparative values, export generation.
7. **Operations:** structured troubleshooting logs, correlation IDs, health/readiness, backup and recovery procedures.

## Implementation increments

### Increment 1 — Product Admin provisioning and tenant setup (start here)

- Create Trust/Society tenant, default FY (1 April–31 March), currency precision (2 default/4 option), and initial Tenant Admin invitation.
- Tenant Admin completes profile, contacts, registration details, committee/trustee/signatory records.
- Seed the approved starter chart; keep account 4220 non-postable. Configure tenant default account mappings.
- Configure and lock FY after first booked transaction. Provide a setup status page.
- Enter opening balances as one balanced opening journal; transactions stay unavailable until setup completes.
- Enforce Product Admin / tenant boundary and initial user permissions. Product Admin must not read accounting data or evidence.

**Exit criteria:** A tenant can be provisioned, its initial admin can sign in, finish required setup, save a balanced opening journal, and the system prevents cross-tenant access and unauthorized changes.

### Increment 2 — Manual transaction capture and ledger

- Transaction list, details, date/type/amount/description, account split, tenant defaults with per-booking override.
- Save unposted, post during booking, or post from dashboard. Generate balanced lines server-side.
- Tenant Admin can reverse posted transactions; corrections preserve the original entry.
- Full FY close; only Tenant Admin can reopen. No close validation checklist in V1.
- Operational troubleshooting logs only; durable accounting audit trail deferred.

### Increment 3 — V1 reports

- Conventional Income & Expense and simplified Balance Sheet.
- CY/PY columns using available imported history; unavailable/not-applicable states.
- Initial sign-off fields, with additional signatories deferred.
- PDF/Excel export; repeatable output from posted data.

### Increment 4 — Historical import

- Template upload, row validation, error display and invalid-row export/correction.
- Control totals for income, expenses, cash/bank opening and closing, and debits/credits.
- No duplicate/idempotency detection in V1. Warn users that re-importing accepted rows may duplicate them.

### Increment 5 — Receipt and bill assistance

- Private upload, scanning, OCR as needed, small local Ollama model, structured extraction, human review, then ordinary posting flow.
- Do not send receipt contents to external LLM endpoints. Validate every account reference against the active tenant.

## Build sequencing notes

- Keep the first increment limited to Product Admin, tenant identity/membership, profile, accounting settings, chart defaults, and opening journal.
- Implement API authorization and tenant scoping before adding accounting workflows.
- Use migrations and seeded reference data for statuses, entity types, access levels, and chart defaults.
- Do not add microservices until operational or scaling evidence justifies them.
- Avoid making framework/provider choices for authentication, hosting, report rendering, and database topology implicit; record them before production deployment.

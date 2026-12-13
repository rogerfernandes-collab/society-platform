# 0007 — V1 transaction capture and tenant setup

- **Status:** Accepted, with listed accountant and workflow details still open
- **Date:** 2026-12-07
- **Owners / reviewers:** Product owner; pilot accountant for accounting/report approval

## Decision

### Tenant and accounting setup

- Each customer is a Trust or Society tenant in the Maharashtra-first V1. Product Admin provisions tenants and manages their users; Product Admin may disable/reactivate a tenant but cannot access its accounting records or documents.
- FY defaults to 1 April–31 March and can be configured during initial setup. Once any transaction is booked, ordinary FY-date changes are locked; a correction requires a controlled migration.
- Opening balances are dated at the start of the current FY. The user enters only applicable balances; zero rows for unused accounts are not required. The opening setup must balance before ordinary transaction booking is enabled.
- Midyear onboarding can optionally import transactions from the start of the current FY. Backdated transactions within the open FY are allowed. FY close is a tenant-administered operation.
- The “commenced this FY” flag changes prior-year comparative presentation only (`Not Applicable`). It does not remove the need to represent current-FY opening balances or earlier current-FY activity when applicable.
- Tenant profile fields include name, address, contact details, entity type, registration details, committee members, trustees, and report signatories.
- Seed the Phase 1A registration-type master with Maharashtra Society, Maharashtra Public Trust, and Maharashtra Private Trust. Registration type, number, registering authority, and date are required; evidence is optional. These values are descriptive and do not trigger eligibility checks.

### Transactions and posting

- A transaction records date, type (income, expense, or transfer), amount, free-text description, and account allocation. Allocations can split across accounts. The ledger service creates balanced double-entry lines and rejects unbalanced postings.
- Tenant Admin configures default ledger-account mappings per transaction type. A user may override the configured accounts for a booking. Durable change history is deferred with the accounting audit trail.
- Reimbursement is a separate expense account. Category-specific details and evidence, including claimant, claim reference, and reimbursement evidence, are optional in V1.
- Write users may save unposted transactions, post while booking, or post later from the transaction dashboard. Tenant Admins may also post, reverse posted transactions, and close/reopen periods/FYs. Reversals preserve the original and link corrective entries. No Maker/Checker approval is used.
- V1 uses cash basis. Amount precision is tenant-configurable: 2 decimal places by default or 4; storage supports four decimal places.

### Import, reports, and AI

- Prior-year and optional current-FY imports include date, income/expense/transfer type, amount, description, account allocations, and cash/bank account. No evidence files or external references are required in the import.
- Import validation is row-level. Invalid rows appear in the UI and can be exported for correction and re-upload. The importer checks income, expense, cash/bank opening/closing balances, and debit/credit control totals. Detailed tolerance and partial-acceptance semantics remain to be finalized.
- Import files are processed asynchronously through RabbitMQ and a background worker. The API records a tenant-scoped batch plus an outbox message; the UI displays batch progress and errors using SignalR with persisted API status as the source of truth. Queue redelivery within one batch must not post a row twice. Cross-upload duplicate detection/idempotency is excluded from V1; re-uploading accepted rows can create duplicates.
- Previous-year values show `Unavailable` when data is not imported, or `Not Applicable` when the tenant commenced in that FY.
- V1 reports are Income & Expense and a simplified Balance Sheet. Clearer V1 groupings are preferred over source-statement headings; accountant approval is required. The source P&L discrepancy remains unresolved.
- V1 includes AI-assisted reading of income receipts and paid-bill evidence using a small model served locally by Ollama, with OCR as needed. Receipt content is not sent to an external LLM endpoint. AI produces a tenant-scoped unposted draft; a Write user reviews it and chooses whether to post. The server validates every account/record reference against the active tenant.
- Evidence files are PDF, Word, Excel, PNG, JPG/JPEG, up to 2 MB each; retained for one year after the associated FY. Access is limited to the uploader and Tenant Admin.

### Access boundaries

- Tenant accounting levels remain Read-only and Write. Tenant Admin is an added permission that allows profile, committee/trustee/signatory, user-invitation/deactivation, posting, reversal, and period/FY administration; it is not a third accounting access level.
- The initial Tenant Admin receives Write plus Tenant Admin. A user identity may have memberships in multiple tenants.
- Product Admin can provision tenants, manage tenant users, and disable/reactivate tenants, but cannot access tenant accounting data or documents.
- Product Admin enters tenant name, Trust/Society type, and initial admin email. Its directory shows tenant name, type, and lifecycle status only; the Accounting database owns the authoritative organization profile.
- Product Admin may disable/reactivate a tenant. Disable blocks tenant API requests immediately and invalidates active application sessions while preserving tenant data.
- Use Keycloak with OIDC for sign-in. Product Admin does not require MFA in V1. Bootstrap the first Product Admin with a unique temporary password managed by Keycloak and force a password change at first login. Do not store credentials in application databases. See [Decision 0012](0012-keycloak-identity-provider.md) for local setup and production items still open.
- Control Plane and Accounting are separate PostgreSQL databases under [Decision 0008](0008-control-plane-and-accounting-databases.md); the Control Plane owns the canonical tenant UUID.

## Consequences and remaining decisions

- Accountant approval is still required for the chart (including proposed additional categories), tenant default mappings, report groupings, Balance Sheet treatment, and sample statement mismatch.
- Confirm report signatory labels/requirements: three trustees plus CA Membership No./UDIN versus office-bearer and auditor lines in source samples.
- Define detailed save/post/reverse/close/reopen transitions, close validation, audit fields, and reopening controls.
- Finalize opening-balance account applicability and whether setup is entered as one balanced opening journal or generated from per-account amounts.
- Finalize import template, transfer representation, idempotency key, partial acceptance, and control-total tolerances.
- Select and benchmark the Ollama model and OCR implementation; define scanning and retention/deletion of derived extraction data while preserving tenant isolation.
- Receipt issuance remains out of V1. No application-issued receipts or receipt numbering are implemented.

## References

- [Requirements](../product/requirements.md)
- [Build readiness](../product/build-readiness.md)
- [Chart of Accounts](../domain/chart-of-accounts.md)
- [Transaction capture](../domain/transaction-capture.md)
- [V1 report samples](../product/report-samples.md)

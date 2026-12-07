# 0005 — V1 entity, accounting, and transaction scope

- **Status:** Accepted
- **Date:** 2026-12-04
- **Owners / reviewers:** Product owner

## Context

The accounting core needs a defined V1 entity segment, accounting basis, onboarding balance gate, and initial transaction catalogue.

## Decision

- V1 product entity categories are **Trust** and **Society** in Maharashtra. Registration details may be stored as profile data, but V1 does not verify legal/reporting eligibility or gate onboarding on it.
- V1 uses **cash-basis** income and expense recording. Accrual and hybrid methods are deferred to a later phase.
- Each tenant enters or imports applicable opening balances at the start of the current financial year before ordinary transaction booking. Unused accounts do not need explicit zero rows. The generated opening journal must balance. The “commenced this FY” flag controls prior-year comparison display only; it does not replace opening balances where the tenant had current-FY activity before onboarding.
- Initial V1 income categories: membership fees, donations, bank interest, rental income.
- Initial V1 expense categories: rent payments, utility bills, repairs and maintenance, meeting expenses, food and beverages, materials for maintenance, miscellaneous expenditure, reimbursements.
- Reimbursements post to a separate reimbursement expense account and are recognized when paid under V1 cash-basis rules.
- Own-account transfers remain supported and must not be classified as income or expense.
- Minimum normal transaction fields are date, type, amount, and free-text description. A transaction may split across multiple accounts; allocation totals must equal the entered total and the system-generated debit/credit journal must balance.
- Tenant amount precision is selectable as 2 decimal places (default) or 4 decimal places; store up to 4 decimal places.
- Import prior-year transactions as a traceable batch to supply comparative report values; optionally import earlier transactions from the current FY when onboarding midyear. Normal transaction entry can be backdated within the open FY after opening setup is complete.
- Tenant accounting access levels are Read-only and Write, with no separate Maker/Checker approval. Write users can save and post transactions; Tenant Admin is an additional permission with wider tenant administration and accounting control rights, as detailed in Decision 0007.
- Uploaded documents are visible only to their uploader and Tenant Admins within the tenant.
- Direct UI entry and V1 AI-assisted receipt/bill drafts are supported. AI cannot create accounts or post. See Decision 0007 for the review and tenant-boundary rules.

## Consequences and remaining detail

- Seed the starter chart with the income and expense account groupings; pilot accountant approval and tenant chart management permissions remain to be defined.
- Confirm applicable opening accounts and evidence/review expectations with the pilot accountant; FY default/lock and mid-year onboarding behavior are decided in Decision 0007.
- Define the prior-year transaction import format, account mapping, validation, and control totals.
- Confirm reimbursement required fields and evidence with the pilot accountant; V1 requires claimant, claim reference, and receipt/claim evidence before posting.
- Application-issued receipts and receipt numbering are deferred from V1; externally issued receipts may be uploaded as evidence.
- Keep unpaid bills, unreceived income, accruals, and hybrid accounting out of V1 cash-basis posting.
- See [decision 0007](0007-v1-capture-and-tenant-setup.md) for the clarified V1 transaction and tenant-setup rules.

## References

- [Scope and boundaries](../product/scope.md)
- [Product requirements](../product/requirements.md)
- [Transaction capture design](../domain/transaction-capture.md)
- [Build readiness and open business decisions](../product/build-readiness.md)
- [V1 basic reporting](0004-v1-basic-reporting.md)

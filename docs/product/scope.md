# Scope and boundaries

**Status:** Draft, based on initial product notes

## Proposed first release

1. Product-company-admin-provisioned SaaS tenants and initial user access; no public self-registration.
2. Society profile and committee history, with effective dates and report-ready snapshots.
3. Configurable chart of accounts and double-entry transaction recording.
4. Manual entry plus AI-assisted reading of income receipts and paid-bill evidence, producing drafts for explicit human review.
5. Evidence attachment for bills and receipts, linked to the resulting transaction.
6. Basic financial reports: Income & Expense (Income & Expenditure/P&L) and Balance Sheet, with Current Year/Previous Year comparisons and the previously requested sign-off/export requirements.
7. Separate product-company tenant administration and tenant-scoped trust user access (Read-only/Write), plus audit trail.

V1 entity categories are **Trust** and **Society**. Tenant Admins manage tenant profile data. V1 does not verify legal/reporting eligibility or block onboarding on that basis; registration information is descriptive profile data only.

V1 uses cash-basis accounting. Accrual and hybrid methods are deferred. Opening balances can be entered manually or imported at FY start and must balance before ordinary transactions are booked. Only applicable accounts are entered; unused accounts need no explicit zero row. The FY defaults to 1 April–31 March, may be set during initial setup, and locks after a transaction is booked. Midyear import of current-FY activity is optional; backdated entries are allowed within an open FY. Onboarding records whether the tenant commenced in the current FY; that flag controls prior-year comparison display, not current-FY opening balances.

Tenant currency precision is configurable to 2 or 4 decimal places, defaulting to 2. The ledger stores amounts at up to 4 decimal places and validates amounts against the tenant setting.

Initial supported transaction categories are:

- **Income:** membership fees, donations, bank interest, rental income.
- **Expenses:** rent payments, utility bills, repairs and maintenance, meeting expenses, food and beverages, maintenance materials, miscellaneous expenditure, reimbursements.
- **Transfer:** retain the previously specified transfer transaction so moving funds between the tenant's own accounts does not count as income or expense.

The minimum transaction form requires date, transaction type (income, expense, or own-account transfer), amount, free-text description, and one or more account allocations. The system creates balanced debit/credit lines and rejects a transaction unless total debits equal total credits. Tenant Admin configures default ledger accounts per transaction type; users may override them while booking. Category-specific metadata and evidence are optional except reimbursement claimant, claim reference, and receipt/claim evidence, which are required before posting.

V1 is initially offered to Trust and Society tenant profiles in Maharashtra. No statutory eligibility verification or legal-status decision is part of V1; see [decision 0003](../decisions/0003-v1-maharashtra-scope.md).

## V1 reporting scope

- **Income & Expense (Income & Expenditure / P&L):** posted income and expense totals for a selected financial year, net surplus/deficit, and comparative values.
- **Balance Sheet:** assets, liabilities, and funds/equity balances as at a selected reporting date, with comparative values. The V1 report is an account-based workpaper, not the statutory Schedule VIII form.
- Exclude drafts and void entries. Transfers, opening balances, and other balance-sheet movements must not inflate income or expenses.
- Both reports include Current Year/Previous Year comparison where data exists, signature fields pending confirmation, and PDF/Excel output. Previous-year transaction imports supply comparative activity; missing data shows Unavailable and a tenant commenced in that FY shows Not Applicable. Confirm exact layout and Balance Sheet classifications with the pilot accountant.
- Both reports are internal accounting workpapers, not statutory Schedule VIII/IX filings or audited statements.

The earlier catalogue below is future-phase discovery input, not a V1 commitment.

## Later-phase report catalogue from discovery notes

- Trial balance and general ledger as at the financial year end.
- Daily cash book and separate books for each bank account.
- Bank statement/passbook evidence and year-end reconciliation workpapers.
- Fixed deposit register/evidence and interest information.
- Exact statutory Schedule VIII Balance Sheet, Schedule IX Income & Expenditure account, and Schedule IX-C income statement, when applicable and approved by the accountant.

The exact report fields, schedules, eligibility, and supported versions require domain and legal review. These statutory schedules and additional books are deferred beyond V1.

## Explicitly deferred

- Other state jurisdictions and reporting regimes outside the Maharashtra Charity Commissioner path.
- Trial balance, general ledger, cash book, bank book/passbook, Receipt & Payment, and full accountant workpaper bundle.
- Statutory Schedule VII-A, VIII, IX, IX-A/B/C/D, Rule 19 diagnostics, and direct filing.
- Customer-facing report template editor.
- Application-issued/numbered receipts (externally issued receipts may still be uploaded as evidence).

- Automatic bank statement reconciliation or matching.
- Direct filing/submission to the Charity Commissioner portal.
- Automated legal/compliance determinations.
- Fully autonomous AI posting or report sign-off.

## Open questions

- Confirm applicable opening-balance accounts and review/evidence expectations with the pilot accountant.
- Confirm whether accountants need tenant access or receive exported workpapers only.
- Confirm the report layouts with the pilot accountant using the draft [sample reports](report-samples.md), which now reflect the supplied reference statements.

## Editable reports

Long-term report templates are intended to be configuration-driven and editable without code changes. For V1, use a controlled basic report layout; defer a customer-facing template editor unless it is confirmed as a launch need. Layout, account mappings, and statutory calculation rules remain separately versioned. See [reports and exports](reports-exports.md) and [decision 0004](../decisions/0004-v1-basic-reporting.md).



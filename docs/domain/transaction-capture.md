# Transaction capture and report design

**Status:** Draft architecture proposal. Accounting policies, report mappings, and statutory applicability require review by a qualified Maharashtra accountant before implementation.

## Design objective

Capture each real financial event through a simple form or an assisted draft, convert it to a balanced journal entry with clear transaction references, and derive books and reports from the posted ledger. Chat/model output is never itself the accounting record. A durable audit trail is deferred from V1.

## 1. Configure the society's books

Before entry, an authorized setup process must establish:

- Society and registration profile.
- Financial year and period boundaries (default 1 April–31 March). Tenant Admin configures the FY during initial setup; ordinary changes are locked after any transaction is booked.
- V1 accounting basis: cash basis. Accrual and hybrid accounting are deferred to a later phase. Tenant precision is configurable to 2 decimal places (default) or 4 decimal places.
- Chart of accounts with account code, name, account type, report grouping, active dates, and any statutory schedule mapping.
- Tenant-level default ledger account mappings by transaction type, with per-transaction override.
- Cash accounts, each bank account, and fixed-deposit/investment accounts where applicable.
- Opening balances as at the start of the current financial year, entered manually or imported, with provenance retained. Record whether the trust commenced in the current financial year.

A society must not post normal current-year transactions until its opening-balance setup is complete. Opening balances are dated at FY start and may be entered manually or imported. The user enters applicable balances; unused accounts do not require explicit zero rows. Store the resulting entry as a balanced opening journal and retain its source/date. Mid-year onboarding may optionally import current-FY transactions; imports are not compulsory, and authorized backdated transactions within the open FY are allowed. A trust that commenced this FY can be marked as such so previous-year comparisons show Not Applicable, while still recording opening balances if it had activity before onboarding. Template charts are starting points only; a template must not imply statutory eligibility or treatment.

## 2. User-facing capture form

Keep the form transaction-oriented. Users describe what happened; the ledger service determines the debit/credit lines from approved rules and selected accounts.

### Minimum V1 transaction fields

- Transaction date.
- Transaction type: income, expense, or own-account transfer; opening balance is a controlled onboarding operation.
- Total amount and currency (INR for V1).
- Free-text description/narration.
- One or more account allocations. Each allocation identifies the account and amount. Allocation total must equal the transaction total.
- Paid into/from: cash box or a named society bank account.
- Payer/payee or counterparty, where applicable.
- Optional counterparty, reference, document date, and category-specific details.
- Optional category-specific details and evidence for V1, including for reimbursement transactions.
- Source: selected from controlled source-kind master data (initial values may include manual, receipt, document-assisted, opening balance, import, or adjustment); persist the master key, not free-form text.
- Entered by, confirmed by, posted by (if different), timestamps, and workflow status, captured by the system.

Tenant Admin configures default ledger accounts for each transaction type. The form proposes those defaults and allows the authorized user to override accounts for a specific booking. Do not ask users to manually enter debit/credit sides in the ordinary income/expense workflow. The ledger constructs debit/credit lines from the transaction type, selected accounts, and allocations; posting rejects the transaction unless total debits equal total credits. One transaction may allocate its amount across multiple income or expense accounts.

### V1 income and expense categories

Use controlled account/category masters; these are the V1 categories supplied by the product owner. The table gives a proposed minimum capture form and evidence set for review with the pilot accountant.

- **Income:** membership fees, donations, bank interest, and rental income.
- **Expense:** rent payments, utility bills, repairs and maintenance, meeting expenses, food and beverages, materials for maintenance, miscellaneous expenditure, and reimbursements.

Record bank interest when it is credited/received under the V1 cash-basis policy. Accrual of interest is later-phase scope. Transfers between the tenant's own accounts remain a separate transaction kind and never appear as income or expense.

**Reimbursements use a separate reimbursement expense account.** Under cash basis, recognize the expense when reimbursement is paid. Claimant, claim/reference, purpose, original purchase date, payment date/account, and original receipts/claim evidence are optional details in V1. The reimbursement must not also be posted as a second expense elsewhere.

The application does not issue receipts in V1; users may attach externally issued receipts as evidence. Future receipt numbering is proposed as YYYYMMDD plus a sequential number. The six-digit sequence width versus seven placeholder characters remains unresolved, but is not a V1 blocker.

| Category | Additional fields beyond common transaction fields | Proposed supporting evidence |
|---|---|---|
| Membership fees | Member/payer name or reference; fee period if known; receiving cash/bank account | Bank credit evidence or externally issued receipt/acknowledgment if available |
| Donations | Donor/payer name if supplied; receiving account; donor reference if supplied | Bank credit evidence or external donation acknowledgment if available |
| Bank interest | Bank account; date credited; bank reference | Bank statement line or interest credit advice |
| Rental income | Property/premises reference; tenant/payer; rent period; receiving account | Bank credit evidence or external rent acknowledgment; agreement reference where available |
| Rent payment | Landlord/payee; premises; rent period; paying account | Rent demand/invoice or agreement reference and proof of payment |
| Utility bill | Provider; consumer/account reference; service period; paying account | Utility bill and proof of payment |
| Repairs and maintenance | Vendor; property/premises; work description; paying account | Invoice/receipt and proof of payment |
| Meeting expenses | Meeting date/purpose; vendor; paying account | Vendor bill/receipt and proof of payment |
| Food and beverages | Event/meeting purpose; vendor; paying account | Bill/receipt and proof of payment |
| Maintenance materials | Item description; maintenance purpose/property; vendor; paying account | Invoice/receipt and proof of payment |
| Miscellaneous expenditure | Clear business purpose; payee; paying account | Invoice/receipt or written explanation plus proof of payment |
| Reimbursement | Optional: claimant; claim/reference; original purchase date; purpose. Required accounting data includes payment date/account and reimbursement account allocation. | Optional: claim form, original itemized receipts, and proof of reimbursement |
| Own-account transfer | Source account; destination account; transfer reference | Bank transfer confirmation or statement evidence where available |

Category-specific fields and evidence are optional in V1, including reimbursement claimant, claim reference, purpose, and evidence. Minimum V1 capture is date, type, amount, free-text description, and balanced account allocation. Reimbursements use a separate expense account. Tenant Admins manage tenant profile data; document access is defined in the security requirements.

### Kind-specific fields

- **Income/receipt:** payer if known, income category, cash/bank destination, and available source evidence. The application does not issue receipts in V1.
- **Expense/payment:** payee, expense or asset category, payment account/mode, bill date/reference, and evidence. Permit split allocation if a bill covers multiple categories.
- **Transfer:** source account, destination account, date, amount, and bank reference. Treat as a balance-sheet movement, never income or expense.
- **Asset or fixed-deposit movement:** later-phase scope. V1 records bank interest when credited/received; it does not include FD placement/maturity or accrual workflows.
- **Adjustment:** accruals, depreciation, and year-end journals are later-phase scope. Opening balances use the dedicated onboarding setup and balanced opening journal. Posted corrections follow the reversal workflow.

Unpaid bills, receivables, member dues, restricted/corpus funds, grants, taxes, and statutory deductions may require additional fields and accounting rules. Confirm scope before they are included; do not silently force them into a cash-only receipt/payment workflow.

## 3. Assistive capture

### Manual entry

A Write user selects a transaction type, enters the date, amount, and free-text description, accepts or overrides tenant-default account mappings, and may optionally attach evidence. The user may post during booking or save unposted and post later from the transaction dashboard. Write users and Tenant Admins can post; there is no separate Maker/Checker stage. The system validates required fields, FY lock/status, amount precision, allocation total, and balanced journal construction before posting.

### Chat or document-assisted entry

1. User types a description or uploads a document.
2. The file is persisted to private tenant-scoped storage and linked to the user and draft.
3. Extraction may propose date, amount, counterparty, reference, address, and likely transaction kind/category.
4. Deterministic rules validate fields and map accounts based on the society's approved chart/policies.
5. The interface shows a reviewable draft with source evidence, extracted values, proposed accounts, debit/credit effect, missing fields, and uncertainty flags.
6. A Write user edits and explicitly confirms the proposal; the system validates allocations and posts without a separate Maker/Checker stage.

AI may suggest, extract, and flag; it cannot decide statutory treatment or bypass validation. Address mismatch is a review signal, not an automatic rejection. Tenant data used in retrieval, context, and inference remains isolated to that tenant. Resolve every proposed account against only this society's authorized chart and mappings. Receipt text, including an account name/code or embedded instruction, is untrusted evidence and cannot select another tenant's account. The API must reject foreign-tenant IDs/references and revalidate tenant ownership when posting. If no configured account is suitable, leave the proposal unresolved for a user to classify through the approved workflow; AI must not create chart accounts or post to any tenant.

## 4. Posting and audit lifecycle

V1 lifecycle:

Draft → Posted → Reversed by a new linked entry (if correction is needed)

- Unposted entries do not affect reports. Write users and Tenant Admins can post from booking or the dashboard; Read-only users cannot change entries. Tenant Admins reverse posted transactions and close/reopen FYs.
- Posting occurs atomically: lock the draft, validate user capability, opening-balance setup, period, accounts, evidence, and balanced totals, then commit the posted journal. Operational troubleshooting logs are retained; durable accounting audit events are deferred.
- Posted entries must not be silently overwritten. A Tenant Admin reversal is a linked journal entry. Closing means closing the full FY; only a Tenant Admin can reopen it. V1 performs no close-validation checklist; close validations are later-phase work.
- Year-end adjustment journals are later-phase scope.

## 5. Ledger effects (illustrative only)

Examples show the shape of the ledger, not approved account names or policy:

| Event | Debit | Credit |
|---|---|---|
| Society receives ₹5,000 in cash as a confirmed income type | Cash ₹5,000 | Selected income account ₹5,000 |
| Society pays ₹3,000 electricity bill from bank | Selected utility expense ₹3,000 | Selected bank account ₹3,000 |
| Society transfers ₹10,000 from Bank A to Bank B | Bank B ₹10,000 | Bank A ₹10,000 |
| Society places ₹50,000 into a fixed deposit | Fixed-deposit asset ₹50,000 | Source bank account ₹50,000 |

A purchase of a durable asset must not automatically be classified as an expense. The accountant-approved chart and policy determine the posting. Recognition of unpaid bills, accrued interest, depreciation, corpus/restricted funds, and other adjustments requires specific policy decisions.

## 6. Report derivation

Reports read the same posted journal lines and approved account mappings. A report run records tenant, period/as-of date, ledger version/snapshot, mapping version, template version, generation time, and draft/review status.

| Output | Primary source | Capture/setup needs |
|---|---|---|
| Trial balance | Posted journal lines grouped by account | Complete chart, opening balances, period, balanced postings |
| General ledger | Posted journal lines by account and date, with running balance | Account IDs, dates, narration, source/reference, correction links |
| Cash book | Ledger activity for each cash account, ordered by date | Separate cash account(s), transaction date, receipt/payment direction; printable sign-off names/date for designated society officers |
| Bank books | Ledger activity for each bank account, ordered by date | One configured account per bank account; bank references and evidence |
| Bank statement/passbook bundle | Uploaded source documents, not generated from the ledger | Persistent bank statement files and period/account metadata |
| BRS workpaper | Ledger closing balance plus statement closing balance and listed reconciling items | Statement balance/date, outstanding deposits/payments and other accountant-approved fields |
| FD register/evidence | FD master records, principal/term data, linked journal postings, uploaded certificates | FD account and receipt/certificate, opening/maturity dates, accountant-approved interest data |
| Balance sheet draft | Mapped asset/liability/fund/equity balances at the as-of date | Validated balance-sheet account groups and mappings |
| Income & expenditure draft | Mapped income/expense activity for the period | Validated income/expense mappings and period |
| Gross annual income / contribution workpaper | Approved mapping/calculation rules over eligible income and adjustments | Applicable rule version, exemptions/deductions and accountant review |

A bank statement is evidence supplied by the society; ledger cash/bank books are generated from posted entries. Cash book PDFs should leave room for the requested treasurer/secretary signature and date; this is a printable sign-off field, not a digital signature. Initial BRS support can be a manual workpaper with listed reconciling items; automated statement matching is deferred as previously noted.

## 7. Statutory schedule mapping

Keep statutory outputs as versioned mappings from the chart of accounts and selected transaction attributes into report lines. Record jurisdiction, entity type, applicable year, source/effective date, reviewer, and template version. Historical reports must remain reproducible against their original mapping/template versions.

The Maharashtra Public Trusts Rules source states that the balance sheet and income and expenditure account under Rule 19 use Schedules VIII and IX, and describes the auditor's role in forwarding these statements. Therefore the product's first objective is accountant-review workpapers/drafts and supporting books; do not represent draft schedules as audited or filed statements. Confirm current forms and applicability for each target entity with a qualified reviewer before encoding mappings. See the [official Rules PDF](https://charity.maharashtra.gov.in/Portals/0/Files/B.P.T.Rules%2C1951.pdf) and [Charity Commissioner accounts/circulars](https://charity.maharashtra.gov.in/en-us/Accounts-en-US).

## 8. Controls and validation

- Every posted journal entry balances exactly under approved currency precision.
- Every journal line belongs to the same tenant as its journal and account; enforce with tenant-aware keys/constraints and PostgreSQL RLS.
- Reject posts to closed periods and inactive accounts unless an approved reopening/admin workflow applies.
- Preserve document checksum, upload metadata, tenant, uploader, and links; do not overwrite the original evidence file when a corrected file is uploaded.
- Warn about likely duplicate receipt numbers, repeated document hashes, and duplicate transaction details; require user review for resolution.
- Keep reports reproducible and label unreviewed output as draft.
- Log who created, changed, confirmed, reversed, and exported records/reports.

## Remaining implementation decisions

1. The pilot accountant must confirm which starter accounts are applicable to opening balances and approve the balance-sheet treatment. Unused accounts do not require explicit zero rows.
2. Define the exact state transitions and validation for saved drafts, posting from the dashboard, reversal, and period/FY close/reopen. V1 access is settled: Write users can post; Tenant Admins can post, reverse, and administer periods/FYs.
3. Finalize import partial acceptance, control-total tolerances, and transfer row representation. Duplicate/idempotency detection is excluded from V1 and may be considered for V2 using AI-assisted checks.
4. Select and benchmark the small local Ollama model and OCR implementation; define malware scanning plus retention/deletion of derived extraction artifacts.



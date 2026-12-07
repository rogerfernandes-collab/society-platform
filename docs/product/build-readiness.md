# V1 build readiness and remaining decisions

**Status:** Updated from product-owner decisions on 7 December 2026.

This page separates confirmed V1 behavior from decisions that still affect implementation. The agreed product is a Maharashtra-first SaaS for trusts and societies, with Product Admin, tenant accounting, and reporting areas. V1 includes manual and AI-assisted transaction capture, tenant-isolated evidence, historical imports, and Income & Expense and Balance Sheet reports.

## Confirmed V1 requirements

### Tenant setup and accounts

- FY defaults to 1 April–31 March and may be configured during initial setup. It is locked after any transaction is booked; ordinary edits are blocked thereafter.
- Opening balances are dated at FY start. Only applicable balances need to be provided; unused accounts need no zero row. Opening balances must balance before transaction booking is enabled.
- Midyear onboarding may optionally include imported transactions from earlier in the same FY. Backdated entries within the open FY are allowed. Closing is performed at FY level.
- “Commenced this FY” controls previous-year comparisons only. If the trust had activity earlier in the current FY, opening balances and/or imported transactions are still needed to represent the full year.
- Tenant profile setup includes name, address, contact details, entity type, registration details, committee members, trustees, and report signatories.
- The proposed starter chart is in [Chart of Accounts](../domain/chart-of-accounts.md). Income accounts such as bank interest and fixed-deposit interest remain distinct; important Balance Sheet items such as cash, bank, fixed deposits, TDS, corpus, and life membership remain separately reportable.
- Tenant Admin configures default ledger mappings by transaction type. A booking can override the defaults, with the override recorded in audit history.

### Transactions, import, and AI

- Core transaction fields are date, income/expense/transfer type, amount, free-text description, and account allocation. Allocations may split across accounts; the system generates balanced debit/credit lines.
- Reimbursements use a separate expense account and require claimant, claim reference, and supporting claim/receipt evidence before posting.
- Prior-year and optional current-FY import accepts date, transaction type, amount, description, account allocations, and cash/bank account. Evidence files and external references are not part of import.
- Import validation is row-level. Invalid rows appear in the UI and can be exported, corrected, and re-uploaded. Accepted rows must not duplicate on re-upload. Control totals include income, expense, cash/bank opening and closing balances, and balanced debits/credits.
- AI-assisted reading of income receipts and paid-bill evidence is included in V1. AI output remains an unposted draft for a Write user to review; tenant A's context and account references cannot cross into tenant B.
- Evidence accepts PDF, Word, Excel, PNG, JPG/JPEG up to 2 MB per file. Access is limited to uploader and Tenant Admin. Retention is one year after the associated FY.

### Permissions and platform boundary

- Read-only and Write are the only accounting access levels. Tenant Admin is an additional administrative permission: it can edit tenant profile/committee/trustee/signatory data, invite/deactivate tenant users, post transactions, reverse posted transactions, and close/reopen accounting periods/FYs.
- Write users can save unposted transactions, post during booking, or post later from the transaction dashboard. No Maker/Checker step is used.
- Product Admin can provision tenants, manage tenant user access, and disable/reactivate tenants. Product Admin cannot access tenant accounting data or documents.
- A separate identity/control-plane data store and accounting data store are under architecture review; see [design review](../architecture/design-review.md).

### Reports

- V1 reports are Income & Expense and a simplified Balance Sheet. Use clearer V1 groupings, with the pilot accountant approving labels and mappings.
- Comparative values use imported prior-year transactions. Show `Unavailable` where prior-year data is missing and `Not Applicable` when the trust commenced in that FY.
- Report samples retain the proposed CY/PY columns, PDF/Excel export, and signature block requirements pending the open signature decision.

## Remaining decisions and blockers

| Priority | Decision | Why it matters / next action |
|---|---|---|
| **Resolved: starter chart** | Use the product-owner supplied chart in [Chart of Accounts](../domain/chart-of-accounts.md) as the V1 baseline. Account 4220 remains non-postable pending future accountant review. | No longer a V1 build blocker. Report mappings and transaction categories must follow tenant account configuration. |
| **Resolved: Income & Expense format** | Ignore the inconsistent sample statement result and build a conventional Income & Expense report from posted income and expense accounts. | Show income, expenses, and resulting surplus/deficit with current/previous year columns when available. Do not reproduce the sample's disputed calculation. |
| **Deferred: additional report signatories** | Build the initial report footer with currently agreed fields; additional signatory fields can be added in a later report revision. | Keep report layout configurable/versioned. |
| **Resolved: posting lifecycle** | FY close means closing the full financial year. Only Tenant Admin can reopen a closed FY. V1 close has no close-validation checklist. | Add close validations in a later phase. |
| **Resolved: opening balances** | Enter opening balances as one balanced opening journal. | Validate the journal balances before setup is complete; unused accounts need no zero rows. |
| **Resolved: import idempotency** | Omit idempotency checks from V1. An AI-assisted idempotency check may be considered in V2. | V1 validates rows and control totals, but repeated accepted rows may be imported again; disclose this limitation in the import workflow. |
| **Deferred: accounting audit trail** | Move durable accounting audit events to a future requirement. | Operational troubleshooting logs remain in V1, with correlation IDs and sensitive-data redaction. |
| **Important: AI and privacy operations** | Select the small Ollama model and OCR implementation; define upload malware scanning and deletion/retention behavior for extracted text, prompts, and derived artifacts. Benchmark receipt types and required languages. | Local Ollama processing is the chosen direction; exact model, OCR, scanning, and lifecycle controls remain open. |
| **Important: tenant data separation** | Choose between separate identity/control-plane and accounting stores versus one PostgreSQL cluster with separated schemas/roles; define tenant isolation strength and operational recovery expectations. | Product Admin must not see accounting data. Architecture review recommends independent authorization/storage boundaries; final deployment shape needs operational cost and restore review. |
| **Important: audit and periods** | Define required audit event fields, retention, FY close checklist, and reopen reason/notification. | Tenant Admin actions are authorized, but audit/control details need implementation criteria. |

## Assumptions to validate while designing

1. Opening balances are balance-sheet accounts only; income and expense accounts start at zero for the selected FY. Accountant should confirm this onboarding treatment.
2. Reimbursement claimant, claim reference, and evidence are mandatory before posting. This is the interpretation of the user's “yes” to the reimbursement details question.
3. Invalid import rows are excluded while valid rows may be accepted independently; re-upload is idempotent for already accepted rows.
4. A booking can select one receiving/paying account plus split income/expense allocations using tenant defaults, unless a tenant mapping or explicit override says otherwise.
5. Proposed additional chart codes for rent, rental income, repairs, food, materials, reimbursement, and miscellaneous expense remain subject to accountant approval.

## Sequencing recommendation

1. Implement the supplied starter chart and conventional Income & Expense report; additional fields and accountant refinements can follow.
2. Specify opening-journal setup, transaction draft/post/reverse/FY close/reopen lifecycle, and import validation. Idempotency is deferred.
3. Finalize database isolation and file/AI processing boundaries.
4. Build Product Admin and tenant setup, then manual transaction capture and ledger controls.
5. Add receipt/bill AI drafts, reports, and import workflow within V1; verify each against approved accountant examples.


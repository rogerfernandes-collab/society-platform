# V1 build readiness and remaining decisions

**Status:** Updated from product-owner decisions on 7 December 2026.

This page separates confirmed V1 behavior from decisions that still affect implementation. The agreed product is a Maharashtra-first SaaS for trusts and societies, with Product Admin, tenant accounting, and reporting areas. V1 includes manual and AI-assisted transaction capture, tenant-isolated evidence, historical imports, and Income & Expense and Balance Sheet reports.

## Confirmed V1 requirements

### Tenant setup and accounts

- FY defaults to 1 April–31 March and may be configured during initial setup. It is locked after any transaction is booked; ordinary edits are blocked thereafter.
- Opening balances are dated at FY start. Only applicable balances need to be provided; unused accounts need no zero row. Opening balances must balance before transaction booking is enabled.
- Midyear onboarding may optionally include imported transactions from earlier in the same FY. Backdated entries within the open FY are allowed. Closing is performed at FY level.
- “Commenced this FY” controls previous-year comparisons only. If the trust had activity earlier in the current FY, opening balances and/or imported transactions are still needed to represent the full year.
- Phase 1A tenant profile setup includes name, address, contact details, entity type, and registration details. Committee members, trustees, and signatories are Phase 1B governance-profile work; they are not a prerequisite for tenant provisioning or manual ledger capture.
- The proposed starter chart is in [Chart of Accounts](../domain/chart-of-accounts.md). Income accounts such as bank interest and fixed-deposit interest remain distinct; important Balance Sheet items such as cash, bank, fixed deposits, TDS, corpus, and life membership remain separately reportable.
- Tenant Admin configures default ledger mappings by transaction type. A booking can override the defaults. Durable change history is deferred with the accounting audit trail.

### Transactions, import, and AI

- Core transaction fields are date, income/expense/transfer type, amount, free-text description, and account allocation. Allocations may split across accounts; the system generates balanced debit/credit lines.
- Reimbursements use a separate expense account. Category-specific details and evidence, including claimant and claim reference, are optional in V1.
- Prior-year and optional current-FY import accepts date, transaction type, amount, description, account allocations, and cash/bank account. Evidence files and external references are not part of import.
- Import validation is row-level. Invalid rows appear in the UI and can be exported, corrected, and re-uploaded. V1 has no cross-upload duplicate/idempotency detection; retry safety is limited to processing a batch without posting its rows twice. Control totals include income, expense, cash/bank opening and closing balances, and balanced debits/credits.
- AI-assisted reading of income receipts and paid-bill evidence is included in V1. AI output remains an unposted draft for a Write user to review; tenant A's context and account references cannot cross into tenant B.
- Evidence accepts PDF, Word, Excel, PNG, JPG/JPEG up to 2 MB per file. Access is limited to uploader and Tenant Admin. Retention is one year after the associated FY.

### Permissions and platform boundary

- Read-only and Write are the only accounting access levels. Tenant Admin is an additional administrative permission: it can edit tenant profile/committee/trustee/signatory data, invite/deactivate tenant users, post transactions, reverse posted transactions, and close/reopen accounting periods/FYs.
- Write users can save unposted transactions, post during booking, or post later from the transaction dashboard. No Maker/Checker step is used.
- Product Admin can provision tenants, manage tenant user access, and disable/reactivate tenants. Product Admin cannot access tenant accounting data or documents.
- Two PostgreSQL databases are required: Control Plane for tenant/user/role administration and Accounting for tenant profile and financial records. V1 may place them on one Azure PostgreSQL server with separate credentials; see [design review](../architecture/design-review.md).

### Reports

- V1 reports are Income & Expense and a simplified Balance Sheet. Use clearer V1 groupings, with the pilot accountant approving labels and mappings.
- Comparative values use imported prior-year transactions. Show `Unavailable` where prior-year data is missing and `Not Applicable` when the trust commenced in that FY.
- Report samples retain the proposed CY/PY columns, PDF/Excel export, and signature block requirements pending the open signature decision.

## Remaining decisions and blockers

| Priority | Decision | Why it matters / next action |
|---|---|---|
| **Provisional: starter chart** | Use the product-owner supplied chart in [Chart of Accounts](../domain/chart-of-accounts.md) as a draft V1 baseline. Account 4220 remains non-postable pending accountant review. | Does not block the tenant/profile or basic ledger scaffold. Accountant must approve chart treatment, tenant defaults, and report mappings before V1 report acceptance/production use. |
| **Resolved: Income & Expense format** | Ignore the inconsistent sample statement result and build a conventional Income & Expense report from posted income and expense accounts. | Show income, expenses, and resulting surplus/deficit with current/previous year columns when available. Do not reproduce the sample's disputed calculation. |
| **Deferred: additional report signatories** | Build the initial report footer with currently agreed fields; additional signatory fields can be added in a later report revision. | Keep report layout configurable/versioned. |
| **Resolved: posting lifecycle** | FY close means closing the full financial year. Only Tenant Admin can reopen a closed FY. V1 close has no close-validation checklist. | Add close validations in a later phase. |
| **Resolved: opening balances** | Enter opening balances as one balanced opening journal. | Validate the journal balances before setup is complete; unused accounts need no zero rows. |
| **Resolved: queued imports** | Process imports asynchronously through RabbitMQ and a background worker, with a tenant-scoped batch, durable outbox, progress/status, row errors, and control totals. | Protect rows from duplicate posting caused by queue retries within a batch. Cross-upload duplicate detection is omitted in V1; accepted rows may be duplicated by re-import. |
| **Deferred: accounting audit trail** | Move durable accounting audit events to a future requirement. | Operational troubleshooting logs remain in V1, with correlation IDs and sensitive-data redaction. |
| **Important: AI and privacy operations** | Select the small Ollama model and OCR implementation; define upload malware scanning and deletion/retention behavior for extracted text, prompts, and derived artifacts. Benchmark receipt types and required languages. | Local Ollama processing is the chosen direction; exact model, OCR, scanning, and lifecycle controls remain open. |
| **Important: import contract** | Agree the spreadsheet template/schema, date-period selection, file-size limit, and how valid rows are confirmed after row validation. | The batch/row persistence and async queue behavior are designed; these interface details are needed before implementing the import increment. |
| **Resolved: database separation** | Use separate Control Plane and Accounting PostgreSQL databases with distinct credentials; the Control Plane creates the canonical tenant UUID copied into Accounting. | V1 places both databases on one Azure PostgreSQL server. Separate servers remain a future infrastructure option if isolation/recovery needs justify it. See [Decision 0008](../decisions/0008-control-plane-and-accounting-databases.md). |
| **Later: durable audit trail** | Durable business audit events are out of V1. | Structured operational logs/traces with correlation, redaction, access control, and retention remain required in V1; they must not be described as a transaction audit history. |
| **Important: V1 sign-off block** | Decide the minimum sign-off content for the first basic reports. The earlier three-trustee plus CA Membership No./UDIN block is to be amended later. | Not a blocker for tenant/accounting setup; it affects report PDF layout and the Phase 4 acceptance sample. |

## Assumptions to validate while designing

1. Opening balances are balance-sheet accounts only; income and expense accounts start at zero for the selected FY. Accountant should confirm this onboarding treatment.
2. Reimbursement workflow details (claimant, claim reference, purpose, evidence, and any approval steps) can be refined later; V1 keeps these fields optional and uses a separate reimbursement expense account.
3. Invalid import rows are excluded while valid rows may be accepted independently. Queue retries are safe within a batch; separate uploads are not deduplicated in V1.
4. A booking can select one receiving/paying account plus split income/expense allocations using tenant defaults, unless a tenant mapping or explicit override says otherwise.
5. Proposed additional chart codes for rent, rental income, repairs, food, materials, reimbursement, and miscellaneous expense remain subject to accountant approval.

## Sequencing recommendation

1. Implement the supplied starter chart and conventional Income & Expense report; additional fields and accountant refinements can follow.
2. Specify opening-journal setup, transaction draft/post/reverse/FY close/reopen lifecycle, and import validation. Idempotency is deferred.
3. Finalize database isolation and file/AI processing boundaries.
4. Build Product Admin and tenant setup, then manual transaction capture and ledger controls.
5. Add receipt/bill AI drafts, reports, and import workflow within V1; verify each against approved accountant examples.

## Scope consistency and release boundary

“V1” means the complete first releasable product across the increments below, not the first coding increment. Increment 1A is intentionally just Product Admin provisioning and Phase 1A profile. The complete V1 target includes tenant access/setup, a balanced opening journal, manual transaction capture and posting, private evidence, receipt/paid-bill AI drafts, queued spreadsheet imports with durable batch/row state, and the two basic reports. AI, import, and reports can be delivered later in the sequence, but remain in V1 unless the owner explicitly moves them to a later release.

The following are outside V1: statutory schedules and Rule 19 diagnostics, editable customer report-template designer, receipt issuance/numbering, durable accounting audit event history, annual budget/property/investment/tax registers, accrual/hybrid accounting, and bank reconciliation. Committee/trustee/signatory administration is Phase 1B and is not part of the first cut; whether it ships within the full V1 release or a later release still needs an explicit scope decision. V1 report sign-off fields remain a separate report-layout decision to confirm before report acceptance; neither item blocks tenant provisioning or manual transaction work.

Two upload concepts are intentionally separate: an evidence document is attached to an individual transaction and can be processed by AI; an import upload batch is one spreadsheet plus its queue job and row outcomes. The batch is persisted by Accounting and processed by Import via service contracts; RabbitMQ messages carry references, not financial authority. SignalR communicates progress while the database/API remains authoritative.


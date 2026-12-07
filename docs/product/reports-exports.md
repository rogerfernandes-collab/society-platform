# Statutory reports and export specifications

**Status:** Later-phase report catalogue from product discovery. Current V1 reporting is limited to Income & Expense (Income & Expenditure/P&L) and a basic account-based Balance Sheet; see [scope](scope.md) and [decision 0004](../decisions/0004-v1-basic-reporting.md). Exact statutory schedules below are deferred until legal and accountant review. Regulatory references were checked against official Maharashtra sources on 4 December 2026; exact templates, applicability, signatures, and amendments still require review.

## Common requirements for financial reports

- Every report includes a **Current Year** and **Previous Year** comparison.
- Every report is exportable as Excel and PDF; PDF is A4 printable.
- Every report has a footer/sign-off area with at least three trustee signature lines and the Chartered Accountant signature line, Membership No., and UDIN. Default to printable signature lines; handling/storing digital signature images is not in scope unless separately approved.
- Select trustee signatories from a dedicated, effective-dated trustee register, not from the managing committee list unless the person is separately recorded as a trustee. Keep current and historical trustee details available for the relevant reporting period.
- Identify society/trust, registration number, selected financial year, report title, generation date, draft/review state, and report/template version.
- Preserve enough report-run metadata to reproduce a prior export. Mark generated statutory schedules as **Draft / For accountant review** until reviewed and signed.
- Comparative totals may be imported for prior years at account level. Such imports support summary comparison columns but do not create historical vouchers or dated ledger lines.
- For transaction-detail books, provide date-ordered detail only for periods with transaction-level data. Where a prior year has totals only, show the comparative totals and clearly state that historical transaction detail was not imported; do not fabricate cash-book, bank-book, or general-ledger rows.

## Requested report catalogue

The following catalogue records previously requested future functionality; it is not a V1 implementation commitment.

### 1. Books of account

| Report | Data source and behavior |
|---|---|
| Cash Book | Posted journal lines for each configured cash account, date-ordered; show receipts, payments, and balance. Include CY/PY comparison and printable sign-off block. |
| Bank Book | Posted journal lines per society bank account, date-ordered; show receipts, payments, and balance. Keep a separate book for each account and include CY/PY comparison. |
| General Ledger | Complete posted account activity with date, entry number, narration, counterparty/reference, debit, credit, and running balance; include each year as a separate detail section and comparative totals. |
| Trial Balance | Account-level opening, period debit/credit activity, and closing balances for CY and PY. Verify balance and include inactive/zero accounts where needed for the chosen report version. |
| Receipt & Payment Account | Period receipts and payments classified to approved heads, with CY/PY values. The accountant must approve its classification and treatment of transfers/opening balances so internal transfers are not misrepresented as receipts or payments. |

### 2. Schedule VII-A — Annual Budget

- Present **Probable Receipts** and **Probable Disbursements** in the applicable form.
- Support budget period, preparation date, approval/submission status, submission date/reference, and the underlying assumptions/notes.
- Trigger a reminder when the configured income threshold applies: the official Rule 16A text states annual income **exceeding ₹5,000 for a trust for a public religious purpose and ₹10,000 in other cases**. It also ties the budget to Section 31A, which requires submission at least one month before the start of the accounting year.
- Keep the threshold, entity classification, rule source, and effective dates configurable/versioned; do not classify every entity simply as “religious” or “charitable” without domain confirmation.

### 3. Schedule VIII — Balance Sheet

- Render the applicable statutory rows and prescribed ordering from a versioned template.
- Map approved chart-of-account groups to the template; show CY and PY year-end balances.
- Carry the current year surplus/deficit from Schedule IX into the appropriate Schedule VIII line after accountant-approved mapping.
- Retain notes/workpaper references and reconcile assets, funds, and liabilities to the trial balance.

### 4. Schedule IX — Income and Expenditure Account

- Render the applicable statutory rows/order from a versioned template and show CY/PY values.
- Split **Expenditure on objects of the trust** into the requested five heads: Religious; Educational; Medical relief; Relief of poverty; Other charitable objects.
- Capture the object/purpose classification on transaction allocations where relevant; permit a transaction to be split between heads with evidence and review.
- Ensure surplus/deficit reconciles to the account balances and Schedule VIII carry-forward.
- The Rules source identifies Schedules VIII/IX as the prescribed Balance Sheet and Income & Expenditure formats, and assigns preparation/forwarding duties to the auditor in the audited path. Product output remains a draft/workpaper for professional review.

### 5. Schedules IX-A and IX-B — Exempted-audit path

- Provide these only when the society/trust has a recorded, applicable exemption basis and is entitled to file these statements.
- Do **not** infer eligibility solely from a presumed “small entity” gross-income threshold. The Rules refer to entitlement by virtue of an exemption under Section 33(4)(b); the Act describes exemption by general or special State Government order subject to conditions. Store the order/notification, entity class, conditions, effective years, and reviewer confirmation.
- Confirm the current exact Schedule IX-A and IX-B forms. The Rules identify IX-A and IX-B as separate statements; do not assume they are one generic combined P&L/property page.

### 6. Schedule IX-C — Contribution computation

- Prepare an itemized calculation from Schedule IX income and separately identified possible deductions/exclusions, each linked to a source transaction, document, calculation rule, and review status.
- Prevent duplicate deductions in software validation. Rule 32(4) says an amount may not be deducted if deduction has already been claimed in another form. This is a rule to validate with an accountant; the system should not make unsupported eligibility decisions.
- Include the requested Trustee Declaration certifying that duplicate deductions have not been claimed. Store declaration text as a reviewed, versioned template; record the signer, date, and report version. Confirm the exact wording and whether it is required by the applicable filing process before release.
- Clearly label the generated calculation as a draft until the accountant/auditor has reviewed it.

### 7. Schedule IX-D — Auditor tax information

Create a versioned form that can capture the Schedule IX-D fields and the additional requested tax-status fields. The official 2019 amendment's IX-D form includes trust PAN; income-tax registration number/date then referenced to Section 12AA; acknowledgements and dates/years for returns for the previous three years; and PAN for all trustees. The user additionally requests 12AB and 80G status.

- Keep historical 12AA references and current applicable registration terminology in versioned fields; confirm current legal names and required values before labeling a generated output “statutory Schedule IX-D.”
- Capture the 12AB/80G status/certificate details as supplementary metadata where applicable, with effective dates and evidence.
- Restrict access to PAN and tax records; include them only in reports for authorized users and accountants.

### 8. Pre-audit Exception Diagnostic (Rule 19 checklist support)

Provide a pre-audit diagnostic/workpaper that flags missing data and potential exceptions. It is **not** the auditor's Rule 19 report and must not automatically assert legal non-compliance. Each item should show the evidence/source, computed facts, missing input, and a reviewer resolution/status.

Requested checks:

- Book cash balance at 31 March, plus a separate field for cash physically verified and vouchers checked on the audit date. Rule 19 specifically asks the auditor whether the cash balance and vouchers in custody on the audit date agree with the accounts; preserve both dates rather than treating them as identical.
- Investment register items requiring review under Section 35, including the requested `is_sec35_approved`-style status and approval/authority reference. A boolean alone cannot decide whether an investment is legally permitted; record instrument type, applicable basis, evidence, and reviewer outcome.
- Immovable-property alienations with potential missing Section 36 sanction/order reference. The Rules refer to alienations of immovable property contrary to Section 36. Loans are a separate item: confirm the applicable legal section and evidence requirements before labelling them as a Section 36 exception.
- Outstanding advances, rents, and other recoverables older than one year, with amounts written off. Rule 19 refers to outstandings for more than one year and write-offs.
- Schedule VII-A budget filing status, due/reminder status, and filing reference.
- Section 22 change-report status as a separate user-requested compliance tracker; it is not listed in the Rule 19 clauses surfaced in the official Rules text.

Also provide a checklist for the other Rule 19 auditor questions, including books/records and vouchers produced; property register and prior defects; use of funds for trust objects; tenders for qualifying repairs/construction; improper expenditure/loss/failure to recover; trustee numbers, meetings/minutes, trustee interests in investments, trustee debtor/creditor status, and prior audit irregularities. Some items require human/auditor responses and cannot be inferred from ledger data.

## Data-capture dependencies

To produce these outputs, add or confirm the following accounting/profile records:

- Separate effective-dated **Trustees** table/register in addition to managing committee appointments. Include legal name and required contact/tax identifiers with restricted access; support the three selected signatories per report.
- Chartered Accountant/auditor details per report/audit: name, signature asset/field, membership number, UDIN, report date, and review status.
- Versioned report templates and chart-of-account-to-report mappings, including Schedule IX object categories and Schedule IX-C treatment codes.
- Annual budget with probable receipts/disbursements and approval/submission metadata.
- Investment and immovable property registers with instrument/property details, transaction history, approvals/orders, and evidence.
- Receivable/advance/rent aging and write-off data; this requires dates and counterparties or source references, not just a ledger balance.
- Tax filing metadata and trustee PAN data for IX-D, subject to strict authorization and retention.
- Schedule IX-C deduction claim records that identify the amount, eligible rule item, linked expenditure/income, funding source/grant relationship, supporting evidence, and whether another deduction has already been claimed.

## Regulatory source notes

- [Official Maharashtra Public Trust Rules, 1951](https://charity.maharashtra.gov.in/Portals/0/Files/B.P.T.Rules%2C1951.pdf): Rule 16A budget threshold/form; Rule 17 accounts and schedules; Rule 19 auditor report fields and Schedule VIII/IX; Rule 32 IX-C and deduction rules.
- [Official Maharashtra Public Trusts Act, 1950](https://charity.maharashtra.gov.in/Portals/0/Files/MPTAct1950.pdf?ver=2019-02-28-132308-413): Sections 31A, 33, 34 and related budget/audit framework.
- [Official 2019 amendment adding Schedule IX-D](https://charity.maharashtra.gov.in/Portals/0/files/Rule%205A%20and%20others.pdf): Rule 19(2A) and IX-D fields.
- [Official Charity Commissioner Accounts page](https://charity.maharashtra.gov.in/en-us/Accounts-en-US): current circulars and account-related guidance.

Before implementation, confirm consolidated/current versions and applicability for the chosen entity types and financial years with a qualified Maharashtra accountant/legal reviewer.


## Editable report templates

Report layouts must be editable through configuration rather than requiring code changes for routine presentation updates. Proposed capabilities:

- Maintain a standard template per report type, jurisdiction, entity class, and effective/reporting year.
- Edit labels, headings, row order, visibility, page layout, number/date formats, comparative columns, and signature/footer fields through a constrained editor.
- Maintain account-to-report-line mappings and statutory calculations as separate, versioned configuration. Do not let a layout edit silently alter ledger values, accounting rules, or statutory formulas.
- Provide draft, preview with sample data, validation, publish/retire, and change history. Published versions are immutable; create a new version to make changes.
- Record template and mapping version on every report run so old reports remain reproducible.
- Support a global approved default with tenant-specific account mappings. Whether tenants may alter presentation or only platform administrators may edit templates remains open.
- Require a reviewer/publisher role for changes that affect statutory schedules. Keep editable areas within the legally validated template so users cannot accidentally remove required fields or sign-off content.

The implementation can use a structured template definition stored as data and rendered by the PDF/Excel pipeline. The exact template schema and rendering library remain a technical design decision.

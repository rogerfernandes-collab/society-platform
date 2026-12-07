# Cooperative society and accounting domain

**Status:** Draft, derived from initial product notes. All legal/accounting rules below require qualified review before implementation.

## Initial operating context

The discovery notes describe trusts and societies with limited financial activity and a need to maintain books and assemble records for an accountant's review. V1 targets Trust and Society profiles in Maharashtra but does not verify statutory eligibility or generate statutory forms. Any future statutory output requires review of applicable rules and client-specific eligibility before activation.

## Organization and committee

Candidate profile fields: registration number, registered address, committee members' names and contact details, designation, and effective start/end dates. Candidate designations: President, Secretary, Treasurer, and Committee Member. Store designations as controlled master data with stable codes and labels; appointments reference the designation key rather than free text or a database-native enum. Keep effective-dated rules (such as holder limits and compatibility) in reviewed rule data so rule changes do not require schema migrations.

Committee membership has effective-dated history. The supplied expectations are one person per post and at most one President, Secretary, and Treasurer during overlapping periods. Committee elections are expected every three years. Confirm whether the committee size is fixed at the described three office bearers plus four committee members, and how vacancies, re-elections, and overlapping term dates work.

Reports may require different organization/committee facts depending on the reporting date. Define an explicit as-of snapshot rule; “latest in the financial year” is insufficient for all historical report types.

## Accounting model proposal

The proposed starter account list is maintained in the [draft chart of accounts](chart-of-accounts.md). It is a seed for accountant review, not a universal statutory chart.

Use a double-entry journal as the authoritative ledger, even if user-facing workflows speak in terms of income and expense. Every posted transaction should balance, point to a financial period and accounts, and retain source/evidence and a correction history. Define cash, bank, fixed deposit, income, expense, asset, liability, fund/corpus, and adjustment treatments with an accountant.

V1 default financial year: 1 April through 31 March. A tenant may configure its dates during initial setup; lock the dates after the first transaction is booked, with corrections handled through controlled migration.

## Candidate transaction workflows

- Cash/bank income supported by available source evidence. The application does not issue receipts in V1; externally issued receipts may be attached.
- Premises rent and utility expense supported by a bill/receipt; optionally compare supplier/property address with the registered address.
- Bank transfer between society accounts.
- Fixed deposit placement, maturity, and accrued interest.
- Opening balance, correction, and year-end adjustment.

These are discovery scenarios, not a finalized chart of accounts or accounting policy.

## Report and evidence inventory

Discovery requests: trial balance; general ledger; daily cash book; separate bank books; bank statements/passbooks; bank reconciliation statement as at year end; FD certificates and accrued-interest evidence; draft Schedule VIII balance sheet; draft Schedule IX income and expenditure; and Schedule IX-C gross annual income statement when applicable. Accountant review and filing responsibilities must be confirmed by qualified reviewers.

## Regulatory notes supplied by user — unverified

The pasted notes cite Maharashtra Public Trusts Act, 1950 and Rules, 1951, including Sections 31A, 32, 33, 34, 58, 66, 41D; Rules 17, 19, 21, 32; Schedules VIII, IX, IX-A, IX-B, IX-C, IX-D; audit exemptions and thresholds; filing timelines; and Circulars 625/2026 and 626/2026. Treat every threshold, applicability statement, schedule interpretation, deadline, and penalty claim as unverified until checked against current authoritative material and reviewed by a Maharashtra public-trust accountant/legal professional.

Starting source references:

- [Maharashtra Charity Commissioner — Accounts and circulars](https://charity.maharashtra.gov.in/en-us/Accounts-en-US)
- [Maharashtra Public Trusts Act, 1950 — official portal PDF](https://charity.maharashtra.gov.in/Portals/0/Files/MPTAct1950.pdf?ver=2019-02-28-132308-413)
- [Maharashtra Public Trusts Rules, 1951 — official portal PDF](https://charity.maharashtra.gov.in/Portals/0/Files/B.P.T.Rules%2C1951.pdf)

The official portal lists circulars 625 and 626, but their applicability and effective details still need review. Maintain a versioned rules register with jurisdiction, affected entity type, source, effective date, reviewer, interpretation, and product impact.

## Open questions

- What entity types and registration combinations are in the first release?
- Does every target society fall under the cited public trust regime?
- Which accounting basis, chart of accounts, and accounting year are expected?
- What exactly does the accountant expect in the year-end handoff?
- Which reports are system-generated, and which are evidence attachments supplied by the society?

## Expanded report requirements

See [statutory reports and export specifications](../product/reports-exports.md) for the requested Books of Account, Schedule VII-A, VIII, IX, IX-A/B, IX-C, IX-D, comparative-year/export/footer requirements, and pre-audit diagnostic. It also separates user-requested checks from the current text of Rule 19 and lists which report decisions need accountant/legal confirmation.

For these outputs, trustee records must be modeled separately from managing committee appointments. A person may be on the managing committee without being a trustee (or vice versa); the applicable report-period trustee list and selected signatories must come from the trust's verified records.


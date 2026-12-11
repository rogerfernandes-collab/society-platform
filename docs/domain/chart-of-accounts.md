# Draft starter chart of accounts

**Status:** Draft for product-owner and pilot-accountant review. This is a practical starting template based on the supplied sample statements, not a statutory or India-wide standard chart.

## How to use this list

- Treat the codes and account names below as a global seed template. Each tenant receives its own chart-of-accounts records, with tenant-specific accounts and bank subaccounts.
- Group rows are headings and are not postable. Transactions post only to active leaf accounts.
- The sample chart is a starting point. The Tenant Admin configures tenant-level defaults for transaction-type ledger accounts; the posting user may override those accounts for a transaction. A pilot accountant reviews account types and report grouping.
- Keep statutory classifications separate from account names. In particular, the five Schedule IX object heads should be a controlled line-level classification on relevant expenditure allocations, not five hard-coded expense accounts.
- A database account type identifies the broad accounting nature (asset, liability, fund, income, or expense). Versioned mappings connect accounts and applicable line classifications to report rows.

## Proposed seed list

| Code | Account name | Type | Posting | Review notes |
|---:|---|---|---|---|
| 1000 | Assets | Group | No | |
| 1110 | Cash in hand | Asset | Yes | Cash box / petty cash; configure separate cash accounts if required. |
| 1210 | Bank account | Asset | Yes | Create a separate tenant account for each bank account and map it to bank-account details. |
| 1310 | Fixed deposits | Asset | Yes | Track each deposit in the investment/FD register when that feature is in scope. |
| 1410 | Sundry debtors | Asset | Yes | Use only if receivables are in the agreed accounting basis and transaction scope. |
| 1420 | Advances / balance with treasurer | Asset | Yes | Provisional. Confirm whether the sample balance is cash held, an advance, or a receivable before use. |
| 1510 | TDS receivable | Asset | Yes | Keep separate from taxes payable. |
| 1610 | Stock / inventory | Asset | Yes | Use only when the entity maintains and values stock. |
| 1710 | Furniture and fixtures | Asset | Yes | Fixed-asset policy and depreciation treatment need accountant approval. |
| 1790 | Accumulated depreciation | Contra-asset | Yes | Include only after depreciation policy is agreed. |
| 2000 | Liabilities | Group | No | |
| 2110 | Duties and taxes payable | Liability | Yes | Keep distinct from TDS receivable and other tax assets. |
| 2210 | Sundry creditors / payables | Liability | Yes | Use for approved payables/accrual workflow. |
| 2310 | Loans payable | Liability | Yes | Record the lender and supporting agreement/reference in the transaction. |
| 3000 | Trust funds and accumulated results | Group | No | |
| 3110 | Corpus / trust fund | Fund | Yes | Keep separate from accumulated operating surplus/deficit; do not transfer annual results to corpus without approved treatment. |
| 3210 | Life membership fund | Fund | Yes | Provisional: the supplied balance sheet shows life membership under capital/funds. Accountant must confirm how receipts and balances are treated. |
| 3310 | Accumulated surplus / deficit | Fund | System-controlled | Closing/carry-forward balance should follow the approved year-end process; do not use as an ordinary transaction category. |
| 4000 | Income | Group | No | |
| 4110 | General donations | Income | Yes | Keep corpus-restricted donations separately classified where required. |
| 4210 | Annual membership receipts | Income | Yes | Use only if annual subscriptions are part of the entity's actual activity. |
| 4220 | Life membership receipts | Review | No initially | Do not post here until the accountant confirms whether receipts are income, a fund, or another balance-sheet treatment. |
| 4310 | Grants | Income | Yes | Add restricted/designated-grant detail if the accounting policy requires it. |
| 4410 | Bank interest | Income | Yes | |
| 4420 | Fixed-deposit interest | Income | Yes | Accrual/receipt treatment depends on the approved accounting basis. |
| 4510 | Programme / service receipts | Income | Yes | Use only for activities actually carried out by the tenant. |
| 4520 | Rental income | Income | Yes | Proposed V1 account; pilot accountant to approve. |
| 4900 | Other income | Income | Yes | Review this account periodically; avoid using it instead of adding a meaningful account. |
| 5000 | Expenses | Group | No | |
| 5110 | Programme / object expenditure | Expense | Yes | Each applicable line/allocation also carries the reviewed Schedule IX object-head classification. |
| 5210 | Salaries and honoraria | Expense | Yes | The sample includes accountant's salary. |
| 5310 | AGM and meeting expenses | Expense | Yes | Separate AGM and routine meetings later if reporting/use requires it. |
| 5410 | Office maintenance | Expense | Yes | |
| 5510 | Printing and stationery | Expense | Yes | |
| 5610 | Travel | Expense | Yes | |
| 5710 | Utilities | Expense | Yes | Common starter account; not specifically shown in the supplied sample. |
| 5810 | Bank charges | Expense | Yes | |
| 5910 | Rent payments | Expense | Yes | Proposed V1 account; pilot accountant to approve. |
| 5920 | Repairs and maintenance | Expense | Yes | Proposed V1 account; pilot accountant to approve. |
| 5930 | Food and beverages | Expense | Yes | Proposed V1 account; pilot accountant to approve. |
| 5940 | Maintenance materials | Expense | Yes | Proposed V1 account; pilot accountant to approve. |
| 5950 | Reimbursements | Expense | Yes | Separate V1 reimbursement expense account; category-specific details and evidence remain optional. |
| 5960 | Miscellaneous expenditure | Expense | Yes | Proposed V1 account; pilot accountant to approve. |

## Opening-balance applicability

The starter list includes both balance-sheet and income/expense accounts. Opening balances at the start of a financial year apply to applicable balance-sheet accounts (assets, liabilities, trust funds, and accumulated results). Income and expense accounts record activity for the financial year and do not carry opening balances. The user does not need to enter a zero row for every unused account; the opening-balance entry must balance based on the applicable balances provided.

## Proposed V1 transaction account defaults

These are default tenant-level mappings, not immutable rules. Tenant Admins configure them; Write users can override them while booking. The pilot accountant should approve the final mappings and the proposed codes for added accounts.

| V1 transaction/category | Proposed account |
|---|---|
| Membership fees | 4210 Annual membership receipts |
| Donations | 4110 General donations |
| Bank interest | 4410 Bank interest |
| Rental income | 4520 Rental income |
| Rent payment | 5910 Rent payments |
| Utility bill | 5710 Utilities |
| Repairs and maintenance | 5920 Repairs and maintenance |
| Meeting expenses | 5310 AGM and meeting expenses |
| Food and beverages | 5930 Food and beverages |
| Maintenance materials | 5940 Maintenance materials |
| Miscellaneous expenditure | 5960 Miscellaneous expenditure |
| Reimbursement | 5950 Reimbursements |

## Items not to seed as normal accounts yet

- **Difference in opening balances:** Do not create this as an ordinary long-term ledger account. Reconcile migration differences through the controlled opening-balance setup and require balanced opening entries.
- **Life membership:** Keep the receipt/fund treatment unresolved until reviewed. Do not classify its receipt as ordinary income by default.
- **Balance with treasurer:** Identify the underlying cash, imprest, advance, or receivable before selecting its account.
- **Tax balances:** Determine which amounts are TDS receivable, tax expense, or statutory dues payable; similarly worded labels do not make them the same account.

## Report mapping

Maharashtra Public Trust Rules require accounts to contain enough particulars to prepare the prescribed statements, including the Balance Sheet and Income & Expenditure Account in Schedules VIII and IX. They do not provide this starter list as a universal account-code chart. Map approved tenant accounts to the applicable report rows through reviewed, versioned configuration. [Maharashtra Public Trust Rules](https://charity.maharashtra.gov.in/Portals/0/Files/B.P.T.Rules%2C1951.pdf)

## Inputs needed to finalize the pilot chart

Ask the pilot accountant for an approved trial balance or general ledger and sample source entries for membership receipts, donations, bank and FD activity, expenses, taxes, advances, and opening balances. For each account, confirm its type, normal balance, posting eligibility, report mapping, and any required dimensions. The supplied statements provide useful candidate names, but do not establish the posting policy behind every balance.

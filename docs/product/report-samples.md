# V1 draft report samples

**Status:** Illustrative layout for pilot-accountant review. The sample tables below use fictional values; the source-layout observations at the end use the supplied reference statements. This is not a statutory Schedule VIII or IX form, an audit opinion, or filing advice.

V1 has two report outputs only: Income & Expense and Balance Sheet. Both show Current Year and Previous Year values where data is available, support A4 PDF and Excel export, and provide the initially agreed printable sign-off fields; additional signatory fields can be added later. A trust marked as having commenced during the current financial year shows Previous Year as **Not Applicable**, not zero. The supplied Income & Expense statement is not the calculation template; use a conventional income-minus-expenses presentation.

## 1. Income & Expense

**Illustrative entity:** Example Community Trust  
**Current Year:** FY 2026–27 (1 April 2026 to 31 March 2027)  
**Previous Year:** FY 2025–26 (1 April 2025 to 31 March 2026)  
**Basis:** Cash  
**Source:** Posted current-year entries and imported previous-year transaction batch `IMP-PY-001`  
**Currency precision:** 2 decimal places

| Income | Current Year (₹) | Previous Year (₹) |
|---|---:|---:|
| Membership fees | 60,000.00 | 50,000.00 |
| Donations | 120,000.00 | 90,000.00 |
| Bank interest | 5,000.00 | 4,000.00 |
| Rental income | 90,000.00 | 80,000.00 |
| **Total income** | **275,000.00** | **224,000.00** |
|  |  |  |
| Expenses | Current Year (₹) | Previous Year (₹) |
| Rent payments | 120,000.00 | 100,000.00 |
| Utilities | 30,000.00 | 24,000.00 |
| Repairs and maintenance | 20,000.00 | 18,000.00 |
| Meeting expenses | 5,000.00 | 3,000.00 |
| Food and beverages | 8,000.00 | 6,000.00 |
| Maintenance materials | 12,000.00 | 7,000.00 |
| Miscellaneous expenditure | 4,000.00 | 9,000.00 |
| Reimbursements | 6,000.00 | 5,000.00 |
| **Total expenses** | **205,000.00** | **172,000.00** |
| **Surplus / (Deficit)** | **70,000.00** | **52,000.00** |

Draft presentation notes for accountant:

- Income and expense detail appears as rows within this report; there are no separate V1 Income Detail or Expense Detail report outputs.
- Transfers and opening balances are excluded from income and expense totals.
- Previous-year amounts are calculated from imported transaction history and identified as imported in the report/export metadata.

## 2. Balance Sheet

**Illustrative entity:** Example Community Trust  
**Current Year as at:** 31 March 2027  
**Previous Year as at:** 31 March 2026  
**Basis:** Account balances from posted journal lines and opening balances  
**Currency precision:** 2 decimal places

| Assets | Current Year (₹) | Previous Year (₹) |
|---|---:|---:|
| Cash in hand | 8,000.00 | 5,000.00 |
| Bank accounts | 189,000.00 | 110,000.00 |
| Investments | 100,000.00 | 100,000.00 |
| Property and equipment | 300,000.00 | 300,000.00 |
| **Total assets** | **597,000.00** | **515,000.00** |
|  |  |  |
| Liabilities and funds | Current Year (₹) | Previous Year (₹) |
| Outstanding liabilities | 25,000.00 | 15,000.00 |
| Corpus / trust fund | 400,000.00 | 400,000.00 |
| Life membership fund | 50,000.00 | 48,000.00 |
| Accumulated surplus brought forward | 52,000.00 | - |
| Current year surplus | 70,000.00 | 52,000.00 |
| **Total liabilities and funds** | **597,000.00** | **515,000.00** |
| **Difference (must be zero)** | **0.00** | **0.00** |

Draft presentation notes for accountant:

- The Balance Sheet uses simplified Assets; Liabilities; and Trust Funds/Accumulated Results groups. Within these, keep cash, bank, fixed deposits, TDS, corpus, and life membership separately identifiable.
- Confirm how current-year surplus and prior-year accumulated balances should be displayed so the report agrees with the approved account mapping and opening-balance treatment.
- A commenced-this-FY tenant has Previous Year **Not Applicable**. A zero balance means a real reported zero and must not be used as a substitute.
- The sample's asset and liability/fund totals balance in each comparative column; the previous-year P&L result of ₹52,000.00 carries to the previous-year Balance Sheet, and the current-year ₹70,000.00 result carries to the current Balance Sheet. Report generation must flag any imbalance rather than masking it.

## Sign-off block (both reports)

| Prepared / reviewed by | Name | Signature | Date |
|---|---|---|---|
| Trustee 1 |  |  |  |
| Trustee 2 |  |  |  |
| Trustee 3 |  |  |  |
| Chartered Accountant |  |  |  |

**CA Membership No.:** ____________________  
**UDIN:** ____________________  
**Report status:** Draft / Reviewed  

The pilot accountant should approve or annotate these sample layouts before implementation.

## Reference layouts from the supplied statements

The two supplied one-page statements are scanned images, so the following was transcribed by visual review. Account names and figures below are source values for layout discussion, not an approved chart or validated posting history.

### Income & Expenditure Statement, 1 April 2023 to 31 March 2024

The statement uses the entity heading and financial-year range, then a two-sided “Particulars” layout. The left side groups Direct Expenditure and Direct Income. The right side shows “Excess of expenditure over income.” It is signed by office bearers (Treasurer, Joint Secretary, and President).

| Source line | Amount (₹) |
|---|---:|
| Accountant's Salary | 1,000.00 |
| A.G.M. Meeting Expenses | 18,684.00 |
| Meeting Expenses | 540.00 |
| Miscellaneous Expenses | 300.00 |
| Office Maintenance A/c | 6,000.00 |
| Printing & Stationery | 2,606.00 |
| Travelling Expenses | 525.00 |
| **Direct Expenditure total shown** | **29,655.00** |
| Bank Interest (shown in parentheses) | (1,262.00) |
| Interest on Fixed Deposits | 4,068.00 |
| **Direct Income total shown** | **2,806.00** |
| Excess of expenditure over income (as printed) | 32,461.00 |

**Accountant review flag:** ₹29,655.00 expenditure less ₹2,806.00 income equals ₹26,849.00, while the source prints ₹32,461.00 as “Excess of expenditure over income.” ₹32,461.00 equals the sum of the displayed expenditure and income totals. The Income & Expense calculation/layout must be confirmed against the accountant's ledger; do not copy the printed balancing amount into V1 logic without review. Also confirm the accounting meaning of the parenthesized Bank Interest amount.

### Balance Sheet for financial year ending 31 March 2025

The statement uses separate LIABILITIES and ASSETS sections with a single closing-balance column and a total on each side. Its liability side carries forward trust/corpus, life membership, and the Income & Expenditure account. Its asset side lists tangible assets, fixed deposits, bank balance, TDS, cash in hand, and balance with Treasurer. It has handwritten signature spaces for an auditor, Treasurer, Joint Secretary, and President.

| Liabilities and funds | Amount (₹) |
|---|---:|
| Trust / Corpus Fund (as per last Balance Sheet) | 361.15 |
| Life Membership: last Balance Sheet 27,000.00 + current-year collection 21,000.00 | 48,000.00 |
| Income & Expenditure Account: last Balance Sheet 131,530.00 less current-year excess expenditure 276.00 | 131,254.00 |
| **Total liabilities and funds** | **179,615.15** |

| Assets | Amount (₹) |
|---|---:|
| Furniture & Fixtures | 558.15 |
| Fixed Deposits with Bank of India | 118,000.00 |
| Balance with Savings Bank A/c, Bank of India | 52,735.00 |
| T.D.S. | 5,265.00 |
| Cash in Hand | 1,598.00 |
| Balance with Treasurer | 1,459.00 |
| **Total assets** | **179,615.15** |

The asset and liability/fund totals in this Balance Sheet agree at ₹179,615.15. The source does not provide a full previous-year comparative column. V1 should retain the requested CY/PY columns and show Previous Year as unavailable until comparative transaction/opening data has been imported; the “as per last Balance Sheet” sublines are carry-forward components, not a complete prior-year Balance Sheet.

### UI/report implications for review

- Use an entity and report-period header, clear Income/Expense or Liabilities/Assets groupings, subtotals, and a final balancing/result line.
- Preserve source account labels as tenant-configurable mappings, not hardcoded statutory categories.
- Keep printable sign-off fields; the sample statements show office-bearer/auditor signatures, while V1's existing requirement asks for at least three trustee signatures plus CA Membership No. and UDIN. Confirm the signatory labels with the pilot accountant.
- Provide explicit report validation feedback for arithmetic or Balance Sheet imbalance; never silently plug a discrepancy.

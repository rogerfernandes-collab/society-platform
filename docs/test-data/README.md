# Manual accounting import tests

These synthetic CSV files target local tenant `9084a99c-e6f2-42b2-827f-53e11065890a` and its current chart of accounts. Account UUIDs are tenant-specific. For another tenant, download its Excel template and replace the account IDs using its Accounts sheet.

## Happy path

1. Sign in with write access and ensure the FY 2026–27 opening journal is completed and the year is open.
2. Open **Imports** and upload [accounting-valid.csv](accounting-valid.csv).
3. Wait for validation, review the 14 rows, and confirm valid rows to create drafts.
4. Open **Transactions** and post the drafts. Check **Financial statements** for FY 2026–27.

Expected movement from these rows alone, after posting

| Item | INR |
| --- | ---: |
| Income | 53,950 |
| Expense | 24,125 |
| Surplus | 29,825 |
| Cash increase | 750 |
| Bank increase | 29,075 |

Opening balances and other posted entries affect the final balance sheet. The file includes a cash-to-bank transfer, a split expense and a reimbursement. Transfers do not affect income or expense.

## Validation path

Upload [accounting-mixed-errors.csv](accounting-mixed-errors.csv) separately. It contains one valid row, an invalid date, a zero amount and an allocation total mismatch. Review the errors and download the invalid rows to test correction and re-upload.

Each upload creates a new batch. Repeating the happy-path upload and posting the drafts will duplicate the accounting movements.

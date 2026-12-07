# 0004 — V1 basic financial reports

- **Status:** Accepted
- **Date:** 2026-12-04
- **Owners / reviewers:** Product owner

## Context

The initial discovery list included books of account and Maharashtra statutory schedules. The product owner narrowed the first reporting release to two reports: Income & Expense and Balance Sheet.

## Decision

V1 provides two report outputs:

1. **Income & Expense (Income & Expenditure / P&L):** posted income and expense balances for the selected financial year, with resulting surplus/deficit.
2. **Balance Sheet:** tenant asset, liability, and fund/equity balances as at the selected reporting date, with current and previous year comparison. This is a basic account-based report, not a claim of exact Schedule VIII compliance.

All reports derive from posted journal lines. Draft/void entries, transfers, and balance-sheet-only movements do not inflate P&L totals. Each transaction remains a balanced journal; report queries select only relevant income or expense lines.

Both reports retain the previously requested Current Year/Previous Year comparative columns, printable minimum three-trustee and Chartered Accountant sign-off block, and PDF/Excel outputs. Confirm the exact layouts, Balance Sheet account groupings, surplus treatment, and prior-year data behavior with the pilot accountant.

These are internal accounting reports/workpapers and must not be represented as audited or filed Schedule VIII or IX statements.

## Consequences

- V1 does not generate Trial Balance, General Ledger, Cash Book, Bank Book/passbook, Receipt & Payment Account, Schedule VII-A, statutory Schedule VIII, IX/IX-A/B/C/D, Rule 19 diagnostics, or other statutory filings.
- Statutory mappings and templates remain future-phase work and require accountant/legal review before implementation.
- V1 uses controlled report layouts; a customer-facing template editor is deferred.
- Chart-of-account and journal-line design should preserve enough classification to support later statutory reporting without implementing those schedules now.

## References

- [Scope and boundaries](../product/scope.md)
- [Product requirements](../product/requirements.md)
- [Build readiness and open business decisions](../product/build-readiness.md)
- [Later-phase report catalogue](../product/reports-exports.md)

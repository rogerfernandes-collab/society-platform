# Phase 4 — Reporting

Branch `feat/phase-4-reporting` delivers the two V1 internal financial workpapers defined in ADR 0004. Statutory schedules and audit certification remain outside this increment.

## Delivery sequence

| Stage | Deliverable |
| --- | --- |
| Domain | Read-only report queries and calculation of income, expenses, assets, liabilities, equity, surplus and comparative variance. |
| Infrastructure/API | Accounting owns the tenant-scoped ledger read. Reporting calls the authorized Accounting API and generates PDF and XLSX downloads. The gateway routes the Reporting API. |
| UI | Financial statements with period and comparison filters, result tables and download actions. |
| Tests | Accounting equation, comparative calculations, posted-only reads, tenant isolation, exports and UI states. |
| Gatekeeper | Run release build, migrations, backend and frontend tests and production UI build. Record results before sign-off. |

## Report behavior

- Income & Expense uses posted movements in the selected financial year through the as-of date. Balance Sheet uses cumulative posted balances through that date, including opening journals and reversals.
- Unclosed income less expenses is included in equity. Previous-year cutoffs use the corresponding date one year earlier. Missing history is unavailable and a tenant commenced in the selected year is not applicable.
- The fiscal-year start must match the tenant's configured year. Comparisons require historical data to have been loaded. Opening balances alone cannot establish that all prior-year activity is complete.
- Downloads include comparative totals and trustee/CA sign-off placeholders. PDF uses a built-in ASCII font and substitutes unsupported characters, with a warning in the document. Excel preserves Unicode account names. Use Excel when names contain unsupported characters until Unicode PDF rendering is implemented.
- Tenant authorization is checked by Accounting for every read. Reporting has no database credentials and no persistent report cache.

## API and local operation

Start Accounting on port 5100 and Tenant Management on port 5110 as described in the README. Start the Reporting service in another terminal.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src/Society.Reporting.Api --urls http://localhost:5120
```

The gateway routes `GET /api/v1/reporting/tenants/{tenantId}/reports/{kind}` with `fiscalYearStart`, `asOf` and optional `comparePreviousYear` query parameters. `kind` is `income-expense` or `balance-sheet`. Append `/export` and add `format=pdf` or `format=xlsx` for a download. Requests require a tenant member's bearer token.

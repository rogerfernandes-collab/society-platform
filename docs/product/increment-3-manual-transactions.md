# Increment 3 — Manual transaction capture and ledger

**Status:** 3A–3D implemented. Baseline verification remains open in [Phase 0](phase-0-refactor-baseline.md).

## 3D posting and year controls

Under `/api/v1/accounting/tenants/{tenantId}`, use
`POST /transactions/{id}/post` and `POST /transactions/{id}/reverse`.
Reversal takes a date and requires Tenant Admin access. Posting requires Write
or Tenant Admin access. Both require the quoted transaction version in
`If-Match`. Reversal creates a separate offsetting journal and preserves the
original. The reversal date must belong to an open year with an opening journal.

`GET /fiscal-years` returns the current year, or the year containing the optional
`date` query parameter. Tenant Admins use `POST /fiscal-years/{start}/close`
or `/reopen` with the quoted year version in `If-Match`. An untouched year
has version 0. Stale requests return 409. Closing locks the financial-year
start configuration. Posting, reversal, and year changes serialize per tenant.

The form's Save and post action first saves the draft, checks the saved snapshot,
then posts with its version. If posting fails, the UI links to the saved draft
for review. Apply migration `002_ledger_posting.sql` using the ledger migration
runner before starting the updated API.

## 3B draft API and migrations

All routes are under `/api/v1/accounting/tenants/{tenantId}/transactions`.

| Method | Route | Behavior |
|---|---|---|
| POST | base | Create a draft with Write access, returning 201 and its ID. |
| GET | base | List with optional `from`, `to`, `kind`, `status`, `offset` and `limit` (1–200). |
| GET | `/{id}` | Read details and allocations, with a quoted `ETag` containing the xmin version. |
| PUT | `/{id}` | Revise a draft with Write access and the quoted version in `If-Match`. Returns 204. |

The request contains `date`, `kind` (Income, Expense or Transfer), `amount`,
`description`, `settlementAccountId`, `destinationAccountId` and `allocations`
with `accountId` and `amount`. Transfers use a destination and an empty allocation
list. Other types require allocations totaling the amount. The server checks
tenant ownership, account eligibility and precision. Validation returns 400
Problem Details, a stale or non-draft update returns 409, and missing
`If-Match` returns 428. Members can read; Write access is required to create
or revise.

Development applies the base schema and ledger migrations at startup. For a
controlled deployment, run `dotnet run --project src/Society.Api -- --migrate-ledger`
with the target Accounting connection configured, then start the API without
that flag. The command also runs the existing transitional base schema script.
Production startup verifies ledger migration history. Use a migration identity
with DDL rights and a separate non-superuser application identity without
`BYPASSRLS`. The application role must have the required table permissions.

Posting, reversal, and FY close/reopen endpoints remain in 3D. The journal
row mappings and foreign key are available for that work.

## Scope

- Tenant-scoped transaction list and detail views, with income, expense and transfer types.
- Capture date, description, amount, settlement account and account allocations. Apply tenant transaction defaults with explicit per-booking overrides.
- Save drafts, post during booking or post from the dashboard. Generate balanced debit/credit journal lines on the server.
- Allow Tenant Admins to reverse posted transactions while preserving the original entry. Close a full financial year and allow only Tenant Admins to reopen it.
- Require the opening journal for the relevant financial year before normal posting. Lock financial-year dates atomically with the first posting.

## Implementation sequence

1. Domain and application — define transaction states, posting and reversal invariants, typed commands/queries and domain events.
2. Infrastructure and API — persist tenant-scoped transactions and journal lines using explicit units of work, version checks and tenant-aware references. Publish integration events through the outbox where needed.
3. Angular — build typed entry, split allocation, list, detail and posting flows with validation and conflict handling.
4. Verification — cover balanced splits, precision, account eligibility, tenant isolation, closed years, concurrent posting, rollback and reversal. Exercise 400/409 UI states and run both production builds and test suites.

## Boundaries

Reports, historical imports and receipt assistance remain in their later increments. The opening journal stays immutable. V1 closing has no additional validation checklist. Durable accounting audit history remains deferred.

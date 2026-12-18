# Increment 3 — Manual transaction capture and ledger

**Status:** Planned. Baseline verification remains open in [Phase 0](phase-0-refactor-baseline.md).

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

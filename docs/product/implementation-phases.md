# V1 implementation phases

**Status:** Proposed build sequence for planning. Each phase produces a reviewable increment. Statutory reporting and cloud production deployment are outside this local-first V1 plan.

## Phase 0 — Confirm the slice and approve low-fidelity UI

- Review [UI design plan](../ux/experience.md) and the Product Admin/tenant profile screen map.
- Confirm the Phase 1A fields, initial-admin invite experience, lifecycle transitions, and production identity-provider decision.
- Deliverable: approved first-increment scope, wireframes, and acceptance criteria. Accounting setup and reports are not prerequisites for starting Phase 1A. Identify unit, integration, contract, and end-to-end checks for each acceptance criterion.

## Phase 1A — Product Admin provisioning and core profile

- Create and manage Trust/Society tenants in Product Admin without exposing accounting records or documents.
- Provision the matching Accounting tenant root with the same canonical tenant UUID; make the cross-database workflow retryable and observable.
- Invite the initial Tenant Admin and support invite acceptance, expiry, resend, and existing identities.
- Tenant Admin completes the core organization and descriptive registration profile.
- Enforce Read-only/Write and Tenant Admin authorization, tenant boundaries, structured operational logs, and broken-link/error UI states.
- Deliverable: authenticated tenant provisioning and core profile flow. Automated unit, PostgreSQL integration/tenant-isolation, service-contract, and end-to-end checks pass in CI. FY/chart/opening-balance setup is not part of this phase.

## Phase 1B — Governance profile

- Add committee members, trustees, designations, effective dates, and report signatories after their fields and master values are agreed.
- Deliverable: tenant governance records are available for later reports and administration; designation/date rules have automated unit and persistence tests.

## Phase 2 — Accounting setup and opening balances

- Configure the tenant's chart of accounts and cash/bank accounts.
- Enter or import applicable opening balances; do not require zero rows for unused accounts; validate total debit/credit balance.
- Block ordinary transaction entry until opening setup is complete.
- Deliverable: a configured tenant ledger ready for current-FY entry; opening-balance and journal invariants are covered by unit and PostgreSQL integration tests.

## Phase 3 — Basic transaction capture and viewing

- Build transaction list, filters, details view, and short create form, with tenant-level default account mappings and per-booking override.
- Capture date, income/expense/transfer type, amount, free-text description, and one or more account allocations.
- Generate the balanced debit/credit journal, allow save-unposted, post-during-booking, and post-from-dashboard, and reject unbalanced allocations.
- Allow evidence uploads with uploader/Tenant Admin visibility and troubleshooting logs. Durable accounting audit events are deferred.
- Deliverable: Write users can create and view transactions; Read-only users can view allowed records. Journal balancing, rounding, posting/reversal, access, and tenant-isolation checks pass in automated tests.

## Phase 4 — Two V1 reports

- Build Income & Expense and Balance Sheet previews from posted ledger data.
- Match pilot-accountant-approved groupings and layouts; show CY/PY values, sign-off fields, and A4 PDF/Excel exports.
- Display unavailable/not-applicable prior-year states honestly.
- Deliverable: report outputs reconcile to the ledger and are ready for accountant review; report calculation and comparative-period tests pass.

## Phase 5 — Prior-year transaction import

- Import prior-year/current-FY rows asynchronously through RabbitMQ and the background worker. Track tenant-scoped batch progress, row-level validation errors, and control totals.
- Make queue retries safe within a batch. Cross-upload duplicate detection is deferred.
- Label imported activity and use it to populate previous-year comparative values.
- Deliverable: comparative reports populated from imported source history; row validation, queue retry, tenant scoping, and totals are tested.

## Phase 6 — AI-assisted capture (required before V1 release)

- Add receipt and paid-bill extraction after the manual transaction path is usable; complete before V1 release after ledger/report outputs reconcile against accountant-approved examples.
- AI creates a tenant-scoped draft; the Write user reviews and confirms it. Keep the manual path complete and available.
- Deliverable: tenant-isolated AI drafts that resolve only against the active tenant chart and require Write-user review before posting; cross-tenant rejection and posting-boundary tests pass.

## Later work

Statutory forms, additional books, audit diagnostics, bank matching, customer-editable report templates, broader regulatory eligibility checks, and production cloud deployment are handled as separately scoped phases/projects.

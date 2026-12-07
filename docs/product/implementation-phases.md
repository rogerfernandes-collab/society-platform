# V1 implementation phases

**Status:** Proposed build sequence for planning. Each phase produces a reviewable increment. Statutory reporting and cloud production deployment are outside this local-first V1 plan.

## Phase 0 — Confirm the slice and approve low-fidelity UI

- Review [UI design plan](../ux/experience.md) and [draft report samples](report-samples.md).
- Use the supplied starter chart and conventional Income & Expense format; confirm tenant mappings and simplified Balance Sheet groupings during implementation.
- Implement one balanced opening journal, transaction post/reverse lifecycle, FY close/reopen rules, and import validation. Idempotency and close validations are deferred.
- Deliverable: approved screen map, wireframes for the primary flows, and acceptance criteria for the first increment.

## Phase 1 — Product Admin provisioning and tenant setup

- Product Admin can create a Trust/Society tenant, provision/manage tenant users, and disable/reactivate a tenant without access to tenant accounting data.
- Tenant workspace applies Read-only/Write accounting access plus Tenant Admin management permission, tenant-scoped audit logging, and document visibility (uploader/Tenant Admin only).
- Store tenant profile, financial-year settings, commenced-this-FY choice, chart configuration, and 2/4 decimal precision (default 2).
- Enter opening balances as one balanced opening journal; keep transaction booking disabled until setup completes.
- Deliverable: Product Admin provisions a tenant and initial Tenant Admin; tenant admin completes setup and creates the opening journal within enforced access boundaries.

## Phase 2 — Accounting setup and opening balances

- Configure the tenant's chart of accounts and cash/bank accounts.
- Enter or import applicable opening balances; do not require zero rows for unused accounts; validate total debit/credit balance.
- Block ordinary transaction entry until opening setup is complete.
- Deliverable: a configured tenant ledger ready for current-FY entry.

## Phase 3 — Basic transaction capture and viewing

- Build transaction list, filters, details view, and short create form, with tenant-level default account mappings and per-booking override.
- Capture date, income/expense/transfer type, amount, free-text description, and one or more account allocations.
- Generate the balanced debit/credit journal, allow save-unposted, post-during-booking, and post-from-dashboard, and reject unbalanced allocations.
- Allow optional evidence uploads with uploader/Tenant Admin visibility and troubleshooting logs. Durable accounting audit events are deferred.
- Deliverable: Write users can create and view transactions; Read-only users can view allowed records.

## Phase 4 — Two V1 reports

- Build Income & Expense and Balance Sheet previews from posted ledger data.
- Match pilot-accountant-approved groupings and layouts; show CY/PY values, sign-off fields, and A4 PDF/Excel exports.
- Display unavailable/not-applicable prior-year states honestly.
- Deliverable: report outputs reconcile to the ledger and are ready for accountant review.

## Phase 5 — Prior-year transaction import

- Import prior-year transaction rows through a traceable batch with account mapping, validation, duplicate detection, and control totals.
- Label imported activity and use it to populate previous-year comparative values.
- Deliverable: comparative reports populated from imported source history.

## Phase 6 — AI-assisted capture (required V1 capability)

- Add receipt and paid-bill extraction after the manual transaction path is usable; complete within V1 after ledger/report outputs reconcile against accountant-approved examples.
- AI creates a tenant-scoped draft; the Write user reviews and confirms it. Keep the manual path complete and available.
- Deliverable: tenant-isolated AI drafts that resolve only against the active tenant chart and require Write-user review before posting.

## Later work

Statutory forms, additional books, audit diagnostics, bank matching, customer-editable report templates, broader regulatory eligibility checks, and production cloud deployment are handled as separately scoped phases/projects.

# Phase 0: Refactor & Baseline

**Status:** Open. Gate before Increment 3 / Phase 3 manual transaction development.

## Verification checkpoint — 2026-12-18

- Release build passed without warnings. The .NET suite passed 128 tests with PostgreSQL and RabbitMQ enabled, with zero skipped.
- Angular tests passed 8/8. The production build passed with existing component-style budget warnings for the login and tenant directory pages.
- Both startup SQL scripts applied twice to fresh isolated databases. Accounting has 12 tenant isolation policies. Versioned migration history and an upgrade-from-previous-version test are still missing.
- Live RabbitMQ poison/exhaustion routing, inbox redelivery, profile rollback and profile/tenant conflict tests passed.
- Remaining verification includes Keycloak success followed by database failure and redelivery, the full local smoke flow, and explicit chart/opening rollback, concurrent opening, tenant isolation and last-admin race coverage. Existing tests do not establish all of these cases.
- Release sign-off remains open. The test-runner warning criterion and migration-history requirement are outstanding. Track migration work with the infrastructure owner and stylesheet budgets with the frontend owner. Deferral carries upgrade and UI-size risks.

The next increment is described in [Manual transaction capture and ledger](increment-3-manual-transactions.md). Its implementation remains subject to the gate above.

This hardening task applies to the implementation through Phase 2C. Preserve existing API behavior and tenant isolation while resolving critical architecture and verification findings. The earlier planning Phase 0 remains historical.

## P0 — Data integrity and messaging

- [ ] Add a transactional consumer inbox with a unique consumer/message ID key. Commit local effects and the processed marker together; acknowledge only after commit. Exercise duplicate and concurrent delivery, including a crash before acknowledgement.
- [ ] Preserve outbox publisher confirmations and at-least-once delivery. Reconcile Keycloak side effects after partial failure using durable provisioning state; remote calls cannot participate in the PostgreSQL transaction. Avoid holding database locks during remote calls.
- [ ] Add PostgreSQL integration tests for rollback of tenant/invitation/outbox writes, profile updates, chart changes and opening journal/financial-year lock writes. Verify tenant isolation and concurrent opening posts using separate connections.
- [ ] Protect mutable profile and tenant lifecycle updates against lost updates. Retain existing version checks and locks for settings, chart and membership operations. Verify stale updates and last-admin races.

## P1 — Architecture and contract baseline

- [x] Resolve the EF Core versus direct Npgsql discrepancy in [ADR 0013](../decisions/0013-postgresql-persistence-standard.md) and align agent instructions.
- [ ] Introduce a consistent `IUnitOfWork` boundary for multi-entity writes. Establish versioned, tested schema migrations.
- [ ] Enforce invariants through domain creation and state-transition methods for mutable aggregates. Keep pure value objects and policies where appropriate. Move endpoint orchestration into application handlers and map domain objects to explicit API DTOs.
- [ ] Standardize API validation/conflict responses as Problem Details. Handle 400 and 409 in affected Angular forms, enable TypeScript strict mode and fix resulting errors.
- [ ] Align RabbitMQ retry and dead-letter behavior with the agreed standard. Distinguish transient from permanent failures and test retry exhaustion and poison messages.
- [ ] Add domain tests for lifecycle rules and protected accounts, plus Angular tests for opening balances, chart, settings, profile and user administration. Fix polling cleanup and stale UI updates.

## Exit criteria

- [ ] All P0 items pass automated PostgreSQL and RabbitMQ tests, including failure injection and duplicate delivery. Any external dependency limitation is recorded with a reproducible test plan.
- [ ] Architecture decisions and remaining P1 items are reviewed. Any deferred P1 item has an owner and a documented risk before feature development resumes.
- [ ] .NET Release build and tests, Angular production build and tests, and local end-to-end smoke checks pass. Record any warnings and test environment limitations.
- [ ] Update the implementation checkpoint with verification results and approval to begin Increment 3.

## Deferred verification

- [ ] Run Keycloak provisioning redelivery end-to-end after the remaining issues are resolved. Exercise Keycloak success followed by a database failure and RabbitMQ redelivery. Verify the same identity is reconciled without resetting its password, duplicate memberships are avoided, and the message is acknowledged after durable completion.
- [x] Verify RabbitMQ commit-before-ack redelivery with PostgreSQL using the isolated broker test in `src/Society.TenantManagement.Tests/Infrastructure/PostgresBaselineTests.cs`. This covers the shared inbox and a local test effect; the full Keycloak workflow remains pending.

## Scope boundaries

Keep changes focused on existing flows. General transaction posting, reports, imports and AI remain in their planned increments. Do not rewrite working persistence solely to change libraries.

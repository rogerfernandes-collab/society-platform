# 0013 — PostgreSQL persistence standard

- **Status:** Accepted
- **Date:** 2026-11-27

## Context

Tenant Management and Accounting already use Npgsql and parameterized SQL. Repository instructions also prescribe EF Core, creating conflicting implementation and verification requirements. Both approaches can provide PostgreSQL transactions; the current services rely on explicit SQL for tenant isolation, locking and posting.

## Options considered

- EF Core with Npgsql provides change tracking and ORM migrations, but adopting it now would require rewriting persistence and revalidating locking and row-level security.
- Npgsql with explicit SQL preserves the existing implementation and makes transaction and query behavior visible. It requires manual mapping, migration management and concurrency checks.

## Decision

- Prefer Npgsql ADO.NET with parameterized SQL in each service's Infrastructure layer. Inline SQL is acceptable there. Keep SQL, connections and transactions out of Domain, Application and API endpoints. EF Core is not required for V1; adopting it for a specific use case requires a separate decision.
- Use application-facing persistence ports and an `IUnitOfWork` abstraction for multi-entity writes. Implement it with an explicit `NpgsqlTransaction` on one connection. Commit all local effects together and roll back on failure. Do not hold a database transaction open across remote calls.
- Protect mutable aggregate updates with explicit version checks (or PostgreSQL `xmin` where appropriate). Use constraints and locks where needed for invariants; test concurrent writes and tenant isolation against PostgreSQL.
- Keep one schema owner per database. Store ordered, versioned SQL migrations with a migration history and apply them through a controlled deployment step. Test clean installation and upgrades. API startup must not own production schema evolution.
- Persist outbox records with local state and consumer inbox markers with local effects in the same transaction. External calls require separate reconciliation. Preserve service boundaries and tenant-scoped RLS.

## Consequences

Existing Npgsql stores can be hardened incrementally. Manual SQL mapping and migration discipline become explicit responsibilities. Existing startup schema scripts remain transitional until the versioned migration workflow is implemented and verified. No EF packages or migrations are required to satisfy the persistence standard.

## Scoped amendment — Profile and Tenant concurrency

The requested Profile and Tenant concurrency refactor uses EF Core Npgsql mappings for these two roots only. Their `uint` row versions map to PostgreSQL `xmin`; EF writes enlist in the existing Npgsql transactions. Other persistence remains under the original standard. API clients must submit the profile's `version` on update and the tenant directory's `version` in `If-Match` for lifecycle actions. Stale versions return 409. Missing lifecycle preconditions return 428, and missing profile versions return 409.

## Scoped amendment — Phase 3B ledger

Ledger transaction and journal row mappings use EF Core with Npgsql, including
`xmin` on transaction drafts. The context enlists in the existing
`PostgresUnitOfWork` transaction. Other repositories retain their SQL
implementation. The ledger uses ordered SQL migrations and a database migration
history. Tenant isolation uses explicit predicates, EF query filters, composite
foreign keys and forced RLS.

## References

- [Technical implementation requirements](../architecture/technical-implementation-requirements.md)
- [Phase 0 refactor and baseline](../product/phase-0-refactor-baseline.md)
- [Separate application databases](0008-control-plane-and-accounting-databases.md)

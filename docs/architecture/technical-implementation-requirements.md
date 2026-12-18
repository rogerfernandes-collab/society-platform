# Technical implementation requirements

These requirements apply to all new features and to refactoring existing code when the feature is next changed. They are intended to keep service boundaries explicit and prevent HTTP, domain behavior, and persistence from collapsing into one layer.

## Service layering requirement

Each independently deployable business service must keep these responsibilities separate:

1. **API / presentation:** HTTP route mapping, authentication principal extraction, request/response contracts, HTTP status mapping, and transport concerns only. Endpoints must not contain SQL, database connection handling, transaction management, or business policy.
2. **Application:** use cases and orchestration. It coordinates domain behavior and persistence ports, applies authorization and input rules for a use case, and returns application results. It depends on the service's Domain project, not on PostgreSQL or ASP.NET HTTP types.
3. **Domain:** service-owned entities/value objects, enums, invariants, and business policies. It has no database, web, or infrastructure dependencies.
4. **Infrastructure:** implementations of application persistence/queue/storage ports, SQL and database transactions, external integrations, and service registration. It may depend inward on Application and Domain; those layers must not depend on it.

Dependency direction is inward:

```text
API -> Application -> Domain
Infrastructure -> Application -> Domain
API composition root -> Infrastructure (dependency registration only)
```

The Tenant Management and Accounting microservices are separate bounded contexts. They must not share domain entities or repositories merely because both use the same technology. Cross-service references remain opaque UUIDs enforced through service contracts and provisioning/reconciliation workflows.

## Persistence and transaction rules

- [ADR 0013](../decisions/0013-postgresql-persistence-standard.md) selects Npgsql with parameterized SQL and versioned SQL migrations for V1. EF Core is not required.
- Implement application-facing units of work with explicit Npgsql transactions for multi-entity writes. Enlist all local writes on the same connection and transaction.
- Use parameterized SQL/ORM queries in Infrastructure only.
- A repository/store port belongs to Application; its PostgreSQL implementation belongs to Infrastructure.
- Transaction boundaries required for consistency are implemented in Infrastructure behind application-facing operations/units of work. Domain invariants must be expressed in Domain and enforced atomically by the Application + persistence operation; database constraints are an additional guard, not a substitute for application policy.
- Keep database rows and transport DTOs out of the Domain model. Map at layer boundaries.
- Database schema changes remain explicit, versioned migrations; API startup should not silently own schema evolution.

## Enforcement and review gate

- New endpoints must be thin adapters and contain no SQL text or Npgsql references.
- New business behavior must have an Application use case and a Domain rule where an invariant is involved.
- New persistence must be injected through Application abstractions and implemented in the owning service's Infrastructure project.
- Project references must follow the dependency direction above. Circular references and cross-service Infrastructure/Domain references are prohibited.
- Pull requests and implementation reviews must verify these rules. Add architecture tests or analyzers when the service codebase grows enough to enforce the boundaries mechanically.

## Automated test requirement

- Every business policy and use case must have unit tests for allowed, rejected, boundary, and authorization cases. Application tests use test doubles for persistence ports and assert both outcomes and whether persistence was called.
- HTTP status/validation mapping must be covered by API-level tests where the mapping is non-trivial.
- SQL constraints, transaction behavior, locking, tenant isolation, and migrations require PostgreSQL integration tests; mock-based unit tests alone do not establish persistence correctness.
- New tests are added to the relevant service test project and run in local verification/CI before merge.

## Current application of this rule

Tenant user administration now uses dedicated `Society.TenantManagement.Domain`, `Society.TenantManagement.Application`, and `Society.TenantManagement.Infrastructure` projects. Its endpoint module is an HTTP adapter; SQL, PostgreSQL transactions, and advisory locking are in the Tenant Management Infrastructure store. Email/access-level validation and the last-active-Tenant-Admin policy are represented in Domain/Application. Email invitations remain local records and do not call an email provider.

The `Society.TenantManagement.Tests` project includes unit tests for these domain policies and application use cases. PostgreSQL integration coverage for the store's locking and SQL behavior remains a separate verification task.

This is a pragmatic DDD-aligned service design, not a claim that every service already has a complete aggregate model. Apply richer aggregates and domain events when the corresponding business workflows require them.

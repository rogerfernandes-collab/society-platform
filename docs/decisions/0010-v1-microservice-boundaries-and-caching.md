# 0010 — V1 microservice boundaries and caching

- **Status:** Accepted
- **Date:** 2026-12-10
- **Owners / reviewers:** Product owner

## Context

The product has separate tenant-management and accounting data boundaries. Product Admin must not access accounting records, and asynchronous import/report workloads need independent deployment paths. The product owner selected an API microservice architecture with a gateway.

## Decision

- Put an ASP.NET Core API Gateway in front of application APIs. Angular clients call the gateway; downstream APIs are not public client entry points.
- Deploy separate Tenant Management, Accounting, Import, and Reporting microservices.
- Tenant Management owns the Tenant Management PostgreSQL database and canonical tenant UUIDs, memberships, user access, and tenant lifecycle.
- Accounting owns the Accounting PostgreSQL database, the tenant accounting root, profiles, chart, journals, ledger, and financial source data. It alone owns journal validation and posting.
- Import and Reporting never connect directly to the Accounting database. They use versioned Accounting service contracts for financial writes/reads. To keep V1 to the two selected databases, Accounting persists import-batch and report-run state requested through narrow APIs. Revisit separate stores only if measured needs justify additional databases.
- Do not add Redis to the first tenant/profile increment. Begin without distributed caching and measure. If introduced later, keep caches service-owned, tenant-keyed, versioned, and explicitly invalidated. Never cache credentials, authorization decisions past tenant/membership changes, document or AI context, or authoritative ledger balances.

## Consequences

- Tenant creation is a cross-service, cross-database provisioning workflow. It uses one canonical tenant UUID, resumable states, retries, and reconciliation; there is no cross-database foreign key or distributed transaction.
- The gateway provides routing and shared edge concerns; each service still authenticates/authorizes requests and validates tenant context. The gateway is not the tenant-security boundary.
- Journal posting remains atomic inside Accounting. Import may stage and validate rows but must post accepted transactions through the Accounting API.
- Reporting can scale separately while consuming only authorized Accounting contracts. Cache/report artifacts must identify the tenant and source ledger/mapping version.
- The initial scaffold must include the gateway/service boundaries before domain endpoints are added. Service-to-service contracts and failure semantics are required implementation work, not implicit behavior.

## References

- [Architecture overview](../architecture/overview.md)
- [Technical architecture diagrams](../architecture/technical-architecture-diagrams.md)
- [Database and architecture design review](../architecture/design-review.md)
- [Implementation plan](../product/v1-module-implementation-plan.md)

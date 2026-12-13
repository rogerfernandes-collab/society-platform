# 0008 — Separate Control Plane and Accounting databases

- **Status:** Accepted
- **Date:** 2026-12-08
- **Owners / reviewers:** Product owner

## Context

Product Admin manages tenants and tenant users but must not read accounting records or documents. Tenant accounting data also requires tenant-scoped authorization and PostgreSQL RLS. The product needs an explicit boundary between administration and financial data.

## Decision

Use two separate PostgreSQL databases:

1. **Control Plane database:** tenant registry and lifecycle, minimal Product Admin directory projection (tenant name, Trust/Society type, lifecycle status), platform-admin assignments, tenant-user membership/invitations/deactivation, and application access levels/permissions. The initial-admin email is used for provisioning/invitation, not shown as a directory field. Store identity-provider subject IDs, not passwords or authentication secrets.
2. **Accounting database:** tenant profiles/registration data, committee/trustees/signatories, FY/precision settings, chart and mappings, opening journal, transactions/journal lines, evidence metadata, import batches, and reports.

For V1, place the two databases on one Azure Database for PostgreSQL Flexible Server, with separate database roles and credentials. Production hosting is Azure in India; exact region and Azure services are decided during deployment design. Separate servers may be introduced if isolation, scale, recovery, or compliance needs justify them.

The Control Plane generates the canonical tenant UUID (`tenant_id`). Provision the exact same UUID into the Accounting database's tenant root row; never independently generate or translate the ID in the second database. Membership rows reference the Control Plane tenant with a normal local foreign key. Accounting-owned rows reference the Accounting tenant root with tenant-aware composite keys/foreign keys and RLS. There is no native cross-database foreign key.

The API validates the user's identity, active tenant membership, and access level in the Control Plane before querying Accounting, then uses the canonical tenant UUID as the transaction-local RLS context. Workers receive tenant ID plus a resource ID, load that resource from Accounting, and verify both IDs match before processing. They do not trust an arbitrary tenant ID from a client or queue message without checking the persisted job/resource.

Accounting may persist `tenant_id` and actor/user IDs (`created_by`, `posted_by`, `uploaded_by`, `requested_by`, etc.) as UUID values for tenant scoping and attribution. These references to Tenant Management are **not cross-database foreign keys**. The authenticated service contract carries the validated principal and tenant context; Accounting verifies the requested action against that context. Tenant UUID equality is additionally maintained by the resumable provisioning and reconciliation workflow. All foreign keys remain local to their owning database.

Tenant provisioning is a resumable workflow because there is no transaction spanning both databases: create a pending Control Plane tenant and canonical UUID; create the matching Accounting tenant root/settings/chart; mark the Control Plane tenant active only after the Accounting seed is confirmed; then issue the Tenant Admin invitation. Retries use the same tenant UUID and provisioning operation ID, preventing duplicate tenant roots. A reconciliation job reports pending or mismatched records for retry/repair. Disable first blocks Control Plane access and invalidates application sessions, then marks the Accounting tenant inactive; reactivation reverses the state in a controlled order. Do not physically delete accounting history on disable. Product Admin has no Accounting database credentials.

## Consequences

- Product Admin operations are isolated from accounting data at the database-credential boundary.
- Tenant APIs need distinct data-access configurations for both databases and must perform membership authorization before accounting access.
- Referential integrity is enforced inside each database with local foreign keys. Cross-database tenant identity is enforced by the canonical UUID, provisioning state machine, authorization checks, and reconciliation; it cannot be guaranteed by a PostgreSQL cross-database foreign key.
- Provisioning/deactivation spans databases and needs explicit lifecycle states, retries, and operational handling; it cannot rely on one cross-database transaction.
- Both databases still share server-level resources and administration in the V1 hosting topology. Use a separate server for stronger infrastructure isolation if required.
- The identity provider remains the authority for credentials and authentication; the Control Plane stores application identity references and permissions.

## References

- [Architecture overview](overview.md)
- [Design review](design-review.md)
- [ERD](entity-relationship.md)
- [Technical architecture diagrams](technical-architecture-diagrams.md)
- [Azure PostgreSQL server concepts](https://learn.microsoft.com/en-us/azure/postgresql/configure-maintain/concepts-servers)

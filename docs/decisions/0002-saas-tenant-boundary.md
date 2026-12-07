# 0002 — SaaS tenant and platform administration boundary

- **Status:** Accepted
- **Date:** 2026-12-04
- **Owners / reviewers:** Product owner

## Context

The product is a SaaS for trusts/societies. A product-company admin module manages client organizations, while each trust/society maintains its own accounting records in the application.

## Decision

- Each client trust/society is a tenant.
- The product company has a separate platform-administration module for client/tenant provisioning and management.
- Tenant users access their own organization's workspace using the two tenant access levels Read-only and Write.
- Product-company platform roles are separate from tenant access levels. Ordinary platform administration is for tenant lifecycle and provisioning; access to a tenant's accounting records is not implied.
- Any exceptional support access to tenant records must use a separately defined, authorized, time-limited, and audited workflow.

The legal registration categories and jurisdictions supported for each tenant remain to be defined.

## Consequences

- Model the SaaS client and its isolated records as the tenant boundary.
- Keep platform roles separate from tenant memberships and permissions.
- Enforce tenant scope in API, PostgreSQL, object storage, background jobs, reports, and AI context.
- Specify tenant lifecycle actions, subscription/billing, support access, and which tenant profile setup actions are done by the product company versus tenant users.

## References

- [Product vision](../product/vision.md)
- [Product requirements](../product/requirements.md)
- [Architecture overview](../architecture/overview.md)
- [Build readiness and open business decisions](../product/build-readiness.md)

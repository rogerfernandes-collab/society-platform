# Decision records

[0013 — PostgreSQL persistence standard](0013-postgresql-persistence-standard.md) selects Npgsql and versioned SQL migrations for V1.

**Status:** Draft

Use one file per consequential product, domain, or technical decision. Keep decisions short enough to review and link them from affected documents.

## Decision template

Copy into `NNNN-short-title.md`.

```markdown
# NNNN — Decision title

- **Status:** Proposed | Accepted | Superseded
- **Date:** YYYY-MM-DD
- **Owners / reviewers:** To be recorded

## Context
What needs a decision and why?

## Options considered
What alternatives were considered?

## Decision
What was chosen?

## Consequences
What follows from this choice, including trade-offs?

## References
Sources and related documents.
```

## Proposed records to resolve

- Entity and regulatory scope for the first release.
- Production identity-provider operations and detailed implementation of tenant isolation.
- Chat/model boundary, inference location, and document privacy.
- Ledger posting, approvals, and period correction/closing policy.
- Accountant access and report review/sign-off workflow.

Accepted decisions: [0001 — Modern .NET runtime](0001-modern-dotnet-runtime.md), [0002 — SaaS tenant and platform administration boundary](0002-saas-tenant-boundary.md), [0003 — V1 Maharashtra jurisdiction](0003-v1-maharashtra-scope.md), [0004 — V1 basic reporting](0004-v1-basic-reporting.md), [0005 — V1 accounting and transaction scope](0005-v1-accounting-and-transactions.md), [0006 — reimbursement and receipt scope](0006-v1-reimbursements-and-receipts.md), [0007 — V1 transaction capture and tenant setup](0007-v1-capture-and-tenant-setup.md), [0008 — separate Control Plane and Accounting databases](0008-control-plane-and-accounting-databases.md), [0009 — SignalR for queued-work status](0009-signalr-queue-status.md), [0010 — V1 microservice boundaries and caching](0010-v1-microservice-boundaries-and-caching.md), [0011 — Angular theming and component library](0011-angular-theming-and-component-library.md), and [0012 — Keycloak identity provider](0012-keycloak-identity-provider.md). Other business and architecture decisions remain open.







# Phase 1 readiness review: tenant management and profile

**Status:** Review of the current functional and technical specifications before implementation.

## Recommendation

The specifications are sufficient to start the Product Admin and tenant-profile UI/API skeleton. The product decisions below settle the Phase 1A scope; a concrete identity provider remains to be selected. Keep Phase 1 bounded to provisioning tenants, inviting the first Tenant Admin, and completing the agreed tenant profile. Put FY settings, chart setup, and the opening journal in a following accounting-setup increment.

## Already decided

- Product Admin provisions Trust/Society tenants in the Maharashtra-first V1; public self-registration is disabled.
- Use separate Control Plane and Accounting PostgreSQL databases. Control Plane owns the canonical tenant UUID; the same UUID is seeded in Accounting. Use local foreign keys inside each database, application authorization across them, and retry/reconciliation for partial provisioning.
- Product Admin has no Accounting DB credentials and cannot view accounting records or evidence.
- Tenant access levels are Read-only and Write. Tenant Admin is an additional permission. Tenant Admin manages profile and tenant users.
- Product Admin can administer tenant users and disable/reactivate tenants. Disable immediately blocks tenant access and invalidates active application sessions. Azure in India is the production hosting direction.
- Use an API gateway with separate Tenant Management, Accounting, Import, and Reporting microservices; preserve the two database ownership boundaries. See the technical architecture diagram.

## Remaining implementation choices

| # | Question to settle | Suggested V1 default | Why it blocks or affects Phase 1 |
|---|---|---|---|
| 1 | Which concrete identity provider will implement sign-in? | Use OAuth 2.0 with OpenID Connect (OIDC). Bootstrap the first Product Admin with a unique temporary password managed by the provider, require password change at first login, and do not require MFA. | OAuth 2.0 alone is an authorization framework; OIDC supplies authentication identity/claims. The concrete provider is needed before production sign-in. |
| 2 | Which detailed fields, effective-date rules, and designation values belong in Phase 1B governance records? | Specify these during Phase 1B design; they do not block Phase 1A. | Committee members, trustees, designations, and signatories have been assigned to Phase 1B. |

## Spec review findings addressed

1. Phase 1A is limited to tenant provisioning and core profile; accounting setup and opening journal are later.
2. Product Admin stores minimal provisioning/directory fields; Accounting owns the authoritative organization profile.
3. Tenant defaults may be overridden, but a durable accounting audit trail is deferred. Operational logs are not a transaction history.
4. The ERD uses controlled master references for access levels and platform roles.

## Proposed implementation slices

### Phase 1A — Tenant provisioning and core profile

- Product Admin sign-in and authorization.
- Tenant directory, create tenant, and provisioning-state display.
- Cross-database provisioning using canonical tenant UUID and resumable retries.
- Invite initial Tenant Admin and handle acceptance, expiry/resend, and already-registered email.
- Tenant Admin sign-in, tenant membership check, and core profile form.
- Angular route guards, known legacy redirects, 404/access-denied/error states, and SPA deep-link fallback.
- Structured operational logs for provisioning and sign-in failures.

Phase 1A UI and API work can begin with local development authentication while the production identity provider is selected. Keep the auth boundary behind OIDC-compatible interfaces. Authentication secrets stay in the provider; do not store the temporary password in either application database. Use a unique temporary password per account, not one shared default password.

## Confirmed decisions for Phase 1

- The initial Tenant Admin receives Write access plus the separate Tenant Admin permission; one identity may belong to multiple tenants.
- Product Admin creates tenants using name, Trust/Society type, and initial admin email; its directory shows only tenant name, type, and lifecycle status.
- Phase 1A captures core organization details (name, address, contact, entity type) and registration records. Committee, trustee, designation, and signatory management follow in Phase 1B.
- Registration type, number, registering authority, and registration date are required; registration evidence is optional. Seed the registration-type master with Maharashtra Society, Maharashtra Public Trust, and Maharashtra Private Trust.
- Product Admin can disable and reactivate tenants. Disable blocks application requests immediately and invalidates active application sessions.
- Transaction-category details and evidence are optional in V1, including reimbursement metadata. Reimbursements still map to a separate expense account.
- Troubleshooting/security logs are in scope. A durable business/accounting audit trail is not.

## Phase 1A test acceptance gate

- Unit tests cover tenant provisioning state transitions, role checks, and profile/registration validation rules.
- PostgreSQL integration tests prove Tenant Management and Accounting use separate databases, provisioning uses the same canonical tenant UUID, and partial provisioning can be retried without duplicate tenant roots.
- Authorization tests prove Product Admin directory responses contain only name/type/status and cannot read accounting data or evidence; cross-tenant profile access is denied.
- Lifecycle tests prove disabling blocks requests for existing as well as new sessions, and reactivation restores authorized access without removing data.
- Contract tests cover Gateway routing and versioned Tenant Management ↔ Accounting provisioning calls, including failure responses.
- End-to-end tests cover tenant create → initial Tenant Admin access → profile completion → disable/reactivate.
- All required checks run in CI on pull requests; failures block merge. No fixed coverage percentage is required for V1.

### Phase 1B — Governance profile records (if retained in the first profile milestone)

- Committee members, trustees, designations, effective dates, and report signatories.
- Confirm required fields, master data, validation rules, and whether committee members and trustees can overlap.

### Phase 2 — Accounting setup

- FY/precision settings, tenant chart/default mappings, and one balanced opening journal.
- Only after this completes, enable transaction capture.

## Can be decided after Phase 1A

- Exact Azure region, web/API hosting product, RabbitMQ hosting, and production observability vendor; local development can start first.
- Reports, transaction screens, imports, SignalR queue status, document AI model/OCR, and statutory report templates.
- Committee tenure reminders, registration eligibility, accountant direct access, and durable accounting audit trail.

# 0012 — Keycloak as the OpenID Connect identity provider

- **Status:** Accepted
- **Date:** 2026-12-13
- **Owners / reviewers:** Product owner

## Context

The application needs OAuth 2.0 / OpenID Connect sign-in for Product Admins and tenant users. Local development needs a repeatable provider, and production is planned for Azure in India. Keycloak stores credentials. Regular-user provisioning temporarily stores an encrypted initial password in the outbox until provisioning completes or fails. Product Admin MFA is not required for V1; the first Product Admin uses a temporary password and must change it at first sign-in.

## Decision

- Use Keycloak as the OIDC identity provider in local development and as the selected provider for the planned production deployment, subject to production infrastructure and operational design.
- Run Keycloak locally in Docker development mode, bound to loopback, with an imported `society-local` realm. The realm uses an Angular public client with Authorization Code flow and PKCE S256; implicit and direct password-grant flows are disabled.
- Configure APIs as resource servers that validate issuer, signature, lifetime, and the `society-api` audience using Keycloak discovery/JWKS. API authorization still checks Tenant Management membership, Product Admin assignment, tenant status, and operation-specific permissions; a Keycloak realm role or a valid token alone does not authorize accounting access.
- Use Keycloak's OIDC subject (`sub`) as the external identity key. Tenant Management assigns/maintains the application's stable `user_id` UUID and maps it to the provider subject. Accounting may store a `user_id` UUID for attribution, but it has no cross-database FK; service authorization validates actor context.
- Seed a local-only Product Admin identity in the imported development realm using a temporary password supplied via ignored `.env` configuration. Keycloak requires the password update at first login. Never reuse local credentials, realm export data, or development mode configuration in production.
- Keep the local Product Admin role in the Keycloak realm for authentication/UI bootstrap only; the authoritative Product Admin assignment and tenant access remain application authorization data in Tenant Management.

## Consequences and remaining production work

- Local services can share one predictable issuer and client/audience configuration. A host-run API validates tokens from `http://localhost:8080/realms/society-local`; production must use a stable HTTPS issuer URL.
- The local realm is seeded at initial Keycloak startup. Editing the import file does not overwrite an already-imported realm. Reset only the Keycloak development volume to re-import it; do not remove the PostgreSQL volume as part of that step.
- Production requires Keycloak production mode, TLS/ingress, a production database and backups, high availability/recovery design, secrets management, realm/client administration, upgrade/patch ownership, and monitoring. This is not configured by the local Compose setup.
- Decide whether production Keycloak is self-hosted on Azure or delivered through a managed operating arrangement, plus its database topology and recovery targets, before production deployment. The existing two application databases remain Control Plane and Accounting; Keycloak's operational persistence is an identity-provider concern and must be explicitly accounted for in deployment architecture.
- Product Admin MFA remains disabled for the V1 decision. Revisit based on deployment security review; do not silently enable an extra login factor in the initial flow.

## Local development

1. Copy `.env.example` to `.env` and change the local-only passwords.
2. Start dependencies with `docker compose up -d postgres keycloak`.
3. Run `scripts/seed-local-product-admin.ps1`. It uses the bootstrap Admin Console credentials from `.env` to set the Product Admin's temporary password and prints the user's Keycloak subject for Tenant Management bootstrap. The password is not committed in the realm file and Keycloak requires it to be changed at first login.
4. Run the Tenant Management API and gateway in Development. The API validates bearer tokens for the configured issuer and `society-api` audience; Product Admin authorization additionally checks the subject against the Control Plane assignment table.

The Angular client uses the `society-web` public client with Authorization Code + PKCE and keeps access tokens in memory. It sends bearer tokens only to the configured gateway origin. After sign-in, the SPA calls `/api/v1/auth/me`; Tenant Management resolves Product Admin assignment by Keycloak subject in the Control Plane database and returns the navigation permission. API authorization remains authoritative. Realm roles may support identity-provider administration, but the SPA does not rely on them for this decision.

# Society Platform Web

Angular 22 standalone SPA using Angular Material (MIT) and the official Keycloak JavaScript client. The app has separate Product Admin and tenant route shells. After sign-in, the SPA calls the authenticated `/api/v1/auth/me` endpoint; Tenant Management checks Product Admin assignment against the Control Plane and returns the navigation permission. The API remains authoritative for every protected operation.

## Run locally

From the repository root, start PostgreSQL and Keycloak using the root README instructions. In this folder, run:

```powershell
npm ci
npm start
```

Open http://localhost:4200. Runtime URLs/client settings are in `public/app-config.json`; replace them through environment-specific deployment configuration rather than hardcoding production values. Keycloak uses Authorization Code with PKCE S256. The SPA never handles the user's password.

## Current screens

- `/login` — Keycloak-backed sign-in with offline-provider feedback.
- `/admin/tenants` — Product Admin tenant directory loaded through the API gateway.
- `/admin/tenants/new` — validates and submits tenant name, Trust/Society type, and initial Tenant Admin email. The API persists the tenant and pending integration records; the invite is not yet delivered.
- `/tenant` — authenticated workspace placeholder. It does not load accounting data or claim tenant membership is verified.
- Unknown routes and unauthorised Product Admin navigation have in-app status pages.

The authenticated token interceptor sends a bearer token only to the configured API base URL. Tenant Management checks Product Admin assignment against the Control Plane; frontend guards are navigation aids only. Tenant membership checks remain necessary before exposing tenant workspace data.

## Build

```powershell
npm run build
```

Angular Material styles and application design tokens live in `src/styles.scss`; avoid paid UI packages or external icon/font dependencies.

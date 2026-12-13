# Society Platform Web

Angular 22 standalone SPA using Angular Material (MIT) and the official Keycloak JavaScript client. The app has separate Product Admin and tenant route shells. Product Admin is guarded by the local Keycloak `product-admin` realm role; tenant data must still be authorized by the Tenant Management API before it is implemented.

## Run locally

From the repository root, start PostgreSQL and Keycloak using the root README instructions. In this folder, run:

```powershell
npm ci
npm start
```

Open http://localhost:4200. Runtime URLs/client settings are in `public/app-config.json`; replace them through environment-specific deployment configuration rather than hardcoding production values. Keycloak uses Authorization Code with PKCE S256. The SPA never handles the user's password.

## Current screens

- `/login` — Keycloak-backed sign-in with offline-provider feedback.
- `/admin/tenants` — Product Admin tenant directory with explicit API-not-connected state.
- `/admin/tenants/new` — validates and submits the planned tenant provisioning contract; until that API exists, the page preserves the form and reports that no tenant was saved.
- `/tenant` — authenticated workspace placeholder. It does not load accounting data or claim tenant membership is verified.
- Unknown routes and unauthorised Product Admin navigation have in-app status pages.

The authenticated token interceptor sends a bearer token only to the configured API base URL. API authorization and Tenant Management membership checks remain mandatory server-side; frontend guards are navigation aids only.

## Build

```powershell
npm run build
```

Angular Material styles and application design tokens live in `src/styles.scss`; avoid paid UI packages or external icon/font dependencies.

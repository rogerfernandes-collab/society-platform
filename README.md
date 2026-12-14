# Trust/Society Accounting SaaS

Cloud-based SaaS accounting platform for trusts/societies in India. Each trust/society is a client tenant. A separate product-company admin module provisions and manages those client tenants; trust users work only within their own tenant.

## Project status

Phase 1A is underway. Product Admin provisioning, manual tenant invitations, membership/access administration, tenant selection, and the first Accounting profile API/UI slice are scaffolded. The Accounting API checks membership with Tenant Management before accessing its separate database and applies tenant-keyed PostgreSQL RLS to profile records. Email invitation delivery and outbox-driven tenant provisioning are still pending. See the [documentation index](docs/README.md), [Tenant Management API](docs/architecture/tenant-management-api-v1.md), [Phase 1 readiness review](docs/product/phase-1-readiness-review.md), and [initial product vision](docs/product/vision.md).

## Current working direction

- Multi-tenant SaaS: each client trust/society is a tenant; product-company admins provision and manage tenants.
- Effective-dated society and committee information for reports.
- Conventional double-entry books with manual and chat-assisted transaction drafting.
- Human confirmation before AI-assisted entries are posted.
- Accountant-review workpapers and A4 PDF/Excel output.
- Proposed stack: Angular with Angular Material (MIT), ASP.NET Core 11 APIs, PostgreSQL, RabbitMQ, Azurite locally, Azure storage in production. The local machine now has the .NET 11 SDK installed.

## Local scaffold

The current scaffold contains an Angular 22 app, a local Keycloak realm, an ASP.NET Core YARP gateway, a Tenant Management API, and an Accounting API. Product Admin and tenant membership authorization is checked against the Control Plane. Tenant profiles are stored in the separate Accounting database.

Prerequisites: .NET 11 SDK, Node.js 26, npm, and Docker Desktop.

```powershell
Copy-Item .env.example .env
# Edit .env and change the Keycloak Admin Console password before starting services.
docker compose up -d postgres keycloak
$env:DOTNET_CLI_HOME = Join-Path (Get-Location) '.dotnet-cli'
dotnet build SocietyPlatform.slnx
```

After Keycloak is healthy, run `./scripts/sync-local-keycloak-claims.ps1` to install the subject and verified-email token claims, then run `./scripts/seed-local-product-admin.ps1` to set a temporary Product Admin password from your ignored `.env` file. Sign out and back in after claim changes. In the first service terminal, start Tenant Management:

```powershell
dotnet run --project src/Society.TenantManagement.Api --urls http://localhost:5110
```

In a second terminal, start the Accounting API:

```powershell
dotnet run --project src/Society.Api --urls http://localhost:5100
```

In a second terminal, start the gateway:

```powershell
$env:DOTNET_CLI_HOME = Join-Path (Get-Location) '.dotnet-cli'
dotnet run --project src/Society.Gateway --urls http://localhost:5108
```

Local Keycloak is available at http://localhost:8080. The local `society-local` realm, `society-web` SPA client, `society-api` audience, and temporary `product-admin` user are imported on first startup. The password stays out of the tracked realm export; Keycloak requires the temporary password to be changed at first sign-in. The Angular app runs separately:

```powershell
Set-Location src/Society.Web
npm ci
npm start
```

Open http://localhost:4200 (or http://localhost:4300 when port 4200 is occupied) and sign in as `product-admin`. Do not use `local-admin` here: that username is only for the Keycloak Admin Console. The Product Admin password is the `KEYCLOAK_DEV_PRODUCT_ADMIN_PASSWORD` value in `.env`. The development API explorer is at http://localhost:5108/swagger. The Accounting API's explorer is at http://localhost:5100/swagger. Tenant Admins can manage memberships/invitations, select an organisation, and create/update its profile. Local invitations are recorded without sending email; the invitee's Keycloak account must be provisioned separately. The provisioning outbox worker is also not implemented yet.

Keycloak runs in development mode and is bound to localhost only. Do not use its local realm export, credentials, or Compose configuration in production. See [Decision 0012](docs/decisions/0012-keycloak-identity-provider.md) for details and production work still required.

## Important open design items

- Confirm each tenant's Maharashtra registration and applicable report/exemption path with an accountant/legal reviewer.
- Target modern .NET 11; confirm hosting compatibility and keep a regular upgrade path.
- Clarify local Ollama/model requirements and data-processing boundary.
- Define ledger, posting, correction, review, and financial-period rules.

## Documentation

Start at [docs/README.md](docs/README.md). Initial user notes are being translated into structured requirements and architecture proposals; no proposed architecture is accepted until recorded as a decision.





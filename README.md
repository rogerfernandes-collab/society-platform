# Trust/Society Accounting SaaS

Cloud-based SaaS accounting platform for trusts/societies in India. Each trust/society is a client tenant. A separate product-company admin module provisions and manages those client tenants; trust users work only within their own tenant.

## Project status

Phase 1A scaffolding started; tenant and accounting behaviors are not implemented yet. See the [documentation index](docs/README.md), [Phase 1 readiness review](docs/product/phase-1-readiness-review.md), and [initial product vision](docs/product/vision.md).

## Current working direction

- Multi-tenant SaaS: each client trust/society is a tenant; product-company admins provision and manage tenants.
- Effective-dated society and committee information for reports.
- Conventional double-entry books with manual and chat-assisted transaction drafting.
- Human confirmation before AI-assisted entries are posted.
- Accountant-review workpapers and A4 PDF/Excel output.
- Proposed stack: Angular with Angular Material (MIT), ASP.NET Core 11 APIs, PostgreSQL, RabbitMQ, Azurite locally, Azure storage in production. The local machine now has the .NET 11 SDK installed.

## Local scaffold

The current scaffold contains API and domain/application/infrastructure project boundaries, local PostgreSQL databases, and a local Keycloak realm with API bearer-token validation. It still has no Angular login screens, tenant CRUD, tenant authorization/membership lookup, or accounting behavior.

Prerequisites: .NET 11 SDK and Docker Desktop.

```powershell
Copy-Item .env.example .env
# Edit .env and change all local-only passwords before starting services.
docker compose up -d postgres keycloak
$env:DOTNET_CLI_HOME = Join-Path (Get-Location) '.dotnet-cli'
dotnet build SocietyPlatform.slnx
dotnet run --project src/Society.Api
```

Local Keycloak is available at http://localhost:8080. The local `society-local` realm, `society-web` SPA client, `society-api` audience, and temporary `product-admin` user are imported on first startup. The API validates bearer tokens and exposes `GET /api/v1/auth/me` as an authenticated integration seam. The Angular login UI, tenant-management endpoints, database migrations, and Product Admin workflows are still pending.

Keycloak runs in development mode and is bound to localhost only. Do not use its local realm export, credentials, or Compose configuration in production. See [Decision 0012](docs/decisions/0012-keycloak-identity-provider.md) for details and production work still required.

## Important open design items

- Confirm each tenant's Maharashtra registration and applicable report/exemption path with an accountant/legal reviewer.
- Target modern .NET 11; confirm hosting compatibility and keep a regular upgrade path.
- Clarify local Ollama/model requirements and data-processing boundary.
- Define ledger, posting, correction, review, and financial-period rules.

## Documentation

Start at [docs/README.md](docs/README.md). Initial user notes are being translated into structured requirements and architecture proposals; no proposed architecture is accepted until recorded as a decision.





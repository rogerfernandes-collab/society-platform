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

The current scaffold contains the API and domain/application/infrastructure project boundaries plus a local PostgreSQL service with separate Control Plane and Accounting databases. The API currently exposes health and scaffold endpoints only; it contains no tenant CRUD, authentication, or accounting behavior.

Prerequisites: .NET 11 SDK and Docker Desktop.

```powershell
docker compose up -d postgres
$env:DOTNET_CLI_HOME = Join-Path (Get-Location) '.dotnet-cli'
dotnet build SocietyPlatform.slnx
dotnet run --project src/Society.Api
```

OpenAPI/OIDC provider, Angular client, database migrations, and tenant endpoints are intentionally pending. These should follow reviewed Phase 1A flows and acceptance criteria.

## Important open design items

- Confirm each tenant's Maharashtra registration and applicable report/exemption path with an accountant/legal reviewer.
- Target modern .NET 11; confirm hosting compatibility and keep a regular upgrade path.
- Clarify local Ollama/model requirements and data-processing boundary.
- Define ledger, posting, correction, review, and financial-period rules.

## Documentation

Start at [docs/README.md](docs/README.md). Initial user notes are being translated into structured requirements and architecture proposals; no proposed architecture is accepted until recorded as a decision.





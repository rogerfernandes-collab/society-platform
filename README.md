# Trust/Society Accounting SaaS

Cloud-based SaaS accounting platform for trusts/societies in India. Each trust/society is a client tenant. A separate product-company admin module provisions and manages those client tenants; trust users work only within their own tenant.

## Project status

Phase 1A includes Product Admin provisioning and lifecycle controls, an outbox worker, manual tenant invitations, membership/access administration, tenant selection, and the Accounting profile API/UI. The Accounting API checks membership before accessing its separate database and applies tenant-keyed PostgreSQL RLS to profile records. Email invitation delivery remains deferred. See the [documentation index](docs/README.md), [Tenant Management API](docs/architecture/tenant-management-api-v1.md), and [implementation plan](docs/product/v1-module-implementation-plan.md).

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
docker compose up -d postgres keycloak rabbitmq
$env:DOTNET_CLI_HOME = Join-Path (Get-Location) '.dotnet-cli'
dotnet build SocietyPlatform.slnx
```

After Keycloak is healthy, run `./scripts/sync-local-keycloak-claims.ps1` to install the subject and verified-email token claims, then run `./scripts/seed-local-product-admin.ps1` to set a temporary Product Admin password from your ignored `.env` file. Run `./scripts/configure-local-provisioner.ps1` to configure the local service client, including when the realm already exists. Sign out and back in after claim changes. In the first service terminal, start Tenant Management:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src/Society.TenantManagement.Api --urls http://localhost:5110
```

In a separate terminal, start the provisioning consumer:

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
dotnet run --project src/Society.TenantManagement.ProvisioningWorker
```

The Tenant Management API publishes its outbox to RabbitMQ. The standalone
worker consumes provisioning messages and calls Accounting. Run both processes
for tenant provisioning to complete.
In a second terminal, start the Accounting API:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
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

Open http://localhost:4200 (or http://localhost:4300 when port 4200 is occupied) and sign in as `product-admin`. Do not use `local-admin` here: that username is only for the Keycloak Admin Console. The Product Admin password is the `KEYCLOAK_DEV_PRODUCT_ADMIN_PASSWORD` value in `.env`. The development API explorer is at http://localhost:5108/swagger. The Accounting API's explorer is at http://localhost:5100/swagger. The tenant directory shows provisioning status and supports disable, reactivate, and retry. Local invitations are recorded without sending email. The invitee's Keycloak account must be provisioned separately with a verified email.

Run `dotnet test SocietyPlatform.slnx` for the unit tests. For an onboarding smoke check, start both APIs and the gateway, create a tenant, wait for its status to become active, then sign in as the invited user and select **Check for invitations**. Verify profile edits as Tenant Admin and confirm that disabling the tenant blocks profile access.

With both APIs running locally, `./scripts/smoke-phase-1a.ps1` also checks the API flow against Keycloak and PostgreSQL. It creates temporary identities and a tenant and removes those records afterward. The script targets the local Compose containers and reads the local Keycloak admin credentials from `.env`.

The worker uses the development-only `society-provisioner` client. Configure `Provisioning:TokenUrl`, `Provisioning:ClientId`, `Provisioning:ClientSecret`, and `Provisioning:AccountingUrl` through secure configuration for other environments. Configure `Provisioning:AllowedClientId` on Accounting. Never reuse the local secret in production.

Keycloak runs in development mode and is bound to localhost only. Do not use its local realm export, credentials, or Compose configuration in production. See [Decision 0012](docs/decisions/0012-keycloak-identity-provider.md) for details and production work still required.

## Important open design items

- Confirm each tenant's Maharashtra registration and applicable report/exemption path with an accountant/legal reviewer.
- Target modern .NET 11; confirm hosting compatibility and keep a regular upgrade path.
- Clarify local Ollama/model requirements and data-processing boundary.
- Define ledger, posting, correction, review, and financial-period rules.

## Documentation

Start at [docs/README.md](docs/README.md). Initial user notes are being translated into structured requirements and architecture proposals; no proposed architecture is accepted until recorded as a decision.





## Local messaging and onboarding

RabbitMQ runs on AMQP port 5673. Its management console is at http://localhost:15673
with the local-only credentials `society_local` and `local-broker-only`.
The alternate host ports avoid conflicts with other local brokers.

Tenant creation writes the tenant, invitation and outbox message in one database
transaction. The outbox publisher sends a persistent message with publisher confirms
to `society.tenant-provisioning.v1`. The standalone provisioning worker
calls Accounting using a Keycloak service token and acknowledges the delivery after
recording the outcome. Failed Accounting calls are scheduled in the outbox for
retry after 30 seconds, up to five attempts. Invalid messages go to
`society.tenant-provisioning.v1.dead`. A crash can cause redelivery, so Accounting
provisioning is idempotent. Product Admin can retry a failed tenant.

For manual onboarding, copy the onboarding link from Product Admin tenant
management or Tenant Admin user administration. The link opens
http://localhost:4200/onboarding when using the default frontend port.
Create the invitation for the intended email and arrange a Keycloak account
with that verified email. Share the link through your existing channel. The
recipient signs in and accepts matching pending invitations. The link itself
grants no access and does not create an account or send email. One identity may
accept invitations for multiple tenants. The API requires a verified email claim.

For non-development deployments, configure `Messaging:RabbitMqUri` using secure
configuration, and replace the local credentials. Broker TLS, production topology,
monitoring and Azure Service Bus integration remain deployment work.

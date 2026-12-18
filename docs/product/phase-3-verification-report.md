# Phase 3 Verification Report

## Verdict

**BLOCKED for clean-build sign-off.** All tests passed and both builds succeeded. The Angular production build reports two existing stylesheet budget warnings. Resolve the warnings or explicitly accept them before advancing under the clean-build gate.

## Verification results

| Step | Result | Evidence |
| --- | --- | --- |
| Architecture boundaries | Pass | Domain has no infrastructure, HTTP, EF Core, Npgsql or RabbitMQ references. Application references Domain without these dependencies. |
| .NET Release build | Pass | 0 errors, 0 warnings. Isolated build output avoided locks from running local APIs. |
| PostgreSQL migrations | Pass | Clean schema and previous-version upgrade, repeat migration, migration history and tenant RLS checked in isolated test schemas. |
| .NET tests | Pass | 152 passed, 0 failed, 0 skipped. Society.Tests 65, Society.TenantManagement.Tests 87. |
| Angular tests | Pass | 20 passed, 0 failed, 0 skipped across 7 files. |
| Angular production build | Warning | Build succeeded with two component stylesheet budget warnings. |

## Phase 3E coverage

- Ledger balance and lifecycle invariants, including closed-year posting and offsetting reversals.
- HTTP integration tests for tenant isolation, validation responses, concurrent posting returning one success and one 409, and PostgreSQL rollback after an injected write failure.
- Angular form validation and actionable 400/409 handling, transaction dashboard and fiscal-year controls.
- Existing broker redelivery tests also ran successfully. The HTTP tests use test authentication and tenant verification. Live Keycloak provisioning was outside this run.

## Build warnings and environment

The production build reports the following warnings. Both files exceed the configured 4.00 kB component budget.

```text
src/app/pages/login-page.component.scss exceeded maximum budget. Budget 4.00 kB was not met by 371 bytes with a total of 4.37 kB.
src/app/pages/tenant-directory.component.scss exceeded maximum budget. Budget 4.00 kB was not met by 2.34 kB with a total of 6.34 kB.
```

The initial standard .NET build encountered MSB3026 file-copy retries while local API processes held output files open. The isolated Release build and subsequent tests succeeded. Temporary files and build artifacts were placed on the workspace drive because the system drive was full. NuGet auditing was disabled for the isolated restore, so dependency vulnerability status was not verified.

## Reproduction

From the repository root, with PostgreSQL and RabbitMQ available and the integration-test environment configured, run the following commands. Stop local APIs first if their build outputs are locked, or use a separate artifacts directory as shown.

```powershell
dotnet build SocietyPlatform.slnx --configuration Release --artifacts-path ../.codex-tmp/phase3-artifacts -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false -p:RestoreIgnoreFailedSources=true
dotnet test SocietyPlatform.slnx --configuration Release --no-build --no-restore --artifacts-path ../.codex-tmp/phase3-artifacts --logger "console;verbosity=detailed"
Push-Location src/Society.Web
npm test -- --watch=false
npm run build -- --configuration production
Pop-Location
```

The ledger persistence tests create isolated PostgreSQL schemas and cover clean and upgrade migration paths. The full integration suite requires its configured database and broker. An injected PostgreSQL exception is expected in the rollback test and appears in detailed test output.

# Local import service

Run PostgreSQL, RabbitMQ and Keycloak using the existing local compose setup. Apply accounting migrations with the Accounting API `--migrate-ledger` option before starting services outside Development.

Set a strong local secret in the shell and run the client setup script from the repository root.

```powershell
$env:IMPORT_WORKER_CLIENT_SECRET = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
./scripts/configure-local-import-worker.ps1
```

In the Accounting API shell set `ImportWorker__ClientId` to `society-import-worker` and `RabbitMQ__Uri` to the local broker URI. In the Import API shell set `ImportWorker__ClientId` to the same value, `ImportWorker__ClientSecret` to the generated secret, `ImportWorker__TokenUrl` to the Keycloak token endpoint and `RabbitMQ__Uri` to the same broker URI. Set `ASPNETCORE_ENVIRONMENT=Development` for both local services. Keep secrets in the shell or a secret store.

```powershell
$env:ImportWorker__ClientId = 'society-import-worker'
$env:ImportWorker__ClientSecret = $env:IMPORT_WORKER_CLIENT_SECRET
$env:ImportWorker__TokenUrl = 'http://localhost:8080/realms/society-local/protocol/openid-connect/token'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5130'
dotnet run --project src/Society.Import.Api --no-launch-profile
```

Set `RabbitMQ__Uri` in both service shells before running. The worker uses client credentials with the Accounting audience. Accounting restricts internal endpoints to the configured client ID. Configure production issuer, audience, TLS, secrets and broker permissions separately.

## File format

Use **Transaction imports → Download Excel template** to get a tenant-specific workbook. The Transactions sheet contains the required headers, Accounts lists active postable account IDs, and Instructions explains the fields. Enter data on the first sheet and upload the saved workbook. The account list is a snapshot and is revalidated on import.

The authorized download endpoint is `GET /api/v1/import/tenants/{tenantId}/batches/template.xlsx`.

CSV uses UTF-8 and XLSX uses the first worksheet with text values. Maximum file size is 2 MB and maximum data rows are 10,000. The header is `date,type,amount,description,settlementAccountId,destinationAccountId,allocations`. Dates use YYYY-MM-DD. Allocations are a JSON array of objects with accountId and amount. Transfers require a destination and no allocations. Each account UUID must belong to the selected tenant.

The optional multipart `controls` field is JSON with income, expense, debits and credits numeric values. Totals cover validated rows only and mismatches block confirmation. Opening and closing cash/bank reconciliation remains pending.

Poll batch status as the authoritative state. The authorized SignalR subscription emits BatchChanged after processing. Notifications can be missed during reconnects.

Invalid-row downloads contain the original seven columns plus an error column. Correct the values and upload the CSV again. Spreadsheet formula markers are prefixed with an apostrophe in the export and recognized on reupload. Preserve the header names. The error column is ignored during import.

Set RabbitMQ__ImportQueue to override the default society.import queue. Its dead-letter queue uses the same name with .dlq appended. Configure the same value on Accounting and Import API.

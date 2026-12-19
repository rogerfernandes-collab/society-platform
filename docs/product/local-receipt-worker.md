# Local receipt extraction

Start PostgreSQL, RabbitMQ, Keycloak and the Accounting API as in the local setup. Apply migrations using the Accounting API `--migrate-ledger` command. Start a local Ollama server and pull a vision-capable model supported by your hardware.

Configure a dedicated Keycloak client in a shell from the repository root.

```powershell
$env:RECEIPT_WORKER_CLIENT_SECRET = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
./scripts/configure-local-receipt-worker.ps1
```

Set these environment variables in the Accounting API shell.

```powershell
$env:ReceiptWorker__ClientId = 'society-receipt-worker'
# Set RabbitMQ__Uri to the local broker connection URI.
```

Set these variables in the receipt worker shell, supplying the same secret securely.

```powershell
$env:ReceiptWorker__ClientId = 'society-receipt-worker'
$env:ReceiptWorker__ClientSecret = $env:RECEIPT_WORKER_CLIENT_SECRET
$env:ReceiptWorker__TokenUrl = 'http://localhost:8080/realms/society-local/protocol/openid-connect/token'
$env:Ollama__Model = '<installed vision model>'
$env:Ollama__BaseUrl = 'http://localhost:11434/'
$env:ASPNETCORE_URLS = 'http://localhost:5140'
# Set RabbitMQ__Uri to the same broker URI as Accounting.
dotnet run --project src/Society.ReceiptWorker --no-launch-profile
```

PNG and JPEG images are supported directly. For PDF files install Poppler and set `PdfRenderer__Executable` to the absolute path to pdftoppm. Only the first page is rendered at a bounded resolution. Without a renderer, PDF extraction fails with guidance to upload an image. Run the renderer in an isolated worker environment and protect its temporary directory.

Requests contain one tenant's single document, without conversation history. Keep Ollama private, disable request-body logging and use appropriate network isolation. Extracted fields require explicit review and draft creation. Posting uses the existing ledger workflow. Broker failures retry with bounded exponential delay and route exhausted deliveries to the receipt queue's .dlq. The queue defaults to society.receipts and can be overridden with RabbitMQ__ReceiptQueue in both services.

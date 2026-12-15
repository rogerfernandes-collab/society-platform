$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$envFile = Join-Path $repoRoot '.env'
if (-not (Test-Path -LiteralPath $envFile)) { throw 'Create .env from .env.example first.' }
$settings = @{}
foreach ($line in Get-Content -LiteralPath $envFile) {
    if ($line -match '^\s*([A-Z0-9_]+)=(.*)\s*$') { $settings[$Matches[1]] = $Matches[2] }
}
foreach ($key in @('KEYCLOAK_ADMIN_USERNAME', 'KEYCLOAK_ADMIN_PASSWORD')) {
    if ([string]::IsNullOrWhiteSpace($settings[$key])) { throw "Missing $key in .env." }
}
$token = Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/realms/master/protocol/openid-connect/token' `
    -ContentType 'application/x-www-form-urlencoded' -Body @{
        client_id = 'admin-cli'; username = $settings['KEYCLOAK_ADMIN_USERNAME']
        password = $settings['KEYCLOAK_ADMIN_PASSWORD']; grant_type = 'password'
    }
$headers = @{ Authorization = "Bearer $($token.access_token)" }
$realmUrl = 'http://localhost:8080/admin/realms/society-local'
$client = Invoke-RestMethod -Uri "$realmUrl/clients?clientId=society-provisioner" -Headers $headers | Select-Object -First 1
$body = @{
    clientId = 'society-provisioner'; name = 'Local tenant provisioning service'; enabled = $true
    protocol = 'openid-connect'; publicClient = $false; secret = 'local-provisioner-only'
    serviceAccountsEnabled = $true; standardFlowEnabled = $false; directAccessGrantsEnabled = $false
} | ConvertTo-Json -Depth 8
if ($client) {
    Invoke-RestMethod -Method Put -Uri "$realmUrl/clients/$($client.id)" -Headers $headers -ContentType 'application/json' -Body $body | Out-Null
} else {
    Invoke-RestMethod -Method Post -Uri "$realmUrl/clients" -Headers $headers -ContentType 'application/json' -Body $body | Out-Null
    $client = Invoke-RestMethod -Uri "$realmUrl/clients?clientId=society-provisioner" -Headers $headers | Select-Object -First 1
}
$mapper = @{
    name = 'society-api-audience'; protocol = 'openid-connect'; protocolMapper = 'oidc-audience-mapper'; consentRequired = $false
    config = @{ 'included.client.audience' = 'society-api'; 'access.token.claim' = 'true'; 'id.token.claim' = 'false' }
} | ConvertTo-Json -Depth 8
$mappers = Invoke-RestMethod -Uri "$realmUrl/clients/$($client.id)/protocol-mappers/models" -Headers $headers
$existing = $mappers | Where-Object name -eq 'society-api-audience' | Select-Object -First 1
if ($existing) {
    Invoke-RestMethod -Method Put -Uri "$realmUrl/clients/$($client.id)/protocol-mappers/models/$($existing.id)" -Headers $headers -ContentType 'application/json' -Body $mapper | Out-Null
} else {
    Invoke-RestMethod -Method Post -Uri "$realmUrl/clients/$($client.id)/protocol-mappers/models" -Headers $headers -ContentType 'application/json' -Body $mapper | Out-Null
}
Write-Output 'Local provisioning client configured.'

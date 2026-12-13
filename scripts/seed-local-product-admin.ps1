$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$envFile = Join-Path $repoRoot '.env'
if (-not (Test-Path -LiteralPath $envFile)) {
    throw 'Copy .env.example to .env and set local Keycloak passwords before running this script.'
}

$settings = @{}
foreach ($line in Get-Content -LiteralPath $envFile) {
    if ($line -match '^\s*([A-Z0-9_]+)=(.*)\s*$') { $settings[$Matches[1]] = $Matches[2] }
}
foreach ($key in @('KEYCLOAK_ADMIN_USERNAME', 'KEYCLOAK_ADMIN_PASSWORD', 'KEYCLOAK_DEV_PRODUCT_ADMIN_PASSWORD')) {
    if (-not $settings.ContainsKey($key) -or [string]::IsNullOrWhiteSpace($settings[$key])) { throw "Missing $key in .env." }
}

$token = Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/realms/master/protocol/openid-connect/token' `
    -ContentType 'application/x-www-form-urlencoded' -Body @{
        client_id = 'admin-cli'
        username = $settings['KEYCLOAK_ADMIN_USERNAME']
        password = $settings['KEYCLOAK_ADMIN_PASSWORD']
        grant_type = 'password'
    }
$headers = @{ Authorization = "Bearer $($token.access_token)" }
$users = Invoke-RestMethod -Method Get -Uri 'http://localhost:8080/admin/realms/society-local/users?username=product-admin&exact=true' -Headers $headers
if ($users.Count -ne 1) { throw "Expected one product-admin user in realm society-local, found $($users.Count)." }

$credential = @{
    type = 'password'
    value = $settings['KEYCLOAK_DEV_PRODUCT_ADMIN_PASSWORD']
    temporary = $true
} | ConvertTo-Json
Invoke-RestMethod -Method Put `
    -Uri "http://localhost:8080/admin/realms/society-local/users/$($users[0].id)/reset-password" `
    -Headers $headers -ContentType 'application/json' -Body $credential | Out-Null

Write-Output 'Local Product Admin password is set as a temporary Keycloak credential.'
Write-Output 'In the Tenant Management API terminal, set this subject before starting the API:'
Write-Output "`$env:Bootstrap__ProductAdminSubject = '$($users[0].id)'"

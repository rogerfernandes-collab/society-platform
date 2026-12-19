$ErrorActionPreference='Stop'
if (-not $env:RECEIPT_WORKER_CLIENT_SECRET) { throw 'Set RECEIPT_WORKER_CLIENT_SECRET to a strong local secret first.' }
$settings=@{}
foreach ($line in Get-Content -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) '.env')) {
    if ($line -match '^\s*([A-Z0-9_]+)=(.*)\s*$') { $settings[$Matches[1]]=$Matches[2] }
}
$token=Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/realms/master/protocol/openid-connect/token' -ContentType 'application/x-www-form-urlencoded' -Body @{
    client_id='admin-cli'; username=$settings['KEYCLOAK_ADMIN_USERNAME']; password=$settings['KEYCLOAK_ADMIN_PASSWORD']; grant_type='password'
}
$headers=@{ Authorization="Bearer $($token.access_token)" }
$realm='http://localhost:8080/admin/realms/society-local'
$id='society-receipt-worker'
$body=@{clientId=$id;enabled=$true;protocol='openid-connect';publicClient=$false;secret=$env:RECEIPT_WORKER_CLIENT_SECRET;
    serviceAccountsEnabled=$true;standardFlowEnabled=$false;directAccessGrantsEnabled=$false} | ConvertTo-Json
$client=Invoke-RestMethod -Uri "$realm/clients?clientId=$id" -Headers $headers | Select-Object -First 1
if ($client) { Invoke-RestMethod -Method Put -Uri "$realm/clients/$($client.id)" -Headers $headers -ContentType 'application/json' -Body $body | Out-Null }
else {
    Invoke-RestMethod -Method Post -Uri "$realm/clients" -Headers $headers -ContentType 'application/json' -Body $body | Out-Null
    $client=Invoke-RestMethod -Uri "$realm/clients?clientId=$id" -Headers $headers | Select-Object -First 1
}
$mappers=Invoke-RestMethod -Uri "$realm/clients/$($client.id)/protocol-mappers/models" -Headers $headers
if (-not ($mappers | Where-Object name -eq 'society-api-audience')) {
    $mapper=@{name='society-api-audience';protocol='openid-connect';protocolMapper='oidc-audience-mapper';
        config=@{'included.custom.audience'='society-api';'access.token.claim'='true';'id.token.claim'='false'}} | ConvertTo-Json -Depth 6
    Invoke-RestMethod -Method Post -Uri "$realm/clients/$($client.id)/protocol-mappers/models" -Headers $headers -ContentType 'application/json' -Body $mapper | Out-Null
}
Write-Output 'Local receipt worker client configured.'

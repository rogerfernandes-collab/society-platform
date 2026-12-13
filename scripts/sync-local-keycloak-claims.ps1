$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$envFile = Join-Path $repoRoot '.env'
if (-not (Test-Path -LiteralPath $envFile)) { throw 'Copy .env.example to .env and set local Keycloak admin credentials first.' }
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

$subjectMapper = @{
    name = 'Subject (sub)'; protocol = 'openid-connect'; protocolMapper = 'oidc-sub-mapper'; consentRequired = $false
    config = @{ 'access.token.claim' = 'true'; 'introspection.token.claim' = 'true'; 'lightweight.claim' = 'false' }
}
$identityMappers = @(
    @{ name = 'preferred_username'; protocol = 'openid-connect'; protocolMapper = 'oidc-usermodel-property-mapper'; consentRequired = $false; config = @{ 'user.attribute' = 'username'; 'claim.name' = 'preferred_username'; 'jsonType.label' = 'String'; 'access.token.claim' = 'true'; 'id.token.claim' = 'true' } },
    @{ name = 'email'; protocol = 'openid-connect'; protocolMapper = 'oidc-usermodel-property-mapper'; consentRequired = $false; config = @{ 'user.attribute' = 'email'; 'claim.name' = 'email'; 'jsonType.label' = 'String'; 'access.token.claim' = 'true'; 'id.token.claim' = 'true' } },
    @{ name = 'email_verified'; protocol = 'openid-connect'; protocolMapper = 'oidc-usermodel-property-mapper'; consentRequired = $false; config = @{ 'user.attribute' = 'emailVerified'; 'claim.name' = 'email_verified'; 'jsonType.label' = 'boolean'; 'access.token.claim' = 'true'; 'id.token.claim' = 'true' } }
)
$desiredScopes = @(
    @{ name = 'basic'; description = 'Standard subject claim required to identify the authenticated user.'; mappers = @($subjectMapper) },
    @{ name = 'society-user-context'; description = "Provides the signed-in user's username and verified email to the application."; mappers = $identityMappers }
)

$client = (Invoke-RestMethod -Uri "$realmUrl/clients?clientId=society-web" -Headers $headers | Select-Object -First 1)
if (-not $client) { throw 'The society-web client was not found in realm society-local.' }
$allScopes = Invoke-RestMethod -Uri "$realmUrl/client-scopes" -Headers $headers
foreach ($desired in $desiredScopes) {
    $scope = $allScopes | Where-Object name -eq $desired.name | Select-Object -First 1
    if (-not $scope) {
        $body = @{ name = $desired.name; description = $desired.description; protocol = 'openid-connect'; attributes = @{ 'display.on.consent.screen' = 'false'; 'include.in.token.scope' = 'false' }; protocolMappers = $desired.mappers } | ConvertTo-Json -Depth 12
        Invoke-RestMethod -Method Post -Uri "$realmUrl/client-scopes" -Headers $headers -ContentType 'application/json' -Body $body | Out-Null
        $allScopes = Invoke-RestMethod -Uri "$realmUrl/client-scopes" -Headers $headers
        $scope = $allScopes | Where-Object name -eq $desired.name | Select-Object -First 1
    }

    $existingMappers = Invoke-RestMethod -Uri "$realmUrl/client-scopes/$($scope.id)/protocol-mappers/models" -Headers $headers
    foreach ($mapper in $desired.mappers) {
        $existing = $existingMappers | Where-Object name -eq $mapper.name | Select-Object -First 1
        $mapperJson = $mapper | ConvertTo-Json -Depth 8
        if ($existing) {
            Invoke-RestMethod -Method Put -Uri "$realmUrl/client-scopes/$($scope.id)/protocol-mappers/models/$($existing.id)" -Headers $headers -ContentType 'application/json' -Body $mapperJson | Out-Null
        } else {
            Invoke-RestMethod -Method Post -Uri "$realmUrl/client-scopes/$($scope.id)/protocol-mappers/models" -Headers $headers -ContentType 'application/json' -Body $mapperJson | Out-Null
        }
    }

    $attached = Invoke-RestMethod -Uri "$realmUrl/clients/$($client.id)/default-client-scopes" -Headers $headers
    if (-not ($attached | Where-Object id -eq $scope.id)) {
        Invoke-RestMethod -Method Put -Uri "$realmUrl/clients/$($client.id)/default-client-scopes/$($scope.id)" -Headers $headers | Out-Null
    }
}

Write-Output 'Keycloak access tokens now include the subject, username, and verified-email claims required by the local application.'
Write-Output 'Sign out of the SPA and sign in again to receive a new access token.'

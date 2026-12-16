$ErrorActionPreference = 'Stop'
$settings = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) '.env')) {
    if ($line -match '^\s*([A-Z0-9_]+)=(.*)\s*$') { $settings[$Matches[1]] = $Matches[2] }
}
$token = Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/realms/master/protocol/openid-connect/token' -ContentType 'application/x-www-form-urlencoded' -Body @{
    client_id='admin-cli'; username=$settings['KEYCLOAK_ADMIN_USERNAME']
    password=$settings['KEYCLOAK_ADMIN_PASSWORD']; grant_type='password'
}
$headers = @{ Authorization="Bearer $($token.access_token)" }
$realm = 'http://localhost:8080/admin/realms/society-local'
$clientId = 'society-identity-provisioner'
$body = @{ clientId=$clientId; enabled=$true; protocol='openid-connect'; publicClient=$false
    secret='local-identity-provisioner-only'; serviceAccountsEnabled=$true; standardFlowEnabled=$false
    directAccessGrantsEnabled=$false } | ConvertTo-Json
$client = Invoke-RestMethod -Uri "$realm/clients?clientId=$clientId" -Headers $headers | Select-Object -First 1
if ($client) { Invoke-RestMethod -Method Put -Uri "$realm/clients/$($client.id)" -Headers $headers -ContentType 'application/json' -Body $body | Out-Null }
else {
    Invoke-RestMethod -Method Post -Uri "$realm/clients" -Headers $headers -ContentType 'application/json' -Body $body | Out-Null
    $client = Invoke-RestMethod -Uri "$realm/clients?clientId=$clientId" -Headers $headers | Select-Object -First 1
}
$account = Invoke-RestMethod -Uri "$realm/clients/$($client.id)/service-account-user" -Headers $headers
$scopes = Invoke-RestMethod -Uri "$realm/client-scopes" -Headers $headers
$adminScope = foreach ($scope in $scopes) { if ($scope.name -eq 'kc-admin-api') { $scope; break } }
if (-not $adminScope) { throw 'Keycloak kc-admin-api client scope is required.' }
Invoke-RestMethod -Method Put -Uri "$realm/clients/$($client.id)/default-client-scopes/$($adminScope.id)" -Headers $headers | Out-Null
$mapperList = Invoke-RestMethod -Uri "$realm/clients/$($client.id)/protocol-mappers/models" -Headers $headers
$roleMapper = foreach ($mapper in $mapperList) { if ($mapper.name -eq 'realm-management-roles') { $mapper; break } }
if (-not $roleMapper) {
    $mapperBody = @{
        name='realm-management-roles'; protocol='openid-connect'; protocolMapper='oidc-usermodel-client-role-mapper'
        config=@{ 'usermodel.clientRoleMapping.clientId'='realm-management'; 'claim.name'='resource_access.realm-management.roles'
                  'jsonType.label'='String'; multivalued='true'; 'access.token.claim'='true' }
    } | ConvertTo-Json -Depth 8
    Invoke-RestMethod -Method Post -Uri "$realm/clients/$($client.id)/protocol-mappers/models" -Headers $headers -ContentType 'application/json' -Body $mapperBody | Out-Null
}
$management = Invoke-RestMethod -Uri "$realm/clients?clientId=realm-management" -Headers $headers | Select-Object -First 1
foreach ($roleName in @('manage-users','view-users','query-users')) {
    $role = Invoke-RestMethod -Uri "$realm/clients/$($management.id)/roles/$roleName" -Headers $headers
    $roleBody = ConvertTo-Json -InputObject @($role) -Depth 8
    Invoke-RestMethod -Method Post -Uri "$realm/users/$($account.id)/role-mappings/clients/$($management.id)" -Headers $headers -ContentType 'application/json' -Body $roleBody | Out-Null
}
Write-Output 'Local identity provisioning client configured.'

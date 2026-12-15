$ErrorActionPreference = 'Stop'
# Local Docker Compose only. Creates unique test identities and tenant data, then removes them.
$repoRoot = Split-Path -Parent $PSScriptRoot
$settings = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $repoRoot '.env')) {
    if ($line -match '^\s*([A-Z0-9_]+)=(.*)\s*$') { $settings[$Matches[1]] = $Matches[2] }
}
if (-not $settings['KEYCLOAK_ADMIN_USERNAME'] -or -not $settings['KEYCLOAK_ADMIN_PASSWORD']) {
    throw 'Local Keycloak admin credentials are required in .env.'
}
$suffix = [guid]::NewGuid().ToString('N')
$username = "phase1a-$suffix"
$clientId = "phase1a-$suffix"
$email = "$username@example.invalid"
$password = [guid]::NewGuid().ToString('N')
$secret = [guid]::NewGuid().ToString('N')
$realm = 'http://localhost:8080/admin/realms/society-local'
$tokenUrl = 'http://localhost:8080/realms/society-local/protocol/openid-connect/token'
$tenantId = $null
$subject = $null
$adminHeaders = $null

function Invoke-LocalSql([string] $database, [string] $sql) {
    $result = & docker exec society-platform-postgres psql -U society_dev_admin -d $database -v ON_ERROR_STOP=1 -At -c $sql
    if ($LASTEXITCODE -ne 0) { throw "Local SQL failed for $database." }
    return $result
}
function Assert-Forbidden([string] $uri, [hashtable] $headers) {
    try { Invoke-RestMethod -Uri $uri -Headers $headers | Out-Null }
    catch {
        if ([int]$_.Exception.Response.StatusCode -eq 403) { return }
        throw
    }
    throw "Expected access to be forbidden at $uri."
}
try {
    $adminToken = Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/realms/master/protocol/openid-connect/token' -ContentType 'application/x-www-form-urlencoded' -Body @{
        client_id = 'admin-cli'; username = $settings['KEYCLOAK_ADMIN_USERNAME']
        password = $settings['KEYCLOAK_ADMIN_PASSWORD']; grant_type = 'password'
    }
    $adminHeaders = @{ Authorization = "Bearer $($adminToken.access_token)" }
    $mappers = @(
        @{ name = 'subject'; protocol = 'openid-connect'; protocolMapper = 'oidc-sub-mapper'; config = @{ 'access.token.claim' = 'true'; 'introspection.token.claim' = 'true'; 'lightweight.claim' = 'false' } },
        @{ name = 'audience'; protocol = 'openid-connect'; protocolMapper = 'oidc-audience-mapper'; config = @{ 'included.client.audience' = 'society-api'; 'access.token.claim' = 'true' } },
        @{ name = 'email'; protocol = 'openid-connect'; protocolMapper = 'oidc-usermodel-property-mapper'; config = @{ 'user.attribute' = 'email'; 'claim.name' = 'email'; 'jsonType.label' = 'String'; 'access.token.claim' = 'true' } },
        @{ name = 'email_verified'; protocol = 'openid-connect'; protocolMapper = 'oidc-usermodel-property-mapper'; config = @{ 'user.attribute' = 'emailVerified'; 'claim.name' = 'email_verified'; 'jsonType.label' = 'boolean'; 'access.token.claim' = 'true' } }
    )
    $clientBody = @{ clientId = $clientId; enabled = $true; protocol = 'openid-connect'; publicClient = $false
        secret = $secret; standardFlowEnabled = $false; directAccessGrantsEnabled = $true; protocolMappers = $mappers
    } | ConvertTo-Json -Depth 12
    Invoke-RestMethod -Method Post -Uri "$realm/clients" -Headers $adminHeaders -ContentType 'application/json' -Body $clientBody | Out-Null
    $userBody = @{ username = $username; email = $email; emailVerified = $true; enabled = $true
        firstName = 'Phase'; lastName = 'Smoke'; credentials = @(@{ type = 'password'; value = $password; temporary = $false })
    } | ConvertTo-Json -Depth 8
    Invoke-RestMethod -Method Post -Uri "$realm/users" -Headers $adminHeaders -ContentType 'application/json' -Body $userBody | Out-Null
    $user = Invoke-RestMethod -Uri "$realm/users?username=$username&exact=true" -Headers $adminHeaders | Select-Object -First 1
    if (-not $user) { throw 'Temporary user was not found.' }
    $subject = $user.id
    Invoke-LocalSql 'society_control_plane' "INSERT INTO product_admin_assignments(identity_subject) VALUES ('$subject')" | Out-Null
    $token = Invoke-RestMethod -Method Post -Uri $tokenUrl -ContentType 'application/x-www-form-urlencoded' -Body @{
        client_id = $clientId; client_secret = $secret; grant_type = 'password'; username = $username; password = $password
    }
    $headers = @{ Authorization = "Bearer $($token.access_token)" }
    $identity = Invoke-RestMethod -Uri 'http://localhost:5110/api/v1/auth/me' -Headers $headers
    if ($identity.subject -ne $subject -or -not $identity.isProductAdmin) {
        throw "Temporary identity was not recognized as Product Admin. Subject matched: $($identity.subject -eq $subject)."
    }
    $tenant = Invoke-RestMethod -Method Post -Uri 'http://localhost:5110/api/v1/admin/tenants' -Headers $headers -ContentType 'application/json' -Body (
        @{ name = "Phase 1A smoke $suffix"; entityType = 'trust'; initialAdminEmail = $email } | ConvertTo-Json)
    $tenantId = $tenant.tenantId
    $deadline = (Get-Date).AddSeconds(90)
    do {
        Start-Sleep -Seconds 2
        $entry = (Invoke-RestMethod -Uri 'http://localhost:5110/api/v1/admin/tenants' -Headers $headers) | Where-Object tenantId -eq $tenantId
        if ($entry.provisioningState -eq 'failed') { throw 'Provisioning failed. Check the Tenant Management worker logs.' }
    } while ($entry.status -ne 'active' -and (Get-Date) -lt $deadline)
    if ($entry.status -ne 'active') { throw 'Provisioning did not complete in time.' }
    $profileUrl = "http://localhost:5100/api/v1/accounting/tenants/$tenantId/profile"
    Assert-Forbidden $profileUrl $headers
    Invoke-RestMethod -Method Post -Uri 'http://localhost:5110/api/v1/me/invitations/accept' -Headers $headers -ContentType 'application/json' -Body '{}' | Out-Null
    $profile = Invoke-RestMethod -Uri $profileUrl -Headers $headers
    if ($profile.displayName -ne "Phase 1A smoke $suffix") { throw 'The initial Accounting profile was not provisioned.' }
    $update = @{ displayName = "Updated $suffix"; entityType = 'trust'; addresses = @(); contacts = @()
        registrations = @(@{ registrationType = 'maharashtra-public-trust'; registrationNumber = 'SMOKE'; registeringAuthority = 'Local test'; registrationDate = '2025-01-01' })
    } | ConvertTo-Json -Depth 6
    Invoke-RestMethod -Method Put -Uri $profileUrl -Headers $headers -ContentType 'application/json' -Body $update | Out-Null
    $profile = Invoke-RestMethod -Uri $profileUrl -Headers $headers
    if ($profile.displayName -ne "Updated $suffix") { throw 'Profile update did not persist.' }
    $otherTenant = [guid]::NewGuid().ToString()
    $visible = & docker exec society-platform-postgres psql -U society_accounting -d society_accounting -qAt -v ON_ERROR_STOP=1 -c "BEGIN; SET LOCAL app.tenant_id='$otherTenant'; SELECT count(*) FROM tenant_profiles WHERE tenant_id='$tenantId'; COMMIT;"
    if ($LASTEXITCODE -ne 0 -or $visible -ne '0') { throw 'Accounting row security exposed another tenant profile.' }
    $serviceToken = Invoke-RestMethod -Method Post -Uri $tokenUrl -ContentType 'application/x-www-form-urlencoded' -Body @{
        client_id = 'society-provisioner'; client_secret = 'local-provisioner-only'; grant_type = 'client_credentials'
    }
    $serviceHeaders = @{ Authorization = "Bearer $($serviceToken.access_token)" }
    $provisionBody = @{ name = 'Retry must preserve the profile'; entityType = 'trust' } | ConvertTo-Json
    Invoke-RestMethod -Method Put -Uri "http://localhost:5100/internal/tenants/$tenantId/provision" -Headers $serviceHeaders -ContentType 'application/json' -Body $provisionBody | Out-Null
    $profile = Invoke-RestMethod -Uri $profileUrl -Headers $headers
    if ($profile.displayName -ne "Updated $suffix") { throw 'Provisioning retry overwrote the profile.' }
    Invoke-RestMethod -Method Post -Uri "http://localhost:5110/api/v1/admin/tenants/$tenantId/disable" -Headers $headers -ContentType 'application/json' -Body '{}' | Out-Null
    Assert-Forbidden $profileUrl $headers
    Invoke-RestMethod -Method Post -Uri "http://localhost:5110/api/v1/admin/tenants/$tenantId/reactivate" -Headers $headers -ContentType 'application/json' -Body '{}' | Out-Null
    Invoke-RestMethod -Uri $profileUrl -Headers $headers | Out-Null
    Write-Output 'Phase 1A smoke check passed.'
}
finally {
    if ($tenantId) {
        $id = ([guid]$tenantId).ToString()
        Invoke-LocalSql 'society_control_plane' "DELETE FROM provisioning_outbox WHERE tenant_id='$id'; DELETE FROM tenant_memberships WHERE tenant_id='$id'; DELETE FROM tenant_invitations WHERE tenant_id='$id'; DELETE FROM tenants WHERE tenant_id='$id';" | Out-Null
        Invoke-LocalSql 'society_accounting' "DELETE FROM tenant_registrations WHERE tenant_id='$id'; DELETE FROM tenant_contacts WHERE tenant_id='$id'; DELETE FROM tenant_addresses WHERE tenant_id='$id'; DELETE FROM tenant_profiles WHERE tenant_id='$id'; DELETE FROM accounting_tenants WHERE tenant_id='$id';" | Out-Null
    }
    if ($subject) { Invoke-LocalSql 'society_control_plane' "DELETE FROM product_admin_assignments WHERE identity_subject='$subject';" | Out-Null }
    if ($adminHeaders) {
        $freshToken = Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/realms/master/protocol/openid-connect/token' -ContentType 'application/x-www-form-urlencoded' -Body @{
            client_id = 'admin-cli'; username = $settings['KEYCLOAK_ADMIN_USERNAME']
            password = $settings['KEYCLOAK_ADMIN_PASSWORD']; grant_type = 'password'
        }
        $adminHeaders = @{ Authorization = "Bearer $($freshToken.access_token)" }
        $cleanupUser = Invoke-RestMethod -Uri "$realm/users?username=$username&exact=true" -Headers $adminHeaders | Select-Object -First 1
        if ($cleanupUser) { Invoke-RestMethod -Method Delete -Uri "$realm/users/$($cleanupUser.id)" -Headers $adminHeaders | Out-Null }
        $cleanupClient = Invoke-RestMethod -Uri "$realm/clients?clientId=$clientId" -Headers $adminHeaders | Select-Object -First 1
        if ($cleanupClient) { Invoke-RestMethod -Method Delete -Uri "$realm/clients/$($cleanupClient.id)" -Headers $adminHeaders | Out-Null }
    }
}

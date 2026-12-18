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
    Assert-Forbidden "http://localhost:5100/api/v1/accounting/tenants/$tenantId/settings" $headers
    Invoke-RestMethod -Method Post -Uri 'http://localhost:5110/api/v1/me/invitations/accept' -Headers $headers -ContentType 'application/json' -Body '{}' | Out-Null
    $profile = Invoke-RestMethod -Uri $profileUrl -Headers $headers
    if ($profile.displayName -ne "Phase 1A smoke $suffix") { throw 'The initial Accounting profile was not provisioned.' }
    $update = @{ displayName = "Updated $suffix"; entityType = 'trust'; addresses = @(); contacts = @()
        registrations = @(@{ registrationType = 'maharashtra-public-trust'; registrationNumber = 'SMOKE'; registeringAuthority = 'Local test'; registrationDate = '2025-01-01' })
    } | ConvertTo-Json -Depth 6
    Invoke-RestMethod -Method Put -Uri $profileUrl -Headers $headers -ContentType 'application/json' -Body $update | Out-Null
    $profile = Invoke-RestMethod -Uri $profileUrl -Headers $headers
    if ($profile.displayName -ne "Updated $suffix") { throw 'Profile update did not persist.' }
    $chartUrl = "http://localhost:5100/api/v1/accounting/tenants/$tenantId/chart"
    $chart = Invoke-RestMethod -Uri $chartUrl -Headers $headers
    if ($chart.accounts.Count -ne 32 -or -not ($chart.accounts | Where-Object code -eq '5910')) { throw 'Starter chart was not initialized.' }
    $bank = @{ code='1211'; name='Second bank'; classification='bank'; reportGroup='bank'
        isPostable=$true; isActive=$true; version=0 } | ConvertTo-Json
    $account = Invoke-RestMethod -Method Post -Uri "$chartUrl/accounts" -Headers $headers -ContentType 'application/json' -Body $bank
    Invoke-RestMethod -Method Put -Uri "$chartUrl/defaults/INCOME/settlement" -Headers $headers -ContentType 'application/json' -Body (@{ accountId=$account.accountId } | ConvertTo-Json) | Out-Null
    try {
        Invoke-RestMethod -Method Delete -Uri "$chartUrl/accounts/$($account.accountId)?version=$($account.version)" -Headers $headers | Out-Null
        throw 'A default account was unexpectedly deleted.'
    } catch { if ([int]$_.Exception.Response.StatusCode -ne 409) { throw } }
    Invoke-RestMethod -Method Put -Uri "$chartUrl/defaults/INCOME/settlement" -Headers $headers -ContentType 'application/json' -Body '{"accountId":null}' | Out-Null
    Invoke-RestMethod -Method Delete -Uri "$chartUrl/accounts/$($account.accountId)?version=$($account.version)" -Headers $headers | Out-Null
    $chart = Invoke-RestMethod -Uri $chartUrl -Headers $headers
    if (-not ($chart.accounts | Where-Object { $_.accountId -eq $account.accountId -and $_.isDeleted })) { throw 'Account soft deletion did not persist.' }
    $openingUrl = "http://localhost:5100/api/v1/accounting/tenants/$tenantId/opening-balances"
    $opening = Invoke-RestMethod -Uri $openingUrl -Headers $headers
    if ($opening.journal) { throw 'Unexpected opening journal.' }
    $cash = $chart.accounts | Where-Object code -eq '1110'
    $fund = $chart.accounts | Where-Object code -eq '3110'
    $invalidOpening = @{
        financialYearStart=$opening.financialYearStart; confirmZeroBalances=$false
        lines=@(@{ accountId=$cash.accountId; debit='100.25'; credit='0' },
                @{ accountId=$fund.accountId; debit='0'; credit='99' })
    } | ConvertTo-Json -Depth 5
    try {
        Invoke-RestMethod -Method Post -Uri $openingUrl -Headers $headers -ContentType 'application/json' -Body $invalidOpening | Out-Null
        throw 'An unbalanced opening journal unexpectedly posted.'
    } catch { if ([int]$_.Exception.Response.StatusCode -ne 400) { throw } }
    $openingBody = @{
        financialYearStart=$opening.financialYearStart; confirmZeroBalances=$false
        lines=@(@{ accountId=$cash.accountId; debit='100.25'; credit='0' },
                @{ accountId=$fund.accountId; debit='0'; credit='100.25' })
    } | ConvertTo-Json -Depth 5
    $journal = Invoke-RestMethod -Method Post -Uri $openingUrl -Headers $headers -ContentType 'application/json' -Body $openingBody
    if ($journal.lines.Count -ne 2 -or $journal.financialYearStart -ne $opening.financialYearStart) { throw 'Opening journal did not post.' }
    try {
        Invoke-RestMethod -Method Post -Uri $openingUrl -Headers $headers -ContentType 'application/json' -Body $openingBody | Out-Null
        throw 'Duplicate opening journal unexpectedly posted.'
    } catch { if ([int]$_.Exception.Response.StatusCode -ne 409) { throw } }
    try {
        Invoke-RestMethod -Method Delete -Uri "$chartUrl/accounts/$($cash.accountId)?version=$($cash.version)" -Headers $headers | Out-Null
        throw 'A journal-referenced account was unexpectedly deleted.'
    } catch { if ([int]$_.Exception.Response.StatusCode -ne 409) { throw } }
    $settingsUrl = "http://localhost:5100/api/v1/accounting/tenants/$tenantId/settings"
    $accountingSettings = Invoke-RestMethod -Uri $settingsUrl -Headers $headers
    if ($accountingSettings.financialYearStartMonth -ne 4 -or $accountingSettings.financialYearStartDay -ne 1 -or $accountingSettings.amountDecimalPlaces -ne 2) {
        throw 'Accounting settings defaults were not initialized.'
    }
    $settingsUpdate = @{
        financialYearStartMonth = 4; financialYearStartDay = 1; amountDecimalPlaces = 4
        commencedThisFinancialYear = $true; lockFinancialYear = $true; version = $accountingSettings.version
    }
    $savedSettings = Invoke-RestMethod -Method Put -Uri $settingsUrl -Headers $headers -ContentType 'application/json' -Body ($settingsUpdate | ConvertTo-Json)
    if (-not $savedSettings.financialYearLocked -or $savedSettings.amountDecimalPlaces -ne 4) { throw 'Accounting settings did not save.' }
    try {
        Invoke-RestMethod -Method Put -Uri $settingsUrl -Headers $headers -ContentType 'application/json' -Body ($settingsUpdate | ConvertTo-Json) | Out-Null
        throw 'A stale settings version unexpectedly saved.'
    }
    catch {
        if ([int]$_.Exception.Response.StatusCode -ne 409) { throw }
    }
    $settingsUpdate.version = $savedSettings.version
    $settingsUpdate.financialYearStartMonth = 1
    try {
        Invoke-RestMethod -Method Put -Uri $settingsUrl -Headers $headers -ContentType 'application/json' -Body ($settingsUpdate | ConvertTo-Json) | Out-Null
        throw 'Locked financial-year dates unexpectedly changed.'
    }
    catch {
        if ([int]$_.Exception.Response.StatusCode -ne 409) { throw }
    }
    # Verify queued regular-user provisioning and the first-login password change.
    $regularEmail = "regular-$suffix@example.invalid"
    $temporaryPassword = "Aa1!$([guid]::NewGuid().ToString('N'))"
    $newPassword = "Bb2!$([guid]::NewGuid().ToString('N'))"
    $inviteBody = @{ email=$regularEmail; firstName='Smoke'; lastName='Regular'
        initialPassword=$temporaryPassword; accessLevel='read-only'; isTenantAdmin=$false } | ConvertTo-Json
    $invitation = Invoke-RestMethod -Method Post -Uri "http://localhost:5110/api/v1/tenants/$tenantId/invitations" -Headers $headers -ContentType 'application/json' -Body $inviteBody
    $deadline = (Get-Date).AddSeconds(90)
    do {
        Start-Sleep -Seconds 2
        $row = (Invoke-RestMethod -Uri "http://localhost:5110/api/v1/tenants/$tenantId/invitations" -Headers $headers) |
            Where-Object invitationId -eq $invitation.invitationId
        if ($row.identityProvisioningStatus -eq 'failed') { throw 'Regular identity provisioning failed.' }
    } while ($row.identityProvisioningStatus -ne 'ready-new' -and (Get-Date) -lt $deadline)
    if ($row.identityProvisioningStatus -ne 'ready-new') { throw 'Regular identity provisioning timed out.' }
    $regularUser = Invoke-RestMethod -Uri "$realm/users?email=$regularEmail&exact=true" -Headers $adminHeaders | Select-Object -First 1
    if (-not $regularUser -or 'UPDATE_PASSWORD' -notin $regularUser.requiredActions) { throw 'Temporary password action missing.' }
    $verifier = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48)).TrimEnd('=').Replace('+','-').Replace('/','_')
    $challenge = [Convert]::ToBase64String([Security.Cryptography.SHA256]::HashData([Text.Encoding]::ASCII.GetBytes($verifier))).TrimEnd('=').Replace('+','-').Replace('/','_')
    $redirect = 'http://localhost:4200/onboarding'
    $authUrl = "http://localhost:8080/realms/society-local/protocol/openid-connect/auth?client_id=society-web&response_type=code&scope=openid&redirect_uri=$([uri]::EscapeDataString($redirect))&code_challenge=$challenge&code_challenge_method=S256"
    $page = Invoke-WebRequest -Uri $authUrl -SessionVariable kcSession
    $form = [regex]::Match($page.Content, '<form[^>]*action="([^"]+)"[^>]*>')
    if (-not $form.Success) { throw 'Keycloak login form was not found.' }
    $action = [Net.WebUtility]::HtmlDecode($form.Groups[1].Value)
    # Browsers permit Secure cookies on localhost. PowerShell's cookie container does not.
    $cookies = ($kcSession.Cookies.GetAllCookies() | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join '; '
    $page = Invoke-WebRequest -Uri $action -Method Post -WebSession $kcSession -Headers @{ Cookie=$cookies } -Body @{ username=$regularEmail; password=$temporaryPassword }
    $form = [regex]::Match($page.Content, '<form[^>]*action="([^"]+)"[^>]*>')
    if (-not $form.Success -or $page.Content -notmatch 'password-new') { throw 'Keycloak did not request a password change.' }
    $action = [Net.WebUtility]::HtmlDecode($form.Groups[1].Value)
    $cookies = ($kcSession.Cookies.GetAllCookies() | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join '; '
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $handler.UseCookies = $false
    $client = [Net.Http.HttpClient]::new($handler)
    try {
        $client.DefaultRequestHeaders.Add('Cookie', $cookies)
        $formData = [Collections.Generic.Dictionary[string,string]]::new()
        $formData.Add('password-new', $newPassword)
        $formData.Add('password-confirm', $newPassword)
        $content = [Net.Http.FormUrlEncodedContent]::new($formData)
        $response = $client.PostAsync($action, $content).GetAwaiter().GetResult()
        if ([int]$response.StatusCode -notin @(302,303)) { throw 'Keycloak password change did not redirect.' }
        $location = $response.Headers.Location
    } finally { $client.Dispose(); $handler.Dispose() }
    $code = [System.Web.HttpUtility]::ParseQueryString($location.Query)['code']
    if (-not $code) { throw 'Keycloak authorization code missing.' }
    $regularToken = Invoke-RestMethod -Method Post -Uri $tokenUrl -ContentType 'application/x-www-form-urlencoded' -Body @{
        client_id='society-web'; grant_type='authorization_code'; code=$code; redirect_uri=$redirect; code_verifier=$verifier
    }
    $regularHeaders = @{ Authorization="Bearer $($regularToken.access_token)" }
    $accepted = Invoke-RestMethod -Method Post -Uri 'http://localhost:5110/api/v1/me/invitations/accept' -Headers $regularHeaders -ContentType 'application/json' -Body '{}'
    if ($tenantId -notin $accepted.acceptedTenantIds) { throw 'Provisioned user could not accept the invitation.' }
    $access = Invoke-RestMethod -Uri "http://localhost:5110/api/v1/me/tenants/$tenantId/access" -Headers $regularHeaders
    if ($access.isTenantAdmin -or $access.accessLevel -ne 'read-only') { throw 'Regular user received incorrect access.' }
    $otherTenant = [guid]::NewGuid().ToString()
    $visible = & docker exec society-platform-postgres psql -U society_accounting -d society_accounting -qAt -v ON_ERROR_STOP=1 -c "BEGIN; SET LOCAL app.tenant_id='$otherTenant'; SELECT count(*) FROM tenant_accounting_settings WHERE tenant_id='$tenantId'; COMMIT;"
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
    Assert-Forbidden "http://localhost:5100/api/v1/accounting/tenants/$tenantId/settings" $headers
    Invoke-RestMethod -Method Post -Uri "http://localhost:5110/api/v1/admin/tenants/$tenantId/reactivate" -Headers $headers -ContentType 'application/json' -Body '{}' | Out-Null
    Invoke-RestMethod -Uri $profileUrl -Headers $headers | Out-Null
    Write-Output 'Phase 1A smoke check passed.'
}
finally {
    if ($tenantId) {
        $id = ([guid]$tenantId).ToString()
        Invoke-LocalSql 'society_control_plane' "DELETE FROM identity_provisioning_outbox WHERE tenant_id='$id'; DELETE FROM provisioning_outbox WHERE tenant_id='$id'; DELETE FROM tenant_memberships WHERE tenant_id='$id'; DELETE FROM tenant_invitations WHERE tenant_id='$id'; DELETE FROM tenants WHERE tenant_id='$id';" | Out-Null
        Invoke-LocalSql 'society_accounting' "DELETE FROM journal_lines WHERE tenant_id='$id'; DELETE FROM journal_entries WHERE tenant_id='$id'; DELETE FROM tenant_transaction_account_defaults WHERE tenant_id='$id'; DELETE FROM ledger_accounts WHERE tenant_id='$id'; DELETE FROM tenant_chart_state WHERE tenant_id='$id'; DELETE FROM tenant_accounting_settings WHERE tenant_id='$id'; DELETE FROM tenant_registrations WHERE tenant_id='$id'; DELETE FROM tenant_contacts WHERE tenant_id='$id'; DELETE FROM tenant_addresses WHERE tenant_id='$id'; DELETE FROM tenant_profiles WHERE tenant_id='$id'; DELETE FROM accounting_tenants WHERE tenant_id='$id';" | Out-Null
    }
    if ($subject) { Invoke-LocalSql 'society_control_plane' "DELETE FROM product_admin_assignments WHERE identity_subject='$subject';" | Out-Null }
    if ($adminHeaders) {
        $freshToken = Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/realms/master/protocol/openid-connect/token' -ContentType 'application/x-www-form-urlencoded' -Body @{
            client_id = 'admin-cli'; username = $settings['KEYCLOAK_ADMIN_USERNAME']
            password = $settings['KEYCLOAK_ADMIN_PASSWORD']; grant_type = 'password'
        }
        $adminHeaders = @{ Authorization = "Bearer $($freshToken.access_token)" }
        $cleanupRegular = Invoke-RestMethod -Uri "$realm/users?email=regular-$suffix@example.invalid&exact=true" -Headers $adminHeaders | Select-Object -First 1
        if ($cleanupRegular) { Invoke-RestMethod -Method Delete -Uri "$realm/users/$($cleanupRegular.id)" -Headers $adminHeaders | Out-Null }
        $cleanupUser = Invoke-RestMethod -Uri "$realm/users?username=$username&exact=true" -Headers $adminHeaders | Select-Object -First 1
        if ($cleanupUser) { Invoke-RestMethod -Method Delete -Uri "$realm/users/$($cleanupUser.id)" -Headers $adminHeaders | Out-Null }
        $cleanupClient = Invoke-RestMethod -Uri "$realm/clients?clientId=$clientId" -Headers $adminHeaders | Select-Object -First 1
        if ($cleanupClient) { Invoke-RestMethod -Method Delete -Uri "$realm/clients/$($cleanupClient.id)" -Headers $adminHeaders | Out-Null }
    }
}

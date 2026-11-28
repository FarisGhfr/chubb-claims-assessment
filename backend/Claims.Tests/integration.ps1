$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $env:LOCALAPPDATA 'ChubbAssessment\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
& $dotnet build ChubbClaims.slnx -c Release -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed; no test database was created.' }
$dbName = 'ChubbClaimsTest_' + [Guid]::NewGuid().ToString('N').Substring(0, 12)
$existing = sqlcmd -S localhost -E -C -h -1 -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.databases WHERE name = N'$dbName'"
if (($existing | Out-String).Trim() -ne '0') { throw 'Integration test database already exists; refusing to overwrite it.' }
$createdDatabase = $false
$process = $null
try {
sqlcmd -S localhost -E -C -b -Q "CREATE DATABASE [$dbName]"
if ($LASTEXITCODE -ne 0) { throw 'Database creation failed.' }
$createdDatabase = $true
sqlcmd -S localhost -E -C -b -d $dbName -i database/001_initial.sql | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Database setup failed.' }
# Recreate the previous constraint and an existing account to verify the upgrade is safe and repeatable.
sqlcmd -S localhost -E -C -b -d $dbName -Q "ALTER TABLE shared.Users DROP CONSTRAINT CK_UserRole; ALTER TABLE shared.Users ADD CONSTRAINT CK_UserRole CHECK ([Role] IN ('Officer','Claimant')); INSERT INTO shared.Users (Id,TenantId,Username,NormalizedUsername,PasswordHash,[Role],MustChangePassword,TokenVersion,IsActive) SELECT NEWID(),Id,'legacy-check','LEGACY-CHECK','unused','Claimant',1,0,1 FROM shared.Tenants WHERE [Schema]='my';" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Legacy migration fixture failed.' }
for ($migrationRun = 0; $migrationRun -lt 2; $migrationRun++) { sqlcmd -S localhost -E -C -b -d $dbName -i database/002_admin_role.sql | Out-Null; if ($LASTEXITCODE -ne 0) { throw 'Admin role migration failed.' } }
$legacy = sqlcmd -S localhost -E -C -h -1 -W -d $dbName -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM shared.Users WHERE NormalizedUsername='LEGACY-CHECK' AND [Role]='Claimant'"
if (($legacy | Out-String).Trim() -ne '1') { throw 'Admin role migration did not preserve the existing account.' }
Write-Output 'PASS Admin role migration preserves existing accounts and can be rerun'
$connection = "Server=localhost;Database=$dbName;Integrated Security=true;TrustServerCertificate=true"
$env:CLAIMS_SETUP_CONNECTION = $connection
$seed = & $dotnet run --no-build -c Release --project backend/Claims.Setup
if ($LASTEXITCODE -ne 0) { throw 'Admin setup failed.' }
$malaysia = $seed | Where-Object { $_ -like 'Malaysia (*' }
$singapore = $seed | Where-Object { $_ -like 'Singapore (*' }
if ($malaysia -notmatch 'password: (.+)$') { throw 'Missing Malaysia setup account.' }; $myPassword = $Matches[1]
if ($singapore -notmatch 'password: (.+)$') { throw 'Missing Singapore setup account.' }; $sgPassword = $Matches[1]
$env:ConnectionStrings__Claims = $connection
$env:Jwt__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5099'
$log = Join-Path $env:TEMP 'chubb-assessment-integration.log'
$err = Join-Path $env:TEMP 'chubb-assessment-integration-error.log'
$process = Start-Process -FilePath $dotnet -ArgumentList @('run','--no-build','-c','Release','--no-launch-profile','--project','backend/Claims.Api') -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -RedirectStandardError $err
function Call-Api([string]$path, [string]$method = 'GET', $body = $null, [string]$token = '') {
    $headers = @{}; if ($token) { $headers.Authorization = "Bearer $token" }
    $params = @{ Uri = "http://127.0.0.1:5099$path"; Method = $method; Headers = $headers; SkipHttpErrorCheck = $true }
    if ($null -ne $body) { $params.ContentType = 'application/json'; $params.Body = ConvertTo-Json $body -Depth 8 -Compress }
    $response = Invoke-WebRequest @params
    $parsed = $null; if ($response.Content) { try { $parsed = $response.Content | ConvertFrom-Json } catch {} }
    return @{ Status = [int]$response.StatusCode; Data = $parsed }
}
function Expect($response, [int]$status, [string]$description) { if ($response.Status -ne $status) { throw "$description expected HTTP $status, got $($response.Status)." }; Write-Output "PASS $description" }
    $ready = $false
    for ($i = 0; $i -lt 30; $i++) { try { if ((Call-Api '/health').Status -eq 200) { $ready = $true; break } } catch {}; Start-Sleep -Milliseconds 300 }
    if (-not $ready) { throw 'API failed to start; check temporary log files.' }
    Expect (Call-Api '/api/claims') 401 'Unauthenticated claim access blocked'
    Expect (Call-Api '/api/officers') 401 'Unauthenticated officer access blocked'
    $admin = Call-Api '/api/auth/login' 'POST' @{country='my';username='admin';password=$myPassword}; Expect $admin 200 'Malaysia admin sign-in'
    $denied = Call-Api '/api/claims' 'GET' $null $admin.Data.accessToken; Expect $denied 401 'First-login restriction'
    $changed = Call-Api '/api/auth/change-password' 'POST' @{currentPassword=$myPassword;newPassword='Demonstration-Admin-Password-987!'} $admin.Data.accessToken; Expect $changed 204 'Mandatory admin password change'
    $old = Call-Api '/api/claims' 'GET' $null $admin.Data.accessToken; Expect $old 401 'Old token revoked after password change'
    $admin = Call-Api '/api/auth/login' 'POST' @{country='my';username='admin';password='Demonstration-Admin-Password-987!'}; Expect $admin 200 'Admin signs in after password change'
    $officer = Call-Api '/api/officers' 'POST' @{username='officer'} $admin.Data.accessToken; Expect $officer 200 'Admin creates officer'
    $created = Call-Api '/api/claimants' 'POST' @{username='claimant-test';name='Test Claimant'} $admin.Data.accessToken; Expect $created 200 'Admin creates claimant'
    $my = Call-Api '/api/auth/login' 'POST' @{country='my';username='officer';password=$officer.Data.temporaryPassword}; Expect $my 200 'Officer first sign-in'
    Expect (Call-Api '/api/auth/change-password' 'POST' @{currentPassword=$officer.Data.temporaryPassword;newPassword='Demonstration-Password-Change-987!'} $my.Data.accessToken) 204 'Officer password change'
    $my = Call-Api '/api/auth/login' 'POST' @{country='my';username='officer';password='Demonstration-Password-Change-987!'}; Expect $my 200 'Officer signs in after password change'
    Expect (Call-Api '/api/claimants' 'POST' @{username='forbidden';name='Forbidden'} $my.Data.accessToken) 403 'Officer cannot create claimants'
    Expect (Call-Api '/api/claimants' 'GET' $null $my.Data.accessToken) 403 'Officer cannot list claimants'
    Expect (Call-Api '/api/officers' 'POST' @{username='forbidden'} $my.Data.accessToken) 403 'Officer cannot create officers'
    Expect (Call-Api '/api/claims' 'GET' $null $admin.Data.accessToken) 403 'Admin cannot access officer claim workload'
    $claimant = Call-Api '/api/auth/login' 'POST' @{country='my';username='claimant-test';password=$created.Data.temporaryPassword}; Expect $claimant 200 'Claimant first sign-in'
    $changed = Call-Api '/api/auth/change-password' 'POST' @{currentPassword=$created.Data.temporaryPassword;newPassword='Claimant-Password-Change-456!'} $claimant.Data.accessToken; Expect $changed 204 'Claimant password change'
    $claimant = Call-Api '/api/auth/login' 'POST' @{country='my';username='claimant-test';password='Claimant-Password-Change-456!'}
    $body = @{type=0;policyNumber='TEST-001';incidentDate='2026-01-01';description='Test incident';estimatedLoss=1000;currency='MYR';extensionData=@{phoneNumber='+60123456789';incidentLocation='Kuala Lumpur'}}
    $claim = Call-Api '/api/claims' 'POST' $body $claimant.Data.accessToken; Expect $claim 201 'Claim submission and assignment'
    foreach ($internalField in @('assignedOfficerId','decidedBy','version','claimantId')) { if ($internalField -in $claim.Data.PSObject.Properties.Name) { throw "Claimant submission response exposed $internalField." } }
    Write-Output 'PASS Claimant submission excludes internal fields'
    $forbidden = Call-Api '/api/claimants' 'POST' @{username='not-allowed';name='Not Allowed'} $claimant.Data.accessToken; Expect $forbidden 403 'Claimant cannot create accounts'
    Expect (Call-Api '/api/claims/summary' 'GET' $null $claimant.Data.accessToken) 403 'Claimant cannot view officer summary'
    Expect (Call-Api '/api/officers' 'GET' $null $claimant.Data.accessToken) 403 'Claimant cannot list officers'
    Stop-Process -Id $process.Id; $process.WaitForExit()
    $process = Start-Process -FilePath $dotnet -ArgumentList @('run','--no-build','-c','Release','--no-launch-profile','--project','backend/Claims.Api') -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -RedirectStandardError $err
    $ready = $false; for ($i = 0; $i -lt 30; $i++) { try { if ((Call-Api '/health').Status -eq 200) { $ready = $true; break } } catch {}; Start-Sleep -Milliseconds 300 }; if (-not $ready) { throw 'API failed to restart.' }
    $sgAdmin = Call-Api '/api/auth/login' 'POST' @{country='sg';username='admin';password=$sgPassword}; Expect $sgAdmin 200 'Singapore admin sign-in'
    $changed = Call-Api '/api/auth/change-password' 'POST' @{currentPassword=$sgPassword;newPassword='Singapore-Admin-Password-789!'} $sgAdmin.Data.accessToken; Expect $changed 204 'Singapore admin password change'
    $sgAdmin = Call-Api '/api/auth/login' 'POST' @{country='sg';username='admin';password='Singapore-Admin-Password-789!'}
    $sgOfficer = Call-Api '/api/officers' 'POST' @{username='officer'} $sgAdmin.Data.accessToken; Expect $sgOfficer 200 'Singapore admin creates officer'
    $sg = Call-Api '/api/auth/login' 'POST' @{country='sg';username='officer';password=$sgOfficer.Data.temporaryPassword}
    $changed = Call-Api '/api/auth/change-password' 'POST' @{currentPassword=$sgOfficer.Data.temporaryPassword;newPassword='Singapore-Password-Change-789!'} $sg.Data.accessToken; Expect $changed 204 'Singapore officer password change'
    $sg = Call-Api '/api/auth/login' 'POST' @{country='sg';username='officer';password='Singapore-Password-Change-789!'}
    $sgClaimants = Call-Api '/api/claimants' 'GET' $null $sgAdmin.Data.accessToken; Expect $sgClaimants 200 'Singapore admin lists claimants'
    if ($sgClaimants.Data.Count -ne 0) { throw 'Singapore admin saw another tenant claimant.' }
    $crossTenant = Call-Api "/api/claims/$($claim.Data.id)" 'GET' $null $sg.Data.accessToken; Expect $crossTenant 404 'Cross-tenant claim access blocked'
    Expect (Call-Api "/api/claims/$($claim.Data.id)/action" 'POST' @{action='review';version='AA=='} $sg.Data.accessToken) 404 'Cross-tenant claim update blocked'
    $officerDetail = Call-Api "/api/claims/$($claim.Data.id)" 'GET' $null $my.Data.accessToken; Expect $officerDetail 200 'Officer reads tenant claim'
    $version = $officerDetail.Data.claim.version
    $review = Call-Api "/api/claims/$($claim.Data.id)/action" 'POST' @{action='review';version=$version} $my.Data.accessToken; Expect $review 200 'Officer starts review'
    $stale = Call-Api "/api/claims/$($claim.Data.id)/action" 'POST' @{action='review';version=$version} $my.Data.accessToken; Expect $stale 409 'Stale claim update rejected'
    $decision = Call-Api "/api/claims/$($claim.Data.id)/action" 'POST' @{action='approve';version=$review.Data.version;amount=800;note='Approved'} $my.Data.accessToken; Expect $decision 200 'Officer approves claim'
    $summary = Call-Api '/api/claims/summary' 'GET' $null $my.Data.accessToken; Expect $summary 200 'Tenant workload summary'
    $visible = Call-Api "/api/claims/$($claim.Data.id)" 'GET' $null $claimant.Data.accessToken; Expect $visible 200 'Owner can view claim'
    foreach ($internalField in @('assignedOfficerId','decidedBy','version','claimantId')) { if ($internalField -in $visible.Data.claim.PSObject.Properties.Name) { throw "Claimant detail exposed $internalField." } }
    foreach ($event in $visible.Data.history) { if ('actorId' -in $event.PSObject.Properties.Name) { throw 'Claimant history exposed an internal actor.' } }
    Write-Output 'PASS Claimant detail and history exclude internal fields'
    $ownerList = Call-Api '/api/claims' 'GET' $null $claimant.Data.accessToken; Expect $ownerList 200 'Owner can list claims'
    foreach ($internalField in @('assignedOfficerId','decidedBy','version','claimantId')) { if ($internalField -in $ownerList.Data.items[0].PSObject.Properties.Name) { throw "Claimant list exposed $internalField." } }
    $httpResponse = Invoke-WebRequest -Uri 'http://127.0.0.1:5099/api/claims' -Headers @{Authorization="Bearer $($claimant.Data.accessToken)"} -SkipHttpErrorCheck
    if ($httpResponse.Headers['Cache-Control'] -notcontains 'no-store') { throw 'Claim response is cacheable.' }
    Write-Output 'PASS Claimant list excludes internal fields and is not cached'
    $parts = $claimant.Data.accessToken.Split('.')
    $parts[2] = $(if ($parts[2][0] -eq 'A') { 'B' } else { 'A' }) + $parts[2].Substring(1)
    Expect (Call-Api '/api/claims' 'GET' $null ($parts -join '.')) 401 'Modified token signature rejected'

    # Restart to reset the in-memory login rate-limit window before the ownership checks.
    Stop-Process -Id $process.Id; $process.WaitForExit()
    $process = Start-Process -FilePath $dotnet -ArgumentList @('run','--no-build','-c','Release','--no-launch-profile','--project','backend/Claims.Api') -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -RedirectStandardError $err
    $ready = $false
    for ($i = 0; $i -lt 30; $i++) { try { if ((Call-Api '/health').Status -eq 200) { $ready = $true; break } } catch {}; Start-Sleep -Milliseconds 300 }
    if (-not $ready) { throw 'API failed to restart.' }
    Expect (Call-Api '/api/auth/login' 'POST' @{country='sg';username='claimant-test';password='Claimant-Password-Change-456!'}) 401 'Login cannot cross tenant membership'
    Expect (Call-Api '/api/auth/login' 'POST' @{country='xx';username='officer';password='incorrect-password'}) 401 'Unknown tenant login rejected'
    $second = Call-Api '/api/claimants' 'POST' @{username='claimant-second';name='Second Claimant'} $admin.Data.accessToken; Expect $second 200 'Admin creates second claimant'
    $other = Call-Api '/api/auth/login' 'POST' @{country='my';username='claimant-second';password=$second.Data.temporaryPassword}; Expect $other 200 'Second claimant signs in'
    Expect (Call-Api '/api/auth/change-password' 'POST' @{currentPassword=$second.Data.temporaryPassword;newPassword='Second-Claimant-Password-456!'} $other.Data.accessToken) 204 'Second claimant changes password'
    $other = Call-Api '/api/auth/login' 'POST' @{country='my';username='claimant-second';password='Second-Claimant-Password-456!'}
    Expect (Call-Api "/api/claims/$($claim.Data.id)" 'GET' $null $other.Data.accessToken) 404 'Another claimant cannot read claim'
    $otherList = Call-Api '/api/claims' 'GET' $null $other.Data.accessToken; Expect $otherList 200 'Another claimant can list own claims'
    if ($otherList.Data.total -ne 0) { throw 'Claimant list included another user\u0027s data.' }
    Write-Output 'PASS Claimant list excludes data belonging to another user'
    Expect (Call-Api "/api/claims/$($claim.Data.id)/action" 'POST' @{action='review';version=$version} $other.Data.accessToken) 403 'Claimant cannot perform officer action'
    $limited = $false
    for ($attempt = 0; $attempt -lt 12; $attempt++) {
        $response = Call-Api '/api/auth/login' 'POST' @{country='my';username='not-a-user';password='incorrect-password'}
        if ($response.Status -eq 429) { $limited = $true; break }
        if ($response.Status -ne 401) { throw "Unexpected login response $($response.Status)." }
    }
    if (-not $limited) { throw 'Repeated logins were not rate limited.' }
    Write-Output 'PASS Repeated login attempts are rate limited'
    Stop-Process -Id $process.Id; $process.WaitForExit()
    $process = Start-Process -FilePath $dotnet -ArgumentList @('run','--no-build','-c','Release','--no-launch-profile','--project','backend/Claims.Api') -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -RedirectStandardError $err
    $ready = $false; for ($i = 0; $i -lt 30; $i++) { try { if ((Call-Api '/health').Status -eq 200) { $ready = $true; break } } catch {}; Start-Sleep -Milliseconds 300 }; if (-not $ready) { throw 'API failed to restart.' }
    Expect (Call-Api '/api/auth/change-password' 'POST' @{currentPassword='Demonstration-Password-Change-987!';newPassword='Officer-Settings-Password-321!'} $my.Data.accessToken) 204 'Officer changes password from settings'
    Expect (Call-Api '/api/claims/summary' 'GET' $null $my.Data.accessToken) 401 'Password change invalidates previous session'
    $myNew = Call-Api '/api/auth/login' 'POST' @{country='my';username='officer';password='Officer-Settings-Password-321!'}; Expect $myNew 200 'Officer signs in with settings password'
} finally {
    if ($null -ne $process -and -not $process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
    Remove-Item Env:CLAIMS_SETUP_CONNECTION, Env:ConnectionStrings__Claims, Env:Jwt__SigningKey -ErrorAction SilentlyContinue
    if ($createdDatabase) {
        if ($dbName -notmatch '^ChubbClaimsTest_[0-9a-f]{12}$') { throw 'Unexpected test database name; refusing cleanup.' }
        sqlcmd -S localhost -E -C -b -d master -Q "DROP DATABASE [$dbName]"
        if ($LASTEXITCODE -ne 0) { throw "Could not remove integration test database $dbName; remove it manually." }
        Write-Output "Removed integration test database $dbName."
    }
}

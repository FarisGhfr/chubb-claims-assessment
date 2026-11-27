$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $env:LOCALAPPDATA 'ChubbAssessment\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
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
$connection = "Server=localhost;Database=$dbName;Integrated Security=true;TrustServerCertificate=true"
$env:CLAIMS_SETUP_CONNECTION = $connection
$seed = & $dotnet run --no-build --project backend/Claims.Setup
if ($LASTEXITCODE -ne 0) { throw 'Officer setup failed.' }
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
$process = Start-Process -FilePath $dotnet -ArgumentList @('run','--no-build','--no-launch-profile','--project','backend/Claims.Api') -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -RedirectStandardError $err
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
    $my = Call-Api '/api/auth/login' 'POST' @{country='my';username='officer';password=$myPassword}; Expect $my 200 'Malaysia officer sign-in'
    $denied = Call-Api '/api/claims' 'GET' $null $my.Data.accessToken; Expect $denied 401 'First-login restriction'
    $changed = Call-Api '/api/auth/change-password' 'POST' @{currentPassword=$myPassword;newPassword='Demonstration-Password-Change-987!'} $my.Data.accessToken; Expect $changed 204 'Mandatory password change'
    $old = Call-Api '/api/claims' 'GET' $null $my.Data.accessToken; Expect $old 401 'Old token revoked after password change'
    $my = Call-Api '/api/auth/login' 'POST' @{country='my';username='officer';password='Demonstration-Password-Change-987!'}; Expect $my 200 'Officer signs in after password change'
    $created = Call-Api '/api/claimants' 'POST' @{username='claimant-test';name='Test Claimant'} $my.Data.accessToken; Expect $created 200 'Officer creates claimant'
    $claimant = Call-Api '/api/auth/login' 'POST' @{country='my';username='claimant-test';password=$created.Data.temporaryPassword}; Expect $claimant 200 'Claimant first sign-in'
    $changed = Call-Api '/api/auth/change-password' 'POST' @{currentPassword=$created.Data.temporaryPassword;newPassword='Claimant-Password-Change-456!'} $claimant.Data.accessToken; Expect $changed 204 'Claimant password change'
    $claimant = Call-Api '/api/auth/login' 'POST' @{country='my';username='claimant-test';password='Claimant-Password-Change-456!'}
    $body = @{type=0;policyNumber='TEST-001';incidentDate='2026-01-01';description='Test incident';estimatedLoss=1000;currency='MYR';extensionData=@{phoneNumber='+60123456789';incidentLocation='Kuala Lumpur'}}
    $claim = Call-Api '/api/claims' 'POST' $body $claimant.Data.accessToken; Expect $claim 201 'Claim submission and assignment'
    $sg = Call-Api '/api/auth/login' 'POST' @{country='sg';username='officer';password=$sgPassword}
    $changed = Call-Api '/api/auth/change-password' 'POST' @{currentPassword=$sgPassword;newPassword='Singapore-Password-Change-789!'} $sg.Data.accessToken; Expect $changed 204 'Singapore officer password change'
    $sg = Call-Api '/api/auth/login' 'POST' @{country='sg';username='officer';password='Singapore-Password-Change-789!'}
    $crossTenant = Call-Api "/api/claims/$($claim.Data.id)" 'GET' $null $sg.Data.accessToken; Expect $crossTenant 404 'Cross-tenant claim access blocked'
    $review = Call-Api "/api/claims/$($claim.Data.id)/action" 'POST' @{action='review';version=$claim.Data.version} $my.Data.accessToken; Expect $review 200 'Officer starts review'
    $stale = Call-Api "/api/claims/$($claim.Data.id)/action" 'POST' @{action='review';version=$claim.Data.version} $my.Data.accessToken; Expect $stale 409 'Stale claim update rejected'
    $decision = Call-Api "/api/claims/$($claim.Data.id)/action" 'POST' @{action='approve';version=$review.Data.version;amount=800;note='Approved'} $my.Data.accessToken; Expect $decision 200 'Officer approves claim'
    $summary = Call-Api '/api/claims/summary' 'GET' $null $my.Data.accessToken; Expect $summary 200 'Tenant workload summary'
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

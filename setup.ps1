# One-time reviewer setup for Windows, using SQL Server Windows Authentication.
[CmdletBinding()]
param(
    [string]$SqlServer = 'localhost',
    [string]$Database = 'ChubbClaims',
    [switch]$CheckOnly,
    [switch]$SeedAdmins
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$projectRoot = $PSScriptRoot

function Fail([string]$message) { throw $message }
function Find-Tool([string]$name) {
    $command = Get-Command $name -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
    return $null
}
function Sql([string]$databaseName, [string]$query) {
    $result = & $script:sqlcmd -S $SqlServer -E -C -b -d $databaseName -h -1 -W -Q $query
    if ($LASTEXITCODE -ne 0) { Fail "SQL Server query failed on '$databaseName'. Check the server and Windows permissions." }
    return ($result | Out-String).Trim()
}

if ($Database -notmatch '^[A-Za-z][A-Za-z0-9_]{0,60}$') { Fail 'Database must start with a letter and contain only letters, numbers, or underscores.' }
if ([string]::IsNullOrWhiteSpace($SqlServer) -or $SqlServer.Contains(';')) { Fail 'Specify a SQL Server instance name without connection-string options.' }
$dotnet = Find-Tool 'dotnet.exe'
if (-not $dotnet) {
    $localSdk = Join-Path $env:LOCALAPPDATA 'ChubbAssessment\dotnet\dotnet.exe'
    if (Test-Path -LiteralPath $localSdk) { $dotnet = $localSdk }
}
if (-not $dotnet) { Fail 'Missing .NET 10 SDK. Install it from https://dotnet.microsoft.com/download/dotnet/10.0 and rerun setup.' }
$sdks = & $dotnet --list-sdks
if ($LASTEXITCODE -ne 0 -or -not ($sdks | Where-Object { $_ -match '^10\.' })) { Fail 'A .NET 10 SDK is required. Install it and rerun setup.' }
Write-Host 'PASS .NET 10 SDK'
$node = Find-Tool 'node.exe'; $npm = Find-Tool 'npm.cmd'
if (-not $node -or -not $npm) { Fail 'Node.js and npm are required. Install a supported Node.js version and rerun setup.' }
$nodeText = (& $node --version).TrimStart('v')
try { $nodeVersion = [Version]$nodeText } catch { Fail 'Could not determine the installed Node.js version.' }
$nodeSupported = ($nodeVersion.Major -eq 22 -and $nodeVersion -ge [Version]'22.22.3') -or ($nodeVersion.Major -eq 24 -and $nodeVersion -ge [Version]'24.15.0') -or ($nodeVersion.Major -eq 26)
if (-not $nodeSupported) { Fail "Node.js $nodeText is not supported by this Angular version. Use Node 22.22.3+, 24.15.0+, or 26.x." }
& $npm --version | Out-Null
if ($LASTEXITCODE -ne 0) { Fail 'npm could not run.' }
Write-Host "PASS Node.js $nodeText and npm"
$script:sqlcmd = Find-Tool 'sqlcmd.exe'
if (-not $script:sqlcmd) { Fail 'sqlcmd is required. Install Microsoft SQL Server command-line tools and rerun setup.' }
$connectionCheck = Sql 'master' "SET NOCOUNT ON; SELECT 1;"
if ($connectionCheck -ne '1') { Fail 'Could not verify SQL Server connectivity.' }
Write-Host "PASS SQL Server Windows Authentication at $SqlServer"
$databaseExists = (Sql 'master' "SET NOCOUNT ON; SELECT CASE WHEN DB_ID(N'$Database') IS NULL THEN 0 ELSE 1 END;") -eq '1'
if ($databaseExists) {
    $schemaCheck = Sql $Database "SET NOCOUNT ON; SELECT CASE WHEN OBJECT_ID(N'shared.Users',N'U') IS NOT NULL AND COL_LENGTH(N'shared.Users',N'TokenVersion') IS NOT NULL AND OBJECT_ID(N'shared.Tenants',N'U') IS NOT NULL AND OBJECT_ID(N'shared.ClaimEventOutbox',N'U') IS NOT NULL AND OBJECT_ID(N'shared.ClaimNotifications',N'U') IS NOT NULL AND EXISTS(SELECT 1 FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID(N'shared.Users') AND name='CK_UserRole' AND is_disabled=0 AND definition LIKE '%Admin%') AND (SELECT COUNT(*) FROM sys.schemas WHERE name IN ('my','sg','kh','id','ph','th'))=6 AND (SELECT COUNT(*) FROM shared.Tenants WHERE [Schema] IN ('my','sg','kh','id','ph','th'))=6 AND (SELECT COUNT(*) FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE s.name IN ('my','sg','kh','id','ph','th') AND t.name IN ('Claims','Claimants','ClaimAudit'))=18 THEN 1 ELSE 0 END;"
    if ($schemaCheck -ne '1') { Fail "Database '$Database' exists but does not have the expected schema. Setup will not change it; review it or choose another database name." }
    Write-Host "PASS Existing compatible database '$Database' (will not be overwritten)"
} else { Write-Host "PASS Database '$Database' is available for fresh setup" }
$client = New-Object System.Net.Sockets.TcpClient
try {
    $attempt = $client.BeginConnect('127.0.0.1', 9092, $null, $null)
    $kafkaReachable = $attempt.AsyncWaitHandle.WaitOne(1500, $false) -and $client.Connected
    $attempt.AsyncWaitHandle.Close()
} catch { $kafkaReachable = $false } finally { $client.Close() }
$kafkaHome = if ($env:KAFKA_HOME) { $env:KAFKA_HOME } else { Join-Path $env:LOCALAPPDATA 'ChubbAssessment\kafka_2.13-3.9.2' }
    $java = if ($env:JAVA_HOME) { Join-Path $env:JAVA_HOME 'bin\java.exe' } elseif (Test-Path 'C:\Program Files\Android\Android Studio\jbr\bin\java.exe') { 'C:\Program Files\Android\Android Studio\jbr\bin\java.exe' } else { Find-Tool 'java.exe' }
    if (-not (Test-Path -LiteralPath (Join-Path $kafkaHome 'config\kraft\server.properties')) -or -not (Get-ChildItem -Path (Join-Path $kafkaHome 'libs\kafka_*.jar') -ErrorAction SilentlyContinue | Select-Object -First 1)) { Fail 'Kafka files were not found. Install Kafka 3.9.2 and set KAFKA_HOME.' }
    if (-not $java -or -not (Test-Path -LiteralPath $java)) { Fail 'Java was not found. Install a compatible Java runtime and set JAVA_HOME.' }
    Write-Host 'PASS Kafka files and Java executable found (runtime compatibility not verified)'
if ($kafkaReachable) { Write-Host 'STATUS A process is listening on 127.0.0.1:9092 (broker identity not verified)' }
else { Write-Host 'STATUS Kafka is not running yet. Start it before using asynchronous notifications.' }
if ($CheckOnly) { Write-Host 'Prerequisite check complete. No database or accounts were changed.'; return }

$esbuildPath = Join-Path $projectRoot 'frontend\node_modules\@esbuild\win32-x64\esbuild.exe'
$runningEsbuild = @(Get-CimInstance Win32_Process -Filter "Name = 'esbuild.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and [string]::Equals($_.ExecutablePath, $esbuildPath, [StringComparison]::OrdinalIgnoreCase) })
if ($runningEsbuild.Count -gt 0) { Fail 'The frontend is still using this project''s esbuild.exe. Stop the Angular frontend in its terminal or launcher, then rerun setup. The database has not been changed.' }

Write-Host 'Restoring .NET dependencies...'
& $dotnet restore (Join-Path $projectRoot 'ChubbClaims.slnx')
if ($LASTEXITCODE -ne 0) { Fail '.NET restore failed; the database has not been changed.' }
Write-Host 'Installing frontend dependencies...'
Push-Location (Join-Path $projectRoot 'frontend')
try {
    & $npm ci
    if ($LASTEXITCODE -ne 0) { Fail 'npm install failed; the database has not been changed. If Windows reports a locked file, stop the frontend and rerun setup; also check antivirus or file permissions if the problem persists.' }
    & $npm run build
    if ($LASTEXITCODE -ne 0) { Fail 'Frontend build failed; the database has not been changed.' }
} finally { Pop-Location }
if ($databaseExists) {
    if (-not $SeedAdmins) { Write-Host "Existing database '$Database' was left unchanged. Existing admin passwords cannot be recovered by setup. Use -SeedAdmins to add missing admin accounts without resetting existing ones." }
} else {
    Write-Host "Creating new database '$Database'..."
    $null = Sql 'master' "CREATE DATABASE [$Database];"
    & $script:sqlcmd -S $SqlServer -E -C -b -d $Database -i (Join-Path $projectRoot 'database\001_initial.sql')
    if ($LASTEXITCODE -ne 0) { Fail "Database '$Database' was created but its schema setup failed. No existing database was overwritten; inspect it before retrying." }
}
if (-not $databaseExists -or $SeedAdmins) {
    $builder = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
    $builder['Data Source'] = $SqlServer; $builder['Initial Catalog'] = $Database; $builder['Integrated Security'] = $true; $builder['TrustServerCertificate'] = $true
    $previousConnection = $env:CLAIMS_SETUP_CONNECTION
    try {
        $env:CLAIMS_SETUP_CONNECTION = $builder.ConnectionString
        Write-Host 'Creating tenant admins. Save these one-time passwords securely; they will not be shown again:'
        & $dotnet run -c Release --project (Join-Path $projectRoot 'backend\Claims.Setup')
        if ($LASTEXITCODE -ne 0) { Fail 'Admin setup failed. Inspect the database before retrying; generated passwords cannot be recovered.' }
    } finally { $env:CLAIMS_SETUP_CONNECTION = $previousConnection }
}
Write-Host ''
Write-Host 'Setup complete. To run the application, open two PowerShell terminals in the project directory:'
$apiCommand = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\start-api.ps1 -SqlServer '$($SqlServer.Replace("'", "''"))' -Database '$Database'"
Write-Host "  API:      $apiCommand"
Write-Host '  Frontend: powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\start-ui.ps1'
Write-Host 'Open http://localhost:4200 after both terminals report that they are listening.'
Write-Host 'Keep the Kafka broker running in its own terminal.'

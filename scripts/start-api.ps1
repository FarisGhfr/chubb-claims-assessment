[CmdletBinding()]
param([string]$SqlServer = 'localhost', [string]$Database = 'ChubbClaims', [ValidateRange(1024,65535)][int]$Port = 5080, [switch]$EnableKafka)
$ErrorActionPreference = 'Stop'
if ($Database -notmatch '^[A-Za-z][A-Za-z0-9_]{0,60}$') { throw 'Invalid database name.' }
if ([string]::IsNullOrWhiteSpace($SqlServer) -or $SqlServer.Contains(';')) { throw 'Invalid SQL Server instance name.' }
$dotnetCommand = Get-Command dotnet.exe -ErrorAction SilentlyContinue | Select-Object -First 1
$dotnet = if ($dotnetCommand) { $dotnetCommand.Source } else { Join-Path $env:LOCALAPPDATA 'ChubbAssessment\dotnet\dotnet.exe' }
if (-not (Test-Path -LiteralPath $dotnet)) { throw 'The .NET 10 SDK was not found. Run setup first.' }
$builder = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
$builder['Data Source'] = $SqlServer; $builder['Initial Catalog'] = $Database; $builder['Integrated Security'] = $true; $builder['TrustServerCertificate'] = $true
$env:ConnectionStrings__Claims = $builder.ConnectionString
$keyBytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($keyBytes) } finally { $rng.Dispose() }
$env:Jwt__SigningKey = [Convert]::ToBase64String($keyBytes)
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = "http://localhost:$Port"
$env:Kafka__Enabled = if ($EnableKafka) { 'true' } else { 'false' }
$env:Kafka__BootstrapServers = '127.0.0.1:9092'
$project = Join-Path (Split-Path -Parent $PSScriptRoot) 'backend\Claims.Api'
Write-Host "Starting the local API on http://localhost:$Port. Keep this terminal open; stop with Ctrl+C."
& $dotnet run -c Release --no-launch-profile --project $project
if ($LASTEXITCODE -ne 0) { throw 'The API exited with an error.' }

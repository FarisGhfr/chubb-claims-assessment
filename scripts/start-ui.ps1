[CmdletBinding()]
param([ValidateRange(1024,65535)][int]$Port = 4200)
$ErrorActionPreference = 'Stop'
$npm = Get-Command npm.cmd -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $npm) { throw 'npm was not found. Run setup first.' }
$frontend = Join-Path (Split-Path -Parent $PSScriptRoot) 'frontend'
Push-Location $frontend
try {
    Write-Host "Starting the local frontend on http://localhost:$Port. Keep this terminal open; stop with Ctrl+C."
    & $npm.Source start -- --port $Port
    if ($LASTEXITCODE -ne 0) { throw 'The frontend exited with an error.' }
} finally { Pop-Location }

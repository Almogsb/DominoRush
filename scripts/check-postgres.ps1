# PX-28: run the database specs against a throwaway embedded PostgreSQL 16 cluster.
#
#   powershell -ExecutionPolicy Bypass -File scripts\check-postgres.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\check-postgres.ps1 -Filter REPO-11,DBR-03
#
# Dev-only. The cluster lives under %TEMP%, uses a free loopback port and is deleted at the end.
# This is the local/CI path that proves the Postgres adapter without a managed database.
[CmdletBinding()]
param(
    [string]$Root = '',
    [string[]]$Filter = @('REPO', 'DBR', 'LOAD-01')
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path

$node = Get-Command node -ErrorAction SilentlyContinue
if (-not $node) { Write-Host 'FAIL  Node.js is not installed.'; exit 1 }
if (-not (Test-Path -LiteralPath (Join-Path $Root 'tools\web\node_modules\embedded-postgres\package.json'))) {
    Write-Host 'FAIL  tools\web\node_modules is missing; run: npm ci --prefix tools\web'
    exit 1
}
if (-not (Test-Path -LiteralPath (Join-Path $Root 'tests\DominoRush.SpecRunner\bin\Release\net10.0\DominoRush.SpecRunner.dll'))) {
    Write-Host 'FAIL  The Release spec runner is missing; run scripts\offline-check.ps1 first.'
    exit 1
}

$dotnet = & (Join-Path $PSScriptRoot 'find-dotnet.ps1') -Root $Root
$env:DOMINORUSH_DOTNET = $dotnet
Push-Location $Root
try {
    & node (Join-Path $Root 'tools\web\postgres-specs.mjs') @Filter
    $code = $LASTEXITCODE
}
finally {
    Pop-Location
}

if ($code -ne 0) {
    Write-Host "FAIL  Postgres-backed specs: exit $code."
    exit 1
}
Write-Host 'PASS  Postgres-backed specs.'

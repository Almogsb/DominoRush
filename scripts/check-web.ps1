# PX-13: the client quality gate. ESLint catches real defects and enforces size/complexity budgets;
# TypeScript parses every module and type-checks the files that opt in with `// @ts-check`.
#
#   npm ci --prefix tools\web          # once, or after a lockfile change
#   powershell -ExecutionPolicy Bypass -File scripts\check-web.ps1
#
# This is deliberately separate from scripts\offline-check.ps1: the wrapper must run with no network
# and no node_modules, while this gate needs the installed dev toolchain.
[CmdletBinding()]
param(
    [string]$Root = '',
    [switch]$Install
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
$tools = Join-Path $Root 'tools\web'

$node = Get-Command node -ErrorAction SilentlyContinue
if (-not $node) {
    Write-Host 'FAIL  Node.js is not installed; PX-13 needs Node LTS and npm.'
    exit 1
}

$eslint = Join-Path $tools 'node_modules\eslint\bin\eslint.js'
$tsc = Join-Path $tools 'node_modules\typescript\bin\tsc'
if (-not (Test-Path -LiteralPath $eslint) -or -not (Test-Path -LiteralPath $tsc)) {
    if (-not $Install) {
        Write-Host 'FAIL  tools\web\node_modules is missing; run: npm ci --prefix tools\web'
        exit 1
    }
    & npm ci --prefix $tools
    if ($LASTEXITCODE -ne 0) { Write-Host 'FAIL  npm ci failed.'; exit 1 }
}

Push-Location $Root
try {
    Write-Host '=== ESLint (client defects and budgets)'
    & node $eslint --config (Join-Path $tools 'eslint.config.js') 'src/DominoRush.Server/wwwroot/js/**/*.js' 'src/DominoRush.Server/wwwroot/sw.js'
    $lint = $LASTEXITCODE

    Write-Host '=== TypeScript (syntax for all, checkJs for opted-in modules)'
    & node $tsc -p (Join-Path $tools 'tsconfig.json')
    $type = $LASTEXITCODE
}
finally {
    Pop-Location
}

if ($lint -ne 0 -or $type -ne 0) {
    Write-Host "FAIL  Web quality: eslint=$lint, tsc=$type."
    exit 1
}
Write-Host 'PASS  Web quality: ESLint and TypeScript are clean.'

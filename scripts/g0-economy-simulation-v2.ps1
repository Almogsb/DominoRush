# G0/v2 Tumble economy simulation: runs the deterministic v2 node tests and writes the seeded report.
#   powershell -ExecutionPolicy Bypass -File scripts\g0-economy-simulation-v2.ps1 [-Players 2000] [-Days 14] [-Seed 20261224] [-Report docs\g0\economy-simulation-report-v2.md] [-NoTests]
# Local and offline: Node runs tools\economy\tumble-sim-v2.mjs against config\g0\tumble-config.v2.json.
# The v1 report and simulator stay frozen as historical G0 artifacts (scripts\g0-economy-simulation.ps1).
# Exit code 0 only when the unit tests pass and every v2 acceptance check holds.
[CmdletBinding()]
param(
    [int]$Players = 2000,
    [int]$Days = 14,
    [long]$Seed = 20261224,
    [string]$Report = '',
    [switch]$NoTests
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
if (-not $Report) { $Report = Join-Path $Root 'docs\g0\economy-simulation-report-v2.md' }
if ($Players -lt 1 -or $Days -lt 1) { Write-Host 'FAIL  -Players and -Days must be at least 1.'; exit 2 }

$node = Get-Command node -ErrorAction SilentlyContinue
if (-not $node) { Write-Host 'FAIL  Node.js is not on PATH.'; exit 2 }

if (-not $NoTests) {
    & $node.Source --test (Join-Path $Root 'tools\economy\tumble-sim-v2.test.mjs')
    if ($LASTEXITCODE -ne 0) { Write-Host 'FAIL  the v2 simulator tests failed.'; exit $LASTEXITCODE }
}

$config = Join-Path $Root 'config\g0\tumble-config.v2.json'
$simulator = Join-Path $Root 'tools\economy\tumble-sim-v2.mjs'
$watch = [System.Diagnostics.Stopwatch]::StartNew()
& $node.Source $simulator --config $config --players $Players --days $Days --seed $Seed --report $Report --quiet
$code = $LASTEXITCODE
$watch.Stop()
Write-Host ('G0/v2 Tumble simulation finished in {0:N1} s with exit code {1}; report {2}' -f $watch.Elapsed.TotalSeconds, $code, $Report)
exit $code

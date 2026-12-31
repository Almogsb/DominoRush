# G0 Tumble economy simulation: runs the deterministic node tests and writes the seeded report.
#   powershell -ExecutionPolicy Bypass -File scripts\g0-economy-simulation.ps1 [-Players 2000] [-Days 14] [-Seed 20261224] [-Report docs\g0\economy-simulation-report.md] [-NoTests]
# Local and offline: Node runs the simulator in tools\economy against config\g0\tumble-config.v1.json.
# Exit code 0 only when the unit tests pass and every acceptance check holds.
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
if (-not $Report) { $Report = Join-Path $Root 'docs\g0\economy-simulation-report.md' }
if ($Players -lt 1 -or $Days -lt 1) { Write-Host 'FAIL  -Players and -Days must be at least 1.'; exit 2 }

$node = Get-Command node -ErrorAction SilentlyContinue
if (-not $node) { Write-Host 'FAIL  Node.js is not on PATH.'; exit 2 }

if (-not $NoTests) {
    & $node.Source --test (Join-Path $Root 'tools\economy\tumble-sim.test.mjs')
    if ($LASTEXITCODE -ne 0) { Write-Host 'FAIL  the simulator tests failed.'; exit $LASTEXITCODE }
}

$config = Join-Path $Root 'config\g0\tumble-config.v1.json'
$simulator = Join-Path $Root 'tools\economy\tumble-sim.mjs'
$watch = [System.Diagnostics.Stopwatch]::StartNew()
& $node.Source $simulator --config $config --players $Players --days $Days --seed $Seed --report $Report --quiet
$code = $LASTEXITCODE
$watch.Stop()
Write-Host ('G0 Tumble simulation finished in {0:N1} s with exit code {1}; report {2}' -f $watch.Elapsed.TotalSeconds, $code, $Report)
exit $code

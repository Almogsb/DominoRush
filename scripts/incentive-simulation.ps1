# Incentive simulation (spec 13.6, Phase 4 exit criterion): compares TOPPLE habits per 100 placed stones (1 x 100,
# 2 x 50, 4 x 25, 10 x 10 and spam of 1-4 stones) with the real PLACE draw, TOPPLE resolver and progression of the
# active installed config, and writes the result into docs\economy-report.md. Local and offline: it only runs the
# built spec runner assembly; nothing is downloaded or sent anywhere.
#   powershell -ExecutionPolicy Bypass -File scripts\incentive-simulation.ps1 [-Cycles 100000] [-Seed 1] [-Level 1] [-Report docs\economy-report.md] [-NoBuild]
#
# Every cycle is an independent seeded player, so a seed always gives the same numbers on any machine and thread
# count. The exit code is 0 only when the four acceptance criteria of spec 13.6 hold.
[CmdletBinding()]
param(
    [int]$Cycles = 100000,
    [long]$Seed = 1,
    [int]$Level = 0,
    [string]$Report = '',
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'offline-env.ps1')
if (-not $Report) { $Report = Join-Path $Root 'docs\economy-report.md' }
if ($Cycles -lt 1) { Write-Host 'FAIL  -Cycles must be at least 1.'; exit 2 }

$project = Join-Path $Root 'tests\DominoRush.SpecRunner\DominoRush.SpecRunner.csproj'
# A configuration of its own, so it builds while run-server.cmd (Release) and run-dev-server.cmd (Debug) hold their outputs.
$runner = Join-Path $Root 'tests\DominoRush.SpecRunner\bin\Simulation\net10.0\DominoRush.SpecRunner.dll'
if (-not $NoBuild) {
    & dotnet build $project -c Simulation --disable-build-servers -nodeReuse:false -v:minimal
    if ($LASTEXITCODE -ne 0) { Write-Host 'FAIL  the build failed.'; exit 2 }
}

if (-not (Test-Path -LiteralPath $runner)) { Write-Host "FAIL  $runner is missing; build without -NoBuild."; exit 2 }

# Every cycle allocates a player; the server garbage collector keeps the parallel run from stalling on one heap.
$env:DOTNET_gcServer = '1'
$arguments = @($runner, '--incentive', $Cycles, '--seed', $Seed, '--report', $Report, '--repo', $Root)
if ($Level -gt 0) { $arguments += @('--level', $Level) }
$watch = [System.Diagnostics.Stopwatch]::StartNew()
& dotnet @arguments
$code = $LASTEXITCODE
$watch.Stop()
Write-Host ('Incentive simulation finished in {0:N1} s with exit code {1}.' -f $watch.Elapsed.TotalSeconds, $code)
exit $code

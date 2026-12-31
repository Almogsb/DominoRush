# Verification check: dependency inventory -> clean -> restore -> offline build -> assets inventory
# -> spec runner -> URL/CDN/font scan. Exits non-zero if any stage fails.
#   powershell -ExecutionPolicy Bypass -File scripts\offline-check.ps1
# The restore stage needs network once (Microsoft.Data.Sqlite); after it, HTTP(S) is black-holed and the
# build/specs run without any package source.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$dotnet = & (Join-Path $PSScriptRoot 'find-dotnet.ps1') -Root $root
$env:PATH = (Split-Path -Parent $dotnet) + ';' + $env:PATH
$stages = New-Object System.Collections.Generic.List[object]

function Invoke-Stage([string]$Name, [string]$Display, [scriptblock]$Action) {
    Write-Host ''
    Write-Host "=== $Name"
    Write-Host "> $Display"
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $global:LASTEXITCODE = 0
    try {
        & $Action
        $code = $global:LASTEXITCODE
    }
    catch {
        Write-Host "Stage error: $($_.Exception.Message)"
        $code = 1
    }
    $stages.Add([pscustomobject]@{ Stage = $Name; ExitCode = $code; Seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1) })
}

Write-Host "Domino Rush verification check, repository $root"
Write-Host "SDK (global.json): $(& $dotnet --version)"
Write-Host 'Restore runs once with network; the build and specs then run with every proxy black-holed.'

Invoke-Stage 'Dependency inventory (static)' 'scripts\approval-inventory.ps1' {
    & (Join-Path $PSScriptRoot 'approval-inventory.ps1') -Root $root
}

# Source-derived facts, the contract pack and the layer graph need no build, so drift fails before the long stages (PX-01/PX-03/PX-04).
Invoke-Stage 'Architecture fitness' 'scripts\check-architecture.ps1' {
    & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-architecture.ps1') -Root $root
}

Invoke-Stage 'Documentation facts' 'scripts\generate-doc-facts.ps1 -Check -FailOnDrift + roadmap-sync -Check' {
    & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'generate-doc-facts.ps1') -Root $root -Check -FailOnDrift
    if ($LASTEXITCODE -eq 0) { & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'roadmap-sync.ps1') -Root $root -Check }
}

Invoke-Stage 'Contradiction check' 'scripts\check-contradictions.ps1' {
    & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-contradictions.ps1') -Root $root
}

Invoke-Stage 'API contract' 'scripts\check-api-contract.ps1' {
    & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-api-contract.ps1') -Root $root
}

Invoke-Stage 'Clean build outputs' 'remove bin and obj under src and tests' {
    Get-ChildItem -Path (Join-Path $root 'src'), (Join-Path $root 'tests') -Recurse -Directory -Force |
        Where-Object { $_.Name -in 'bin', 'obj' } |
        Sort-Object { $_.FullName.Length } -Descending |
        ForEach-Object { if (Test-Path $_.FullName) { Remove-Item -Recurse -Force $_.FullName } }
}

Invoke-Stage 'Restore packages (network)' 'dotnet restore DominoRush.slnx' {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    & $dotnet restore DominoRush.slnx
}

# From here on every HTTP(S) request is black-holed, so the build proves it uses only the restored cache.
. (Join-Path $PSScriptRoot 'offline-env.ps1')
Write-Host "Telemetry opt-out=$env:DOTNET_CLI_TELEMETRY_OPTOUT, workload update check disabled=$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE, HTTP(S)_PROXY=$env:HTTPS_PROXY (black hole), NO_PROXY=$env:NO_PROXY"

Invoke-Stage 'Offline restore check + build' 'dotnet build DominoRush.slnx -c Release --no-restore' {
    & $dotnet build DominoRush.slnx -c Release --no-restore --disable-build-servers -nodeReuse:false -v:minimal
}

Invoke-Stage 'Dependency inventory (restored assets)' 'scripts\approval-inventory.ps1 -AfterBuild' {
    & (Join-Path $PSScriptRoot 'approval-inventory.ps1') -Root $root -AfterBuild
}

Invoke-Stage 'Spec runner' 'dotnet tests\DominoRush.SpecRunner\bin\Release\net10.0\DominoRush.SpecRunner.dll' {
    & $dotnet (Join-Path $root 'tests\DominoRush.SpecRunner\bin\Release\net10.0\DominoRush.SpecRunner.dll') --repo $root
}

Invoke-Stage 'URL/CDN/font scan' 'scripts\scan-urls.ps1' {
    & (Join-Path $PSScriptRoot 'scan-urls.ps1') -Root $root
}

Write-Host ''
Write-Host '=== Summary'
foreach ($stage in $stages) {
    $status = if ($stage.ExitCode -eq 0) { 'PASS' } else { 'FAIL' }
    Write-Host ("{0}  {1} (exit {2}, {3} s)" -f $status, $stage.Stage, $stage.ExitCode, $stage.Seconds)
}

$failed = @($stages | Where-Object { $_.ExitCode -ne 0 }).Count
Write-Host ("Verification check: {0} of {1} stages passed" -f ($stages.Count - $failed), $stages.Count)
if ($failed -gt 0) { exit 1 }
exit 0

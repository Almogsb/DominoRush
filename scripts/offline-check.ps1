# Verification check: dependency inventory -> clean offline restore/build -> assets inventory ->
# spec runner -> URL/CDN/font scan. Exits non-zero if any stage fails.
#   powershell -ExecutionPolicy Bypass -File scripts\offline-check.ps1
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'offline-env.ps1')
$root = $global:DominoRushRoot
Set-Location $root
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
Write-Host "SDK (global.json): $(& dotnet --version)"
Write-Host "Telemetry opt-out=$env:DOTNET_CLI_TELEMETRY_OPTOUT, workload update check disabled=$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE, HTTP(S)_PROXY=$env:HTTPS_PROXY (black hole), NO_PROXY=$env:NO_PROXY"
Write-Host 'Note: this script does not disconnect the network adapter; it removes every package source and black-holes HTTP(S).'

Invoke-Stage 'Dependency inventory (static)' 'scripts\approval-inventory.ps1' {
    & (Join-Path $PSScriptRoot 'approval-inventory.ps1') -Root $root
}

Invoke-Stage 'Clean offline restore + build' 'dotnet build DominoRush.slnx -c Release --disable-build-servers -nodeReuse:false (after removing bin/obj)' {
    Get-ChildItem -Path (Join-Path $root 'src'), (Join-Path $root 'tests') -Recurse -Directory -Force |
        Where-Object { $_.Name -in 'bin', 'obj' } |
        Sort-Object { $_.FullName.Length } -Descending |
        ForEach-Object { if (Test-Path $_.FullName) { Remove-Item -Recurse -Force $_.FullName } }
    & dotnet build DominoRush.slnx -c Release --disable-build-servers -nodeReuse:false -v:minimal
}

Invoke-Stage 'Dependency inventory (restored assets)' 'scripts\approval-inventory.ps1 -AfterBuild' {
    & (Join-Path $PSScriptRoot 'approval-inventory.ps1') -Root $root -AfterBuild
}

Invoke-Stage 'Spec runner' 'dotnet tests\DominoRush.SpecRunner\bin\Release\net10.0\DominoRush.SpecRunner.dll' {
    & dotnet (Join-Path $root 'tests\DominoRush.SpecRunner\bin\Release\net10.0\DominoRush.SpecRunner.dll') --repo $root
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


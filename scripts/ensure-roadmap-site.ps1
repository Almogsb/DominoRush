# Ensures the live roadmap command center is running and current:
#   * the read-only progress site on http://localhost:5086/ (serve.ps1 in C:\DominoRush\progress
#     or the folder in DOMINORUSH_PROGRESS), if present
#   * scripts\roadmap-watch.ps1 (projects roadmap.json -> status.json on every change)
#   * one roadmap-sync -Update pass so the site is current immediately
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\ensure-roadmap-site.ps1 [-NoSync]
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$DashboardDirectory = $(if ($env:DOMINORUSH_PROGRESS) { $env:DOMINORUSH_PROGRESS } else { 'C:\DominoRush\progress' }),
    [int]$Port = 5086,
    [switch]$NoSync
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
$logs = Join-Path $Root '.local-servers'
New-Item -ItemType Directory -Path $logs -Force | Out-Null

function Test-ProgressSite {
    try {
        $response = Invoke-WebRequest -UseBasicParsing -Uri "http://localhost:$Port/" -TimeoutSec 2
        return $response.StatusCode -eq 200
    }
    catch { return $false }
}

function Test-RoadmapWatcher {
    $processes = Get-CimInstance Win32_Process -Filter "Name='powershell.exe' OR Name='pwsh.exe'" -ErrorAction SilentlyContinue
    foreach ($process in $processes) {
        if ($process.ProcessId -ne $PID -and $process.CommandLine -like '*roadmap-watch.ps1*') { return $true }
    }
    return $false
}

$serve = Join-Path $DashboardDirectory 'serve.ps1'
if ((Test-Path -LiteralPath $serve -PathType Leaf) -and -not (Test-ProgressSite)) {
    $out = Join-Path $logs 'progress-site.out.log'
    $err = Join-Path $logs 'progress-site.err.log'
    Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $serve, '-Port', "$Port") `
        -WorkingDirectory $DashboardDirectory -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err | Out-Null
    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline -and -not (Test-ProgressSite)) { Start-Sleep -Milliseconds 250 }
    if (Test-ProgressSite) { Write-Host "PASS  Roadmap site is up on http://localhost:$Port/." }
    else { Write-Host "WARN  Roadmap site did not answer on port $Port; see $err." }
}
elseif (Test-ProgressSite) {
    Write-Host "PASS  Roadmap site is already up on http://localhost:$Port/."
}
else {
    Write-Host "INFO  No progress site at $DashboardDirectory; skipping the site check."
}

if (-not (Test-RoadmapWatcher)) {
    $out = Join-Path $logs 'roadmap-watch.out.log'
    $err = Join-Path $logs 'roadmap-watch.err.log'
    $watch = Join-Path $Root 'scripts\roadmap-watch.ps1'
    Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $watch) `
        -WorkingDirectory $Root -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err | Out-Null
    Start-Sleep -Milliseconds 800
    if (Test-RoadmapWatcher) { Write-Host 'PASS  Roadmap watcher started.' }
    else { Write-Host "WARN  Roadmap watcher did not start; see $err." }
}
else {
    Write-Host 'PASS  Roadmap watcher is already running.'
}

if (-not $NoSync) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Root 'scripts\roadmap-sync.ps1') -Update
    if ($LASTEXITCODE -ne 0) { throw 'roadmap-sync -Update failed.' }
}

# Keep the roadmap command center current while a session works.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\roadmap-watch.ps1
#
# Watches roadmap.json, generated facts and the dashboard state. On a change it runs roadmap-sync -Update,
# so http://localhost:5086/ reflects the change within one poll interval. Stop with Ctrl+C.
# An initial sync runs at start-up so edits made while the watcher was down are projected at once.

[CmdletBinding()]
param(
    [string]$Root = '',
    [int]$IntervalSeconds = 5
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
$sync = Join-Path $Root 'scripts\roadmap-sync.ps1'
$watched = @(
    (Join-Path $Root 'docs\roadmap\roadmap.json'),
    (Join-Path $Root 'docs\parallel\generated\FACTS.md'),
    (Join-Path $Root 'docs\dashboard\project-state.json')
)
$stamp = @{}

function Get-Stamp([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return '' }
    $item = Get-Item -LiteralPath $Path
    return "$($item.LastWriteTimeUtc.Ticks)/$($item.Length)"
}

function Invoke-Sync {
    try {
        & powershell -NoProfile -ExecutionPolicy Bypass -File $sync -Update
        if ($LASTEXITCODE -ne 0) { Write-Host "roadmap-sync exited $LASTEXITCODE" }
    }
    catch {
        Write-Host "roadmap-sync failed: $($_.Exception.Message)"
    }
}

foreach ($path in $watched) { $stamp[$path] = Get-Stamp $path }
Write-Host "Roadmap watch: $($watched.Count) source files; every $IntervalSeconds s. Ctrl+C to stop."
Invoke-Sync

while ($true) {
    Start-Sleep -Seconds $IntervalSeconds
    $changed = @()
    foreach ($path in $watched) {
        $next = Get-Stamp $path
        if ($next -ne $stamp[$path]) {
            $stamp[$path] = $next
            $changed += (Split-Path -Leaf $path)
        }
    }
    if ($changed.Count -eq 0) { continue }
    Write-Host "Change: $($changed -join ', '); projecting the roadmap..."
    Invoke-Sync
}

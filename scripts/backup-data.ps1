# Backs up the runtime data directory to backups\{yyyyMMdd-HHmmss}\ with a SHA-256 manifest. Never writes
# to the data directory and may run while a server is running.
#   powershell -ExecutionPolicy Bypass -File scripts\backup-data.ps1 [-DataDirectory data] [-BackupRoot backups]
#
# Copy order follows the commit protocol (docs/adr/0002-topple-commit-protocol.md, ADR-0006): a run file or
# a config snapshot is written BEFORE the state that references it, so states are copied first and runs,
# config snapshots and secrets after them; each group is listed only when its turn comes. Every run or snapshot
# referenced by a copied state therefore exists in the backup. Audit logs are copied just before the states,
# so the backup's audit never describes a revision its state does not have (at worst it ends one commit
# earlier, which the audit verifier reports as a gap, like a crash before an append).
# Skipped: .server.lock (held by a running server) and *.tmp (unfinished atomic writes, ignored on load).
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$DataDirectory = '',
    [string]$BackupRoot = ''
)

$ErrorActionPreference = 'Stop'
# $PSScriptRoot is not populated in param() defaults under Windows PowerShell 5.1 with -File.
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (-not $DataDirectory) { $DataDirectory = Join-Path $Root 'data' }
if (-not $BackupRoot) { $BackupRoot = Join-Path $Root 'backups' }
if (-not (Test-Path -LiteralPath $DataDirectory -PathType Container)) {
    Write-Host "FAIL  No data directory at $DataDirectory; nothing to back up."
    exit 1
}

$DataDirectory = (Resolve-Path -LiteralPath $DataDirectory).Path.TrimEnd('\')

# Order matters; the first matching group wins. Paths are relative to the data directory, '\' separated.
$groups = @(
    @{ Phase = 1; Name = 'local player pointer'; Pattern = '(^|\\)local-player\.json$' },
    @{ Phase = 2; Name = 'audit logs'; Pattern = '(^|\\)players\\[^\\]+\\audit\.jsonl$' },
    @{ Phase = 3; Name = 'player states'; Pattern = '(^|\\)players\\[^\\]+\\state\.json(\.bak|\.corrupt)?$' },
    @{ Phase = 3; Name = 'build state'; Pattern = '(^|\\)players\\[^\\]+\\build\\(session|progress)\.json(\.bak)?$' },
    @{ Phase = 3; Name = 'build audit'; Pattern = '(^|\\)players\\[^\\]+\\build\\audit\.jsonl$' },
    @{ Phase = 4; Name = 'topple runs'; Pattern = '(^|\\)players\\[^\\]+\\runs\\' },
    @{ Phase = 5; Name = 'build runs'; Pattern = '(^|\\)players\\[^\\]+\\build\\runs\\' },
    @{ Phase = 6; Name = 'config snapshots'; Pattern = '(^|\\)config-snapshots\\' },
    @{ Phase = 7; Name = 'secrets'; Pattern = '(^|\\)secrets\\' },
    @{ Phase = 8; Name = 'other files'; Pattern = '' }
)

function Get-Relative([string]$Path) {
    return $Path.Substring($DataDirectory.Length).TrimStart('\')
}

function Get-Phase([string]$Relative) {
    foreach ($group in $groups) {
        if ($group.Pattern -eq '' -or $Relative -match $group.Pattern) { return $group.Phase }
    }
}

function Test-Skipped([string]$Relative) {
    $name = Split-Path -Leaf $Relative
    return ($name -ieq '.server.lock') -or $name.EndsWith('.tmp', [StringComparison]::OrdinalIgnoreCase)
}

function Test-ServerRunning([string]$Directory) {
    foreach ($lock in @(Get-ChildItem -LiteralPath $Directory -Recurse -Force -File -Filter '.server.lock' -ErrorAction SilentlyContinue)) {
        try {
            $stream = [System.IO.File]::Open($lock.FullName, 'Open', 'Read', 'ReadWrite, Delete')
            $stream.Dispose()
        }
        catch [System.IO.IOException] { return $true }
    }
    return $false
}

# Another process (the server, an endpoint scanner) can hold a file for a moment; retry briefly.
function Copy-WithRetry([string]$Source, [string]$Destination) {
    for ($attempt = 1; ; $attempt++) {
        try {
            [System.IO.File]::Copy($Source, $Destination, $true)
            return $true
        }
        catch [System.IO.FileNotFoundException] { return $false }
        catch [System.IO.IOException] {
            if ($attempt -ge 10) { throw }
            Start-Sleep -Milliseconds (25 * $attempt)
        }
    }
}

$serverRunning = Test-ServerRunning $DataDirectory
$sqliteDatabases = @(Get-ChildItem -LiteralPath $DataDirectory -Recurse -File -Filter '*.db' -ErrorAction SilentlyContinue)
if ($serverRunning -and $sqliteDatabases.Count -gt 0) {
    Write-Host "FAIL  A clean SQLite backup needs the server stopped so WAL is checkpointed. Stop it (stop-all.cmd) and retry."
    exit 1
}
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$target = Join-Path $BackupRoot $stamp
for ($n = 2; Test-Path -LiteralPath $target; $n++) { $target = Join-Path $BackupRoot "$stamp-$n" }
New-Item -ItemType Directory -Path $target -Force | Out-Null
$target = (Resolve-Path -LiteralPath $target).Path

Write-Host "Backing up $DataDirectory"
if ($serverRunning) {
    Write-Host 'Note: a server is running. The copy order keeps the backup consistent; stop the server for a quiescent copy.'
}

$copied = @{}
$entries = New-Object System.Collections.Generic.List[object]
foreach ($group in $groups) {
    # Listed now, not at the start: a run committed while earlier groups were copied must be included.
    $files = @(Get-ChildItem -LiteralPath $DataDirectory -Recurse -Force -File | Sort-Object FullName)
    foreach ($file in $files) {
        $relative = Get-Relative $file.FullName
        if ($copied.ContainsKey($relative) -or (Test-Skipped $relative) -or (Get-Phase $relative) -ne $group.Phase) { continue }
        $destination = Join-Path $target $relative
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        if (-not (Copy-WithRetry $file.FullName $destination)) { continue }
        $copied[$relative] = $true
        $hash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant()
        $entries.Add([pscustomobject]@{
            path = $relative.Replace('\', '/')
            phase = $group.Phase
            bytes = (Get-Item -LiteralPath $destination).Length
            sha256 = $hash
        })
    }
}

$manifest = [pscustomobject]@{
    format = 1
    createdAt = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    sourceDirectory = $DataDirectory
    serverRunning = $serverRunning
    copyOrder = @($groups | ForEach-Object { $_.Name })
    files = $entries.ToArray()
}
$json = ConvertTo-Json -InputObject $manifest -Depth 5
[System.IO.File]::WriteAllText((Join-Path $target 'backup-manifest.json'), $json, (New-Object System.Text.UTF8Encoding($false)))

$total = ($entries | Measure-Object -Property bytes -Sum).Sum
if (-not $total) { $total = 0 }
Write-Host ("PASS  Backup written: {0} files, {1} bytes, SHA-256 manifest backup-manifest.json" -f $entries.Count, $total)
Write-Host "Backup directory: $target"
exit 0

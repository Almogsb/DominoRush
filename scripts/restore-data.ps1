# Restores a backup made by scripts\backup-data.ps1.
#   powershell -ExecutionPolicy Bypass -File scripts\restore-data.ps1 -Backup backups\20261208-101500 [-DataDirectory data]
#
# Refuses, changing nothing, while a server holds a .server.lock in the data directory, and when the backup
# does not match its SHA-256 manifest (missing, changed or extra files, or paths that leave the directory).
# The backup is first copied to a staging directory next to the data directory and verified there; then the
# current data directory is renamed to data.before-restore-{timestamp}\ and the staging directory takes its
# place, so an interrupted restore never leaves a half-restored data directory.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Backup,
    [string]$Root = '',
    [string]$DataDirectory = ''
)

$ErrorActionPreference = 'Stop'
# $PSScriptRoot is not populated in param() defaults under Windows PowerShell 5.1 with -File.
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (-not $DataDirectory) { $DataDirectory = Join-Path $Root 'data' }
# Resolved against the PowerShell location, also when the directory does not exist yet.
$DataDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DataDirectory).TrimEnd('\')
$ManifestName = 'backup-manifest.json'

function Stop-Restore([string]$Reason) {
    Write-Host "FAIL  Restore refused: $Reason"
    Write-Host "Nothing was changed in $DataDirectory."
    exit 1
}

function Test-ServerRunning([string]$Directory) {
    if (-not (Test-Path -LiteralPath $Directory -PathType Container)) { return $false }
    foreach ($lock in @(Get-ChildItem -LiteralPath $Directory -Recurse -Force -File -Filter '.server.lock' -ErrorAction SilentlyContinue)) {
        try {
            $stream = [System.IO.File]::Open($lock.FullName, 'Open', 'Read', 'ReadWrite, Delete')
            $stream.Dispose()
        }
        catch [System.IO.IOException] { return $true }
    }
    return $false
}

function Get-Sha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

# Returns the problems of $Directory against the manifest entries; an empty list means it matches exactly.
function Test-AgainstManifest([string]$Directory, [object[]]$Entries) {
    $problems = New-Object System.Collections.Generic.List[string]
    $expected = @{}
    foreach ($entry in $Entries) {
        $relative = ([string]$entry.path).Replace('/', '\')
        $full = [System.IO.Path]::GetFullPath((Join-Path $Directory $relative))
        if ($relative -eq '' -or [System.IO.Path]::IsPathRooted($relative) -or -not $full.StartsWith($Directory.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
            $problems.Add("unsafe path '$($entry.path)'")
            continue
        }
        $expected[$full.ToLowerInvariant()] = $true
        if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { $problems.Add("missing $($entry.path)"); continue }
        if ((Get-Item -LiteralPath $full).Length -ne [long]$entry.bytes) { $problems.Add("size differs: $($entry.path)"); continue }
        if ((Get-Sha256 $full) -ne ([string]$entry.sha256).ToLowerInvariant()) { $problems.Add("SHA-256 differs: $($entry.path)") }
    }
    foreach ($file in @(Get-ChildItem -LiteralPath $Directory -Recurse -Force -File)) {
        if ($file.Name -eq $ManifestName -and $file.DirectoryName.TrimEnd('\') -eq $Directory.TrimEnd('\')) { continue }
        if (-not $expected.ContainsKey($file.FullName.ToLowerInvariant())) { $problems.Add("not in the manifest: $($file.FullName.Substring($Directory.Length).TrimStart('\'))") }
    }
    return ,$problems
}

if (-not (Test-Path -LiteralPath $Backup -PathType Container)) { Stop-Restore "backup directory '$Backup' not found." }
$Backup = (Resolve-Path -LiteralPath $Backup).Path.TrimEnd('\')
$manifestPath = Join-Path $Backup $ManifestName
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { Stop-Restore "$ManifestName not found in $Backup." }
try { $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json }
catch { Stop-Restore "$ManifestName is not valid JSON." }
if ($manifest.format -ne 1) { Stop-Restore "unsupported manifest format '$($manifest.format)'." }
$entries = @($manifest.files | Sort-Object -Property @{ Expression = { [int]$_.phase } }, @{ Expression = { [string]$_.path } })

$problems = Test-AgainstManifest $Backup $entries
if ($problems.Count -gt 0) {
    foreach ($problem in $problems) { Write-Host "  manifest: $problem" }
    Stop-Restore "the backup does not match its manifest ($($problems.Count) problem(s))."
}

if (Test-ServerRunning $DataDirectory) { Stop-Restore "a server is running on $DataDirectory (it holds .server.lock). Stop it first." }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$parent = Split-Path -Parent $DataDirectory
$leaf = Split-Path -Leaf $DataDirectory
New-Item -ItemType Directory -Path $parent -Force | Out-Null
$staging = Join-Path $parent "$leaf.restoring-$stamp"
$previous = Join-Path $parent "$leaf.before-restore-$stamp"
if ((Test-Path -LiteralPath $staging) -or (Test-Path -LiteralPath $previous)) { Stop-Restore "a restore with timestamp $stamp already exists; try again in a second." }

try {
    New-Item -ItemType Directory -Path $staging -Force | Out-Null
    foreach ($entry in $entries) {
        $relative = ([string]$entry.path).Replace('/', '\')
        $destination = Join-Path $staging $relative
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        [System.IO.File]::Copy((Join-Path $Backup $relative), $destination, $false)
    }
    $staged = Test-AgainstManifest $staging $entries
    if ($staged.Count -gt 0) { throw "the staged copy does not match the manifest: $($staged -join '; ')" }
}
catch {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    Stop-Restore "copying the backup failed: $($_.Exception.Message)"
}

# A server started since the check would hold .server.lock open, which makes the rename below fail.
$moved = $false
if (Test-Path -LiteralPath $DataDirectory) {
    try {
        Move-Item -LiteralPath $DataDirectory -Destination $previous
        $moved = $true
    }
    catch {
        Remove-Item -LiteralPath $staging -Recurse -Force
        Stop-Restore "the data directory could not be moved aside (is a server or editor using it?): $($_.Exception.Message)"
    }
}

try {
    Move-Item -LiteralPath $staging -Destination $DataDirectory
}
catch {
    if ($moved) { Move-Item -LiteralPath $previous -Destination $DataDirectory }
    Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    Stop-Restore "the restored directory could not be put in place: $($_.Exception.Message)"
}

Write-Host ("PASS  Restored {0} files from {1} (manifest verified) into {2}" -f $entries.Count, $Backup, $DataDirectory)
if ($moved) { Write-Host "Previous data kept in: $previous" }
Write-Host 'Start the server as usual; it verifies run hashes, config snapshots and state invariants on load.'
exit 0

# Switches a deployment back to the version that was current before the last install, starts it and checks its health.
#   powershell -ExecutionPolicy Bypass -File scripts\rollback-release.ps1 -DeployRoot D:\DominoRush [-RestoreData] [-HealthTimeoutSeconds 30]
#
# Without -RestoreData the player data is kept, with the progress made since the upgrade. That is refused, changing
# nothing, when the newer version has already migrated the player files (or saved runs) to a schema the previous
# version cannot read: migrations are one-way and an older build refuses newer files. The output then says that
# -RestoreData is required.
# -RestoreData restores the pre-upgrade backup that install-release.ps1 took with the server stopped, i.e. the data as
# the previous version left it. Progress made with the newer version is not in it; the data it replaces is kept as
# <data>.before-restore-<timestamp>, never deleted.
# The server is stopped only after verifying that the PID file names this deployment's server. If the previous
# version fails its health check, the newer version is made current and started again.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$DeployRoot,
    [switch]$RestoreData,
    [int]$HealthTimeoutSeconds = 30
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'release-common.ps1')
trap {
    Write-Step "FAIL  unexpected error: $($_.Exception.Message)"
    exit 1
}

$DeployRoot = Initialize-Deployment $DeployRoot 'rollback'
if ($HealthTimeoutSeconds -lt 1) { Exit-Failure '-HealthTimeoutSeconds must be at least 1.' }
$state = Get-DeployState $DeployRoot
if (-not $state -or -not $state.current) { Exit-Failure "nothing is installed in $DeployRoot." }
if (-not $state.previous) {
    Exit-Failure "there is no previous version to roll back to: $($state.current) is current and no install has replaced another version since the last rollback."
}
$from = $state.current
$to = $state.previous
$backup = $state.preUpgradeBackup
$data = $state.dataDirectory
$port = [int]$state.port
$manifest = Assert-InstalledVersion $DeployRoot $to
Write-Step "Rolling back from $from to $to (data $data)."

$hasBackup = $backup -and (Test-Path -LiteralPath (Join-Path $backup 'backup-manifest.json') -PathType Leaf)
if ($RestoreData) {
    if (-not $hasBackup) { Exit-Failure "-RestoreData: the pre-upgrade backup '$backup' is missing. Nothing was changed." }
    Write-Step "The pre-upgrade backup $backup will be restored."
}
else {
    $incompatible = Get-DataCompatibilityProblems $data $manifest
    if ($incompatible.Count -gt 0) {
        foreach ($problem in $incompatible) { Write-Step "  data: $problem" }
        $hint = if ($hasBackup) { "Rerun with -RestoreData to restore the pre-upgrade backup $backup, taken when $from was installed; the current data is then kept as $data.before-restore-<timestamp>, so the progress made with $from is set aside, not deleted." } else { "No pre-upgrade backup is recorded, so restore an older backup with restore-data.ps1 first." }
        Exit-Failure "restoring the data is required: $from migrated the player data to a format $to cannot read (migrations are one-way and $to refuses newer files). $hint Nothing was changed."
    }
    if ($hasBackup) {
        $changes = Get-DataChanges $data $backup
        if ($changes.Count -eq 0) { Write-Step 'The data is unchanged since the upgrade.' }
        else { Write-Step "The data changed since the upgrade ($($changes.Count) file(s)) and is kept, with the progress made with $from. Use -RestoreData to return to the pre-upgrade backup instead." }
    }
    $unshipped = @(Get-UnshippedConfigVersions $data $manifest)
    if ($unshipped.Count -gt 0) {
        Write-Step "WARN  sequences in the data were started with config version(s) $($unshipped -join ', '), which $to does not ship; they play from their stored snapshots, which $to must still accept. If they fail, roll forward or use -RestoreData."
    }
}

$stop = Stop-ManagedServer $DeployRoot
if (-not $stop.Ok) { Exit-Failure "the running server was not stopped: $($stop.Message) Nothing was changed." }
$wasRunning = $stop.WasRunning
if ($wasRunning) { Write-Step "Stopped the running server: $($stop.Message)." } else { Write-Step "No server was running ($($stop.Message))." }

function Restart-From([string]$Why) {
    if (-not $wasRunning) { return "$from stays stopped as it was" }
    Write-Step "Restarting $from ($Why)."
    $again = Start-AndCheck $DeployRoot $from $port $data $HealthTimeoutSeconds
    if ($again.Ok) { return "$from is running again" }
    return "$from did not start again: $($again.Reason)"
}

if (Test-DataInUse $data) {
    $after = Restart-From 'rollback aborted'
    Exit-Failure "another server is using the data directory $data (it holds .server.lock); the rollback was aborted and $after."
}
if (Test-PortInUse $port) {
    $after = Restart-From 'rollback aborted'
    Exit-Failure "port $port is in use by another process; the rollback was aborted and $after."
}

$dataNote = 'the data was kept'
if ($RestoreData) {
    try {
        $restore = Restore-DataBackup $backup $data
        $dataNote = "the data was restored from $backup; the replaced data is kept in $($restore.Previous)"
    }
    catch {
        $after = Restart-From 'rollback aborted'
        Exit-Failure "the restore failed: $($_.Exception.Message) Nothing was switched and $after."
    }
    Write-Step "Data: $dataNote."
}

$state.current = $to
$state.previous = $null
$state.preUpgradeBackup = $null
Save-DeployState $DeployRoot $state
Write-Step "Switched current.json: current $to (no previous version)."

$result = Start-AndCheck $DeployRoot $to $port $data $HealthTimeoutSeconds
if ($result.Ok) {
    Add-DeployHistory $state 'rollback' $to $from 'ok' $dataNote
    Save-DeployState $DeployRoot $state
    Write-Step "Current version: $to"
    Write-Step "PASS  Rolled back to DominoRush $to, healthy on http://localhost:$port/; $dataNote."
    exit 0
}

# The previous version did not come up: make the newer version current again.
$state.current = $from
$state.previous = $to
$state.preUpgradeBackup = $backup
Add-DeployHistory $state 'rollback' $to $from 'failed' "$($result.Reason); $dataNote"
Save-DeployState $DeployRoot $state
$again = Start-AndCheck $DeployRoot $from $port $data $HealthTimeoutSeconds
$after = if ($again.Ok) { "$from is current and running again" } else { "$from is current again but did not start: $($again.Reason)" }
Write-Step "Current version: $from"
Exit-Failure "the rollback to DominoRush $to failed: $($result.Reason). $after; $dataNote."

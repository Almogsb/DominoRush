# Installs or upgrades a release made by scripts\package-release.ps1 in a deployment root, with an automatic rollback
# when the new version fails its health check.
#   powershell -ExecutionPolicy Bypass -File scripts\install-release.ps1 -Package releases\DominoRush-1.0.0.zip -DeployRoot D:\DominoRush
#       [-Port 5080] [-DataDirectory D:\DominoRush\data] [-HealthTimeoutSeconds 30] [-ExpectedManifestSha256 <sha256>]
#       [-ExpectedPublisherThumbprint <40 hex>]
#
#  1. Verify the package (zip or unpacked folder) against its release-manifest.json before anything is written: a
#     missing, changed or extra file, an unsafe path, a manifest SHA-256 other than -ExpectedManifestSha256, or (with
#     -ExpectedPublisherThumbprint) a managed file signed by another publisher refuses it and changes nothing. A
#     package whose data formats are older than the data (a downgrade) is refused too.
#  2. Unpack it to <DeployRoot>\versions\<version>. A copy already installed with exactly the manifest's files is reused.
#  3. Stop the running server of this deployment, only after verifying that the PID file names it.
#  4. Back up the data with backup-data.ps1 to <DeployRoot>\backups\pre-<version>-<timestamp> (server stopped, so the
#     copy is quiescent).
#  5. Switch current.json (current, previous, pre-upgrade backup) and start the new version in the background
#     (PID file server.pid.json, output in <DeployRoot>\logs).
#  6. Wait for GET /api/v1/health to report the package version.
# When 6 fails the install is rolled back: the new version is stopped, current.json switched back, the previous version
# restarted if it was running, and the script exits 1. Data rule: the pre-upgrade backup is restored if, and only if,
# the data no longer matches it. A build migrates player files one way when it writes them and older builds refuse
# newer files, so data the failed version wrote is never handed to the previous version; data it did not touch is kept
# as it is. A restore keeps the replaced data as <data>.before-restore-<timestamp>.
# -Port and -DataDirectory default to the values recorded at the first install (5080 and <DeployRoot>\data).
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Package,
    [Parameter(Mandatory = $true)][string]$DeployRoot,
    [int]$Port = 5080,
    [string]$DataDirectory = '',
    [int]$HealthTimeoutSeconds = 30,
    [string]$ExpectedManifestSha256 = '',
    [string]$ExpectedPublisherThumbprint = ''
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'release-common.ps1')
trap {
    Write-Step "FAIL  unexpected error: $($_.Exception.Message)"
    exit 1
}

$packagePath = Resolve-FullPath $Package
$DeployRoot = Initialize-Deployment $DeployRoot 'install' -Create
if ($HealthTimeoutSeconds -lt 1) { Exit-Failure '-HealthTimeoutSeconds must be at least 1.' }
$expectedPublisher = ''
if ($ExpectedPublisherThumbprint) {
    $expectedPublisher = $ExpectedPublisherThumbprint.Trim().ToUpperInvariant()
    if ($expectedPublisher -notmatch '^[0-9A-F]{40}$') { Exit-Failure '-ExpectedPublisherThumbprint must be a 40-hex certificate thumbprint.' }
}
$state = Get-DeployState $DeployRoot
if ($state -and -not $PSBoundParameters.ContainsKey('Port')) { $Port = [int]$state.port }
if ($Port -lt 1 -or $Port -gt 65535) { Exit-Failure "invalid port $Port." }
if ($state -and $state.current -and $state.dataDirectory) {
    $data = $state.dataDirectory
    if ($DataDirectory -and -not (Test-SamePath (Resolve-FullPath $DataDirectory) $data)) {
        Exit-Failure "the data directory of this deployment is $data (set at the first install); -DataDirectory cannot move it."
    }
}
else {
    $data = if ($DataDirectory) { Resolve-FullPath $DataDirectory } else { Join-Path $DeployRoot 'data' }
}
foreach ($reserved in @($DeployRoot, (Join-Path $DeployRoot 'versions'), (Join-Path $DeployRoot 'backups'), (Join-Path $DeployRoot 'logs'))) {
    if ((Test-SamePath $data $reserved) -or ($reserved -ne $DeployRoot -and (Test-PathInside $data $reserved))) {
        Exit-Failure "the data directory $data cannot be $reserved or inside it."
    }
}

Write-Step "Installing $packagePath into $DeployRoot (port $Port, data $data)"

# 1. Read the package manifest; refuse a wrong manifest hash or a version that cannot read the data.
$staging = Join-Path (Join-Path $DeployRoot 'versions') ('.staging-' + [Guid]::NewGuid().ToString('N'))

function Remove-Staging {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue }
}

function Exit-Refused([string]$Reason, $Problems) {
    foreach ($problem in @($Problems)) { if ($problem) { Write-Step "  package: $problem" } }
    Remove-Staging
    Exit-Failure "package refused: $Reason Nothing was changed."
}

# The publisher check is off unless -ExpectedPublisherThumbprint is given. The verifier runs in its own process:
# a failure must refuse the install, not exit this one.
function Test-Publisher([string]$Directory) {
    if (-not $expectedPublisher) { return $null }
    $output = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'verify-signatures.ps1') -AppDirectory $Directory -Thumbprint $expectedPublisher 2>&1
    if ($LASTEXITCODE -ne 0) { return (($output | Out-String).Trim()) }
    return $null
}

if (-not (Test-Path -LiteralPath $packagePath)) { Exit-Failure "package '$Package' not found." }
$packageInfo = $null
try { $packageInfo = Read-PackageManifest $packagePath } catch { Exit-Refused $_.Exception.Message $null }
$manifest = $packageInfo.Manifest
$manifestSha = $packageInfo.Sha256
$version = [string]$manifest.version
if ($ExpectedManifestSha256 -and $manifestSha -ne $ExpectedManifestSha256.Trim().ToLowerInvariant()) {
    Exit-Refused "its manifest SHA-256 is $manifestSha, not the expected $($ExpectedManifestSha256.Trim())." $null
}
$incompatible = Get-DataCompatibilityProblems $data $manifest
if ($incompatible.Count -gt 0) {
    Exit-Refused "version $version cannot read the data in $($data): $($incompatible -join '; '). Install a version that reads it, or restore an older backup first." $null
}

# 2. Place the version. A version number names exactly one build: an installed copy is reused only if its manifest
#    is the package's manifest and its files still match it.
$target = Get-VersionDirectory $DeployRoot $version
if (Test-Path -LiteralPath $target) {
    $same = $false
    try {
        $installed = Read-ReleaseManifest $target
        $same = ((Get-ManifestFingerprint $installed) -ceq (Get-ManifestFingerprint $manifest)) -and ((Get-ReleaseProblems $target $installed).Count -eq 0)
    }
    catch { $same = $false }
    if (-not $same) {
        Exit-Failure "versions\$version already exists with other content. A version number names exactly one build: package the new build with another -Version, or remove $target first (never the current version). Nothing was changed."
    }
    $publisherProblem = Test-Publisher $target
    if ($publisherProblem) {
        Exit-Failure "versions\$version is installed but not signed by the expected publisher $expectedPublisher ($publisherProblem). Nothing was changed."
    }
    if ($expectedPublisher) { Write-Step "versions\$version is signed by $expectedPublisher." }
    Write-Step "Package manifest SHA-256 $manifestSha; versions\$version is already installed with exactly its files (verified); reusing it."
    if ($state -and $state.current -ceq $version) {
        Write-Step "PASS  DominoRush $version is already the current version; nothing to do (start-release.ps1 starts it if it is stopped)."
        exit 0
    }
}
else {
    # Nothing is written before the whole package verified: the zip entries are hashed from the archive, a folder in
    # place. The unpacked copy is verified again right before the start (Start-AndCheck).
    if (Test-Path -LiteralPath $packagePath -PathType Leaf) {
        $problems = Expand-ReleaseArchive $packagePath $staging
        if ($problems.Count -gt 0) { Exit-Refused "the archive does not match its release manifest ($($problems.Count) problem(s))." $problems }
    }
    else {
        $problems = Get-ReleaseProblems $packagePath $manifest
        if ($problems.Count -gt 0) { Exit-Refused "the package folder does not match its release manifest ($($problems.Count) problem(s))." $problems }
        Copy-ReleaseFolder $packagePath $staging
    }
    $staged = $null
    try { $staged = Read-ReleaseManifest $staging } catch { Exit-Refused $_.Exception.Message $null }
    if ((Get-ManifestFingerprint $staged) -cne (Get-ManifestFingerprint $manifest)) { Exit-Refused 'the manifest changed while the package was unpacked.' $null }
    $problems = Get-ReleaseProblems $staging $staged -SizesOnly
    if ($problems.Count -gt 0) { Exit-Refused "the unpacked files do not match the release manifest ($($problems.Count) problem(s))." $problems }
    $publisherProblem = Test-Publisher $staging
    if ($publisherProblem) { Exit-Refused "it is not signed by the expected publisher $expectedPublisher ($publisherProblem)." $null }
    if ($expectedPublisher) { Write-Step "Every managed file is signed by $expectedPublisher." }
    Move-Item -LiteralPath $staging -Destination $target
    Write-Step "Package verified and unpacked to versions\$($version): $(@($manifest.files).Count) files, manifest SHA-256 $manifestSha"
}

# 3. Stop the running server of this deployment.
if (-not $state) { $state = New-DeployState $data $Port }
$previousVersion = $state.current
$oldPrevious = $state.previous
$oldBackup = $state.preUpgradeBackup
$oldPort = [int]$state.port
$stop = Stop-ManagedServer $DeployRoot
if (-not $stop.Ok) { Exit-Failure "the running server was not stopped: $($stop.Message) versions\$version is unpacked; nothing else was changed." }
$wasRunning = $stop.WasRunning
if ($wasRunning) { Write-Step "Stopped the running server: $($stop.Message)." } else { Write-Step "No server was running ($($stop.Message))." }

function Restart-Previous([string]$Why) {
    if (-not ($previousVersion -and $wasRunning)) { return 'nothing was restarted' }
    Write-Step "Restarting $previousVersion ($Why)."
    $again = Start-AndCheck $DeployRoot $previousVersion $oldPort $data $HealthTimeoutSeconds
    if ($again.Ok) { return "$previousVersion is running again" }
    return "$previousVersion did not start again: $($again.Reason)"
}

# 4. The data directory and the port must be free; back up the stopped data.
if (Test-DataInUse $data) {
    $after = Restart-Previous 'install aborted'
    Exit-Failure "another server is using the data directory $data (it holds .server.lock); the install was aborted and $after."
}
if (Test-PortInUse $Port) {
    $after = Restart-Previous 'install aborted'
    Exit-Failure "port $Port is in use by another process; the install was aborted and $after."
}
$backup = $null
try { $backup = New-PreUpgradeBackup $DeployRoot $data $version }
catch {
    $after = Restart-Previous 'install aborted'
    Exit-Failure "the pre-upgrade backup failed: $($_.Exception.Message) The install was aborted and $after."
}
Write-Step "Pre-upgrade backup: $backup"

# 5. Switch, then start the new version and check its health.
$state.current = $version
$state.previous = $previousVersion
$state.preUpgradeBackup = $backup
$state.port = $Port
$state.dataDirectory = $data
Save-DeployState $DeployRoot $state
$previousText = if ($previousVersion) { $previousVersion } else { '(none)' }
Write-Step "Switched current.json: current $version, previous $previousText."

$result = Start-AndCheck $DeployRoot $version $Port $data $HealthTimeoutSeconds
if ($result.Ok) {
    Add-DeployHistory $state 'install' $version $previousVersion 'ok' "pre-upgrade backup $backup"
    Save-DeployState $DeployRoot $state
    Write-Step "Current version: $version"
    Write-Step "PASS  DominoRush $version installed and healthy on http://localhost:$Port/ ($($result.Reason))."
    exit 0
}

# 6. Automatic rollback.
Write-Step "Rolling back the install of $version."
$restoreFailed = $false
try { $changes = Get-DataChanges $data $backup }
catch {
    # Unknown means changed: the restore keeps the current data aside, so nothing is lost either way.
    $changes = New-Object System.Collections.Generic.List[string]
    $changes.Add("the data could not be compared with the backup ($($_.Exception.Message))")
}
if ($changes.Count -eq 0) {
    $dataNote = "the data was not changed by $version and was kept as it is"
}
else {
    foreach ($change in @($changes | Select-Object -First 10)) { Write-Step "  data: $change" }
    try {
        $restore = Restore-DataBackup $backup $data
        $dataNote = "the data was changed by $version ($($changes.Count) file(s)) and was restored from $backup; the changed data is kept in $($restore.Previous)"
    }
    catch {
        $restoreFailed = $true
        $dataNote = "the data was changed by $version and could NOT be restored ($($_.Exception.Message)); restore $backup with restore-data.ps1 before starting another version"
    }
}
Write-Step "Data: $dataNote."

$state.current = $previousVersion
$state.previous = $oldPrevious
$state.preUpgradeBackup = $oldBackup
$state.port = $oldPort
Add-DeployHistory $state 'install' $version $previousVersion 'rolled back' "$($result.Reason); $dataNote"
Save-DeployState $DeployRoot $state

if (-not $previousVersion) {
    $after = 'no version was installed before, so none is current'
}
elseif ($restoreFailed) {
    $after = "$previousVersion is current again but was not started because the data could not be restored"
}
elseif ($wasRunning) {
    $after = Restart-Previous 'automatic rollback'
}
else {
    $after = "$previousVersion is current again (it was stopped before the install and stays stopped)"
}
Write-Step "Current version: $(if ($previousVersion) { $previousVersion } else { '(none)' })"
Exit-Failure "the install of DominoRush $version failed: $($result.Reason). Rolled back: $after; $dataNote."

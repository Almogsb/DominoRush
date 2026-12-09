# Starts the current version of a deployment made by scripts\install-release.ps1 and waits for its health check.
#   powershell -ExecutionPolicy Bypass -File scripts\start-release.ps1 -DeployRoot D:\DominoRush [-HealthTimeoutSeconds 30]
#
# Idempotent: a verified, healthy server of the current version is left running. Before a start the installed
# version is verified against its release manifest (a changed, missing or extra file refuses the start), the data
# directory must not be used by another server and the port must be free. The server runs in the background
# (PID file server.pid.json, output in logs\); GET /api/v1/health must report the installed version.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$DeployRoot,
    [int]$HealthTimeoutSeconds = 30
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'release-common.ps1')
$DeployRoot = Initialize-Deployment $DeployRoot 'start'

# The PID file first: a process this deployment cannot identify is never started over or ignored.
$status = Get-ServerStatus $DeployRoot
if ($status.State -eq 'Foreign') { Exit-Failure "refusing to start: the PID file names process $($status.ProcessId), which is not this deployment's server ($($status.Reason)). Check that process and delete $(Join-Path $DeployRoot 'server.pid.json') if it is stale." }

$state = Get-DeployState $DeployRoot
if (-not $state -or -not $state.current) { Exit-Failure "nothing is installed in $DeployRoot; run install-release.ps1 first." }
$version = $state.current
$port = [int]$state.port
$data = $state.dataDirectory

if ($status.State -eq 'Running') {
    $health = Wait-ServerHealthy $status.Record ([string]$status.Record.version) 5
    if ($health.Ok -and [string]$status.Record.version -ceq $version) {
        Write-Step "PASS  DominoRush $version is already running (PID $($status.ProcessId)) on http://localhost:$port/; $($health.Reason)."
        exit 0
    }
    if ($health.Ok) { Exit-Failure "version $($status.Record.version) is running (PID $($status.ProcessId)), but the current version is $version; run stop-release.ps1 first." }
    Exit-Failure "the server (PID $($status.ProcessId)) is running but unhealthy: $($health.Reason). Run stop-release.ps1, then start-release.ps1."
}
if ($status.State -eq 'Stale') {
    Remove-Item -LiteralPath (Join-Path $DeployRoot 'server.pid.json') -Force -ErrorAction SilentlyContinue
    Write-Step "Removed a stale PID file ($($status.Reason))."
}

$manifest = Assert-InstalledVersion $DeployRoot $version
$incompatible = Get-DataCompatibilityProblems $data $manifest
if ($incompatible.Count -gt 0) { Exit-Failure "version $version cannot read the data in $($data): $($incompatible -join '; '). Install a newer version or restore a backup." }
if (Test-DataInUse $data) { Exit-Failure "another server is using the data directory $data (it holds .server.lock)." }
if (Test-PortInUse $port) { Exit-Failure "port $port is already in use by another process; stop it, or reinstall with -Port." }

$result = Start-AndCheck $DeployRoot $version $port $data $HealthTimeoutSeconds
if (-not $result.Ok) { Exit-Failure "DominoRush $version did not start: $($result.Reason). The server output is in $(Join-Path $DeployRoot 'logs')." }
Write-Step "PASS  DominoRush $version is running on http://localhost:$port/ ($($result.Reason))."
exit 0

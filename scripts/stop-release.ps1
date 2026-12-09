# Stops the server of a deployment made by scripts\install-release.ps1.
#   powershell -ExecutionPolicy Bypass -File scripts\stop-release.ps1 -DeployRoot D:\DominoRush
#
# The PID file (server.pid.json) is trusted only after the process is verified: it must still be the process started
# at the recorded time, and it must be dotnet.exe running this deployment's versions\<version>\app\DominoRush.Server.dll.
# Any other process is never stopped (exit 1, PID file kept). Idempotent: nothing running, or a PID file whose
# process has exited, is success.
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$DeployRoot)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'release-common.ps1')
$DeployRoot = Initialize-Deployment $DeployRoot 'stop'

$stop = Stop-ManagedServer $DeployRoot
if (-not $stop.Ok) { Exit-Failure $stop.Message }
if ($stop.WasRunning) {
    Write-Step "PASS  $($stop.Message)"
}
else {
    Write-Step "PASS  Nothing to stop: $($stop.Message)."
}
exit 0

# Internal helper of the release scripts (install-release, rollback-release, start-release); do not run it by hand.
# The caller starts it through the Windows shell, so it inherits no handle of the calling process: a caller whose
# output is piped (a spec runner, Tee-Object, a build log) would otherwise wait until the server exits. It starts the
# server hidden, with its output in the log files named by the request, writes the PID file and exits.
#   powershell -ExecutionPolicy Bypass -File scripts\release-launch.ps1 -RequestFile <deploy root>\logs\server-<version>-<timestamp>.launch.json
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$RequestFile)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'release-common.ps1')

$request = $null
try {
    $request = Read-JsonFile $RequestFile
    $arguments = ConvertTo-ArgumentString @($request.arguments | ForEach-Object { [string]$_ })
    $process = Start-Process -FilePath ([string]$request.dotnet) -ArgumentList $arguments -WorkingDirectory ([string]$request.workingDirectory) `
        -RedirectStandardOutput ([string]$request.outLog) -RedirectStandardError ([string]$request.errLog) -WindowStyle Hidden -PassThru
    # The process start time makes the PID file unambiguous: a later process that reuses the id is never taken for it.
    $record = [pscustomobject]@{
        format = 1
        pid = $process.Id
        processStartedAt = $process.StartTime.ToUniversalTime().ToString('o')
        version = [string]$request.version
        port = [int]$request.port
        app = [string]$request.app
        dataDirectory = [string]$request.dataDirectory
        outLog = [string]$request.outLog
        errLog = [string]$request.errLog
    }
    Write-JsonFile ([string]$request.recordFile) $record
    exit 0
}
catch {
    if ($request -and $request.errorFile) {
        [System.IO.File]::WriteAllText([string]$request.errorFile, $_.Exception.Message, (New-Object System.Text.UTF8Encoding($false)))
    }
    exit 1
}

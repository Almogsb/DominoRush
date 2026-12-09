# Stops the local live-testing servers started by scripts\start-local.ps1.
# Safe to run twice: it only stops a process whose command line is a DominoRush server on the expected port.
#   powershell -ExecutionPolicy Bypass -File scripts\stop-local.ps1
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$logs = Join-Path $root '.local-servers'
$statePath = Join-Path $logs 'servers.json'
$ports = @(5080, 5081, 5082)
$stopped = 0

function Stop-DominoServer([int]$ProcessId, [int]$Port) {
    $process = Get-CimInstance Win32_Process -Filter "ProcessId=$ProcessId" -ErrorAction SilentlyContinue
    if (-not $process) { return $false }
    if ($process.CommandLine -notlike '*DominoRush.Server.dll*' -or $process.CommandLine -notlike "*--port $Port*") {
        Write-Host "Leaving PID $ProcessId alone: it is not the DominoRush server for port $Port."
        return $false
    }
    Write-Host "Stopping $($process.CommandLine.Split(' ')[0]) on port $Port (PID $ProcessId)"
    Stop-Process -Id $ProcessId -Force
    return $true
}

if (Test-Path $statePath) {
    $records = Get-Content -LiteralPath $statePath -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($record in @($records)) {
        if (Stop-DominoServer -ProcessId ([int]$record.pid) -Port ([int]$record.port)) { $stopped++ }
    }
    Remove-Item -LiteralPath $statePath -Force -ErrorAction SilentlyContinue
}

# Also catch a server whose state file was lost.
foreach ($port in $ports) {
    $connection = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $connection) { continue }
    if (Stop-DominoServer -ProcessId $connection.OwningProcess -Port $port) { $stopped++ }
}

Write-Host "Stopped $stopped DominoRush server(s)."

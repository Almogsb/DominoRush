# Starts all local live-testing modes and waits until each answers its health endpoint:
#   production  5080  Release build, data\
#   dev         5081  Debug build,   data\dev  + /dev panel
#   pilot       5082  Pilot build,   data\pilot (multi-player with the X-Dev-User header)
# Servers keep running after this script exits. Stop them with scripts\stop-local.ps1.
#   powershell -ExecutionPolicy Bypass -File scripts\start-local.ps1 [-NoBuild] [-Open]
[CmdletBinding()]
param(
    [switch]$NoBuild,
    [switch]$Open
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'offline-env.ps1')
$root = $global:DominoRushRoot
$dotnet = & (Join-Path $PSScriptRoot 'find-dotnet.ps1') -Root $root
$env:PATH = (Split-Path -Parent $dotnet) + ';' + $env:PATH
$logs = Join-Path $root '.local-servers'
New-Item -ItemType Directory -Path $logs -Force | Out-Null
$pauseFile = Join-Path $logs 'paused'
# Hold the optional watchdog during the build and restart window; released when all three are healthy.
Set-Content -LiteralPath $pauseFile -Value (Get-Date).ToString('o') -Encoding ASCII
$configDir = Join-Path $root 'config'
$webroot = Join-Path $root 'src\DominoRush.Server\wwwroot'

$modes = @(
    [pscustomobject]@{ Name = 'production'; Port = 5080; Configuration = 'Release'; Data = (Join-Path $root 'data'); Extra = @(); Url = 'http://localhost:5080/' },
    [pscustomobject]@{ Name = 'dev'; Port = 5081; Configuration = 'Debug'; Data = (Join-Path $root 'data\dev'); Extra = @('--dev', '--dev-config', (Join-Path $root 'config\dev\game-config.dev.json')); Core = 'line'; Url = 'http://localhost:5081/' },
    [pscustomobject]@{ Name = 'pilot'; Port = 5082; Configuration = 'Pilot'; Data = (Join-Path $root 'data\pilot'); Extra = @('--auth', 'dev-users'); Core = 'line'; Url = 'http://localhost:5082/' }
)

function Get-ListenerProcess([int]$Port) {
    $connection = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $connection) { return $null }
    return Get-CimInstance Win32_Process -Filter "ProcessId=$($connection.OwningProcess)" -ErrorAction SilentlyContinue
}

function Stop-ExistingServer([int]$Port) {
    $process = Get-ListenerProcess $Port
    if (-not $process) { return }
    $isOurs = $process.CommandLine -like '*DominoRush.Server.dll*' -and $process.CommandLine -like "*--port $Port*"
    if (-not $isOurs) {
        throw "Port $Port is used by another process (PID $($process.ProcessId)): $($process.CommandLine)"
    }

    Write-Host "Stopping the existing DominoRush server on port $Port (PID $($process.ProcessId))"
    Stop-Process -Id $process.ProcessId -Force
    for ($i = 0; $i -lt 40; $i++) {
        if (-not (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)) { return }
        Start-Sleep -Milliseconds 250
    }
    throw "The existing server on port $Port did not stop."
}

function Wait-ForHealth([int]$Port, [string]$OutLog, [string]$ErrorLog) {
    $deadline = (Get-Date).AddSeconds(45)
    while ((Get-Date) -lt $deadline) {
        try {
            return Invoke-RestMethod -Uri "http://localhost:$Port/api/v1/health" -TimeoutSec 2
        }
        catch {
            Start-Sleep -Milliseconds 500
        }
    }

    Write-Host "--- $OutLog (tail) ---"
    if (Test-Path $OutLog) { Get-Content $OutLog -Tail 20 }
    Write-Host "--- $ErrorLog (tail) ---"
    if (Test-Path $ErrorLog) { Get-Content $ErrorLog -Tail 20 }
    throw "The server on port $Port did not become healthy within 45 seconds."
}

Write-Host "Domino Rush live testing"
Write-Host "  SDK:  $(& $dotnet --version)"
Write-Host "  Root: $root"
Write-Host ""

if (-not $NoBuild) {
    foreach ($mode in $modes) {
        Write-Host "Building $($mode.Configuration)..."
        & $dotnet build (Join-Path $root 'src\DominoRush.Server\DominoRush.Server.csproj') -c $mode.Configuration --disable-build-servers -nodeReuse:false -v:quiet
        if ($LASTEXITCODE -ne 0) { throw "Build failed for $($mode.Configuration)." }
    }
    Write-Host ""
}

New-Item -ItemType Directory -Path (Join-Path $root 'data') -Force | Out-Null
foreach ($mode in $modes) { New-Item -ItemType Directory -Path $mode.Data -Force | Out-Null }

$records = New-Object System.Collections.Generic.List[object]
foreach ($mode in $modes) {
    Stop-ExistingServer $mode.Port
    $dll = Join-Path $root "src\DominoRush.Server\bin\$($mode.Configuration)\net10.0\DominoRush.Server.dll"
    if (-not (Test-Path $dll)) { throw "Missing build output: $dll. Run without -NoBuild." }

    $outLog = Join-Path $logs "$($mode.Name).out.log"
    $errorLog = Join-Path $logs "$($mode.Name).err.log"
    $arguments = '"' + $dll + '" --port ' + $mode.Port + ' --data "' + $mode.Data + '" --config "' + $configDir + '" --webroot "' + $webroot + '"'
    if ($mode.Extra.Count -gt 0) {
        $arguments += ' ' + (($mode.Extra | ForEach-Object { if ($_ -like '*-*' -or $_ -like '*\*') { '"' + $_ + '"' } else { $_ } }) -join ' ')
    }

    Write-Host "Starting $($mode.Name) on port $($mode.Port)..."
    # A per-mode core override (ADR-0041): the pilot forces the line core so every name plays the current game even
    # when an old test sequence still holds stones. Start-Process inherits this process's environment, so it is set
    # only around the launch and restored at once; production keeps its normal sequence pin.
    $previousCore = $env:DOMINORUSH_CORE
    if ($mode.Core) { $env:DOMINORUSH_CORE = $mode.Core }
    try {
        $process = Start-Process -FilePath $dotnet -ArgumentList $arguments -WorkingDirectory $root `
            -RedirectStandardOutput $outLog -RedirectStandardError $errorLog -WindowStyle Hidden -PassThru
    }
    finally {
        $env:DOMINORUSH_CORE = $previousCore
    }
    $health = Wait-ForHealth $mode.Port $outLog $errorLog
    $records.Add([pscustomobject]@{
        name = $mode.Name
        port = $mode.Port
        pid = $process.Id
        configuration = $mode.Configuration
        data = $mode.Data
        url = $mode.Url
        devPanel = if ($mode.Name -eq 'dev') { 'http://localhost:5081/dev/' } else { $null }
        startedAt = (Get-Date).ToString('o')
        version = $health.version
        configVersion = $health.configVersion
        log = $outLog
        errorLog = $errorLog
    })
}

$records | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $logs 'servers.json') -Encoding UTF8

Write-Host ""
Write-Host "Live:"
foreach ($record in $records) {
    $line = "  {0,-10} {1}" -f $record.name, $record.url
    if ($record.devPanel) { $line += "   dev panel: $($record.devPanel)" }
    Write-Host $line
}
Write-Host ""
Write-Host "Stop with: powershell -ExecutionPolicy Bypass -File scripts\stop-local.ps1"
Write-Host "Logs:     $logs"

if ($Open) {
    foreach ($record in $records) {
        Start-Process $record.url
        if ($record.devPanel) { Start-Process $record.devPanel }
    }
}

Remove-Item -LiteralPath $pauseFile -Force -ErrorAction SilentlyContinue

# Keep the roadmap site (http://localhost:5086/) and its watcher alive with the servers, so every roadmap
# change reaches the page. Failure here never blocks the game servers.
try {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'ensure-roadmap-site.ps1') -Root $root -NoSync
}
catch {
    Write-Host "WARN  Roadmap site watcher: $($_.Exception.Message)"
}

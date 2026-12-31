# Keeps the three local game environments alive and publishes their live state to the progress page.
#
#   powershell -ExecutionPolicy Bypass -File scripts\dev-servers.ps1 -Action status   # one check, starts nothing
#   powershell -ExecutionPolicy Bypass -File scripts\dev-servers.ps1 -Action ensure   # start anything down
#   powershell -ExecutionPolicy Bypass -File scripts\dev-servers.ps1 -Action watch    # keep them up (persistent)
#   powershell -ExecutionPolicy Bypass -File scripts\dev-servers.ps1 -Action pause    # do not restart while rebuilding
#   powershell -ExecutionPolicy Bypass -File scripts\dev-servers.ps1 -Action resume
#   powershell -ExecutionPolicy Bypass -File scripts\dev-servers.ps1 -Action stop
#
# It never rebuilds: a missing build is reported as unavailable, so run start-all.cmd after code changes.
# It writes env-status.json, which the dashboard reads every 15 seconds, to C:\DominoRush\progress or the folder in
# DOMINORUSH_PROGRESS. A missing folder is not created.
[CmdletBinding()]
param(
    [ValidateSet('watch', 'ensure', 'status', 'stop', 'pause', 'resume', 'start')]
    [string]$Action = 'status',
    [int]$Interval = 5,
    [int]$PauseMinutes = 5,
    [string]$Root = '',
    [string]$DashboardPath = "$(if ($env:DOMINORUSH_PROGRESS) { $env:DOMINORUSH_PROGRESS } else { 'C:\DominoRush\progress' })\env-status.json"
)

$ErrorActionPreference = 'Continue'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
$dotnet = & (Join-Path $PSScriptRoot 'find-dotnet.ps1') -Root $Root
$logs = Join-Path $Root '.local-servers'
$pauseFile = Join-Path $logs 'paused'
$configDir = Join-Path $Root 'config'
$webroot = Join-Path $Root 'src\DominoRush.Server\wwwroot'
New-Item -ItemType Directory -Path $logs -Force | Out-Null

$modes = @(
    [pscustomobject]@{ Name = 'production'; Port = 5080; Configuration = 'Release'; Data = (Join-Path $Root 'data'); Extra = @(); Url = 'http://localhost:5080/' },
    [pscustomobject]@{ Name = 'dev'; Port = 5081; Configuration = 'Debug'; Data = (Join-Path $Root 'data\dev'); Extra = @('--dev', '--dev-config', (Join-Path $Root 'config\dev\game-config.dev.json')); Core = 'line'; Url = 'http://localhost:5081/' },
    [pscustomobject]@{ Name = 'pilot'; Port = 5082; Configuration = 'Pilot'; Data = (Join-Path $Root 'data\pilot'); Extra = @('--auth', 'dev-users'); Core = 'line'; Url = 'http://localhost:5082/' }
)

function Get-Health([int]$Port) {
    try { return Invoke-RestMethod -Uri "http://localhost:$Port/api/v1/health" -TimeoutSec 2 }
    catch { return $null }
}

# A pause is a lease: a crashed or forgotten build/stop cannot keep the environments down forever.
function Test-Paused {
    if (-not (Test-Path -LiteralPath $pauseFile)) { return $false }
    $stamp = $null
    try {
        $text = (Get-Content -LiteralPath $pauseFile -Raw).Trim()
        $stamp = [DateTimeOffset]::Parse($text, [Globalization.CultureInfo]::InvariantCulture)
    }
    catch {
        $stamp = [DateTimeOffset](Get-Item -LiteralPath $pauseFile).LastWriteTime
    }
    if (([DateTimeOffset]::Now - $stamp).TotalMinutes -gt $PauseMinutes) {
        Remove-Item -LiteralPath $pauseFile -Force -ErrorAction SilentlyContinue
        Write-Host "INFO  Pause expired after $PauseMinutes minutes; the watchdog resumed."
        return $false
    }
    return $true
}

function Get-Listener([int]$Port) {
    $connection = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $connection) { return $null }
    return Get-CimInstance Win32_Process -Filter "ProcessId=$($connection.OwningProcess)" -ErrorAction SilentlyContinue
}

function Test-Ours($Process) {
    return ($null -ne $Process -and $Process.CommandLine -like '*DominoRush.Server.dll*')
}

function Start-Mode($Mode) {
    $dll = Join-Path $Root "src\DominoRush.Server\bin\$($Mode.Configuration)\net10.0\DominoRush.Server.dll"
    if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
        return [pscustomobject]@{ Ok = $false; Error = "Missing build: run start-all.cmd ($($Mode.Configuration))." }
    }
    New-Item -ItemType Directory -Path $Mode.Data -Force | Out-Null
    $outLog = Join-Path $logs "$($Mode.Name).out.log"
    $errorLog = Join-Path $logs "$($Mode.Name).err.log"
    $arguments = @('"' + $dll + '"', '--port', [string]$Mode.Port, '--data', '"' + $Mode.Data + '"', '--config', '"' + $configDir + '"', '--webroot', '"' + $webroot + '"')
    if ($Mode.Extra.Count -gt 0) {
        foreach ($extra in $Mode.Extra) {
            if ($extra -like '--*') { $arguments += $extra }
            else { $arguments += '"' + $extra + '"' }
        }
    }
    # A per-mode core override (ADR-0041): the pilot forces the line core so a name whose old test sequence still
    # holds stones is not pinned to the legacy sequence. Start-Process inherits the environment, so it is set only
    # around the launch and restored at once.
    $previousCore = $env:DOMINORUSH_CORE
    if ($Mode.Core) { $env:DOMINORUSH_CORE = $Mode.Core }
    try {
        $process = Start-Process -FilePath $dotnet -ArgumentList ($arguments -join ' ') -WorkingDirectory $Root `
            -RedirectStandardOutput $outLog -RedirectStandardError $errorLog -WindowStyle Hidden -PassThru
    }
    catch {
        return [pscustomobject]@{ Ok = $false; Error = $_.Exception.Message }
    }
    finally {
        $env:DOMINORUSH_CORE = $previousCore
    }
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline) {
        $health = Get-Health $Mode.Port
        if ($null -ne $health) { return [pscustomobject]@{ Ok = $true; Pid = $process.Id } }
        if ($process.HasExited) {
            Start-Sleep -Milliseconds 300
            $summary = Get-ErrorSummary $errorLog
            if (-not $summary) { $summary = "Server exited with code $($process.ExitCode)." }
            return [pscustomobject]@{ Ok = $false; Error = $summary }
        }
        Start-Sleep -Milliseconds 500
    }
    $summary = Get-ErrorSummary $errorLog
    if (-not $summary) { $summary = 'No error output.' }
    return [pscustomobject]@{ Ok = $false; Error = ("Did not become healthy in 30 s. " + $summary).Trim() }
}

function Get-ErrorSummary([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $lines = @(Get-Content -LiteralPath $Path -Tail 30)
    $line = $lines | Where-Object { $_ -match 'ConfigLoadException|Invalid game configuration|could not be read|Unhandled exception|Address already in use' } | Select-Object -First 1
    if (-not $line) { $line = ($lines | Select-Object -Last 2) -join ' ' }
    $line = ([string]$line).Trim()
    if ($line.Length -gt 300) { $line = $line.Substring(0, 300) + '...' }
    return $line
}

function Get-ServerState($Mode, [bool]$Paused, [bool]$Start) {
    $health = Get-Health $Mode.Port
    if ($null -ne $health) {
        return [pscustomobject]@{ status = 'up'; version = [string]$health.version; configVersion = [string]$health.configVersion; error = ''; pid = $null }
    }
    $listener = Get-Listener $Mode.Port
    if ($null -ne $listener) {
        if (-not (Test-Ours $listener)) {
            return [pscustomobject]@{ status = 'conflict'; error = "Port is held by another process (PID $($listener.ProcessId))."; pid = $listener.ProcessId }
        }
        return [pscustomobject]@{ status = 'unhealthy'; error = 'Port is listening but /api/v1/health did not answer.'; pid = $listener.ProcessId }
    }
    if ($Paused) {
        return [pscustomobject]@{ status = 'paused'; error = 'Supervisor paused.'; pid = $null }
    }
    if (-not $Start) {
        return [pscustomobject]@{ status = 'down'; error = 'Not running; start it with dev-servers.cmd start.'; pid = $null }
    }
    $started = Start-Mode $Mode
    if ($started.Ok) {
        $health = Get-Health $Mode.Port
        return [pscustomobject]@{ status = 'up'; version = if ($health) { [string]$health.version } else { '' }; configVersion = if ($health) { [string]$health.configVersion } else { '' }; error = ''; pid = $started.Pid }
    }
    return [pscustomobject]@{ status = 'down'; error = $started.Error; pid = $null }
}

function Write-Status([bool]$Paused, $Records) {
    if (-not (Test-Path -LiteralPath (Split-Path -Parent $DashboardPath))) { return }
    $document = [ordered]@{
        schemaVersion = 1
        checkedAt     = (Get-Date).ToString('yyyy-MM-ddTHH:mm:sszzz')
        paused        = $Paused
        servers       = @($Records)
    }
    $temporary = $DashboardPath + '.tmp'
    [IO.File]::WriteAllText($temporary, ($document | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))
    Move-Item -LiteralPath $temporary -Destination $DashboardPath -Force
}

function Update-All([bool]$Paused, [bool]$Start) {
    $records = @()
    foreach ($mode in $modes) {
        $state = Get-ServerState $mode $Paused $Start
        $records += [ordered]@{
            name          = $mode.Name
            port          = $mode.Port
            url           = $mode.Url
            configuration = $mode.Configuration
            status        = $state.status
            version       = $state.version
            configVersion = $state.configVersion
            pid           = $state.pid
            error         = $state.error
            checkedAt     = (Get-Date).ToString('yyyy-MM-ddTHH:mm:sszzz')
        }
    }
    Write-Status $Paused $records
    return $records
}

function Show-Status($Records, [bool]$Paused) {
    foreach ($record in $Records) {
        $line = "  {0,-10} {1,-8} {2} {3}" -f $record.name, $record.status, $record.url, ($(if ($record.version) { "v$($record.version) / $($record.configVersion)" } else { $record.error }))
        Write-Host $line
    }
    if ($Paused) { Write-Host '  supervisor is paused (rebuild in progress or manual stop).' }
}

function Stop-Mode($Mode) {
    $listener = Get-Listener $Mode.Port
    if ($null -ne $listener -and (Test-Ours $listener)) {
        Stop-Process -Id $listener.ProcessId -Force -ErrorAction SilentlyContinue
        for ($i = 0; $i -lt 30; $i++) {
            if ($null -eq (Get-NetTCPConnection -LocalPort $Mode.Port -State Listen -ErrorAction SilentlyContinue)) { break }
            Start-Sleep -Milliseconds 200
        }
    }
}

if ($Action -eq 'pause') {
    Set-Content -LiteralPath $pauseFile -Value (Get-Date).ToString('o') -Encoding ASCII
    Write-Host 'PASS  Supervisor paused; servers will not be restarted.'
    exit 0
}
if ($Action -eq 'resume') {
    Remove-Item -LiteralPath $pauseFile -Force -ErrorAction SilentlyContinue
    Write-Host 'PASS  Supervisor resumed.'
    exit 0
}
if (-not (Test-Path -LiteralPath (Split-Path -Parent $DashboardPath))) {
    Write-Host "SKIP  No dashboard folder at $(Split-Path -Parent $DashboardPath); env-status.json is not written."
}
if ($Action -eq 'stop') {
    Set-Content -LiteralPath $pauseFile -Value (Get-Date).ToString('o') -Encoding ASCII
    foreach ($mode in $modes) { Stop-Mode $mode }
    $records = Update-All $true $false
    Show-Status $records $true
    Write-Host 'PASS  Servers stopped and supervisor paused. Resume with -Action resume.'
    exit 0
}
if ($Action -eq 'start') {
    Remove-Item -LiteralPath $pauseFile -Force -ErrorAction SilentlyContinue
    $Action = 'ensure'
}

$paused = Test-Paused
if ($Action -eq 'status') {
    $records = Update-All $paused $false
    Show-Status $records $paused
    $up = @($records | Where-Object { $_.status -eq 'up' }).Count
    if ($up -eq $modes.Count) { exit 0 }
    exit 1
}
if ($Action -eq 'ensure') {
    $records = Update-All $paused $true
    Show-Status $records $paused
    $up = @($records | Where-Object { $_.status -eq 'up' }).Count
    if ($up -eq $modes.Count) { Write-Host "PASS  All $up environments are up."; exit 0 }
    Write-Host "FAIL  $up of $($modes.Count) environments are up."
    exit 1
}
if ($Action -eq 'watch') {
    Write-Host "WATCH  Servers 5080/5081/5082; status -> $DashboardPath; interval $Interval s."
    $last = ''
    while ($true) {
        try {
            $paused = Test-Paused
            $records = Update-All $paused $true
            $signature = ($records | ForEach-Object { "$($_.name):$($_.status)" }) -join ','
            if ($signature -ne $last) {
                Show-Status $records $paused
                $last = $signature
            }
            $up = @($records | Where-Object { $_.status -eq 'up' }).Count
            [Console]::Out.Flush()
        }
        catch {
            Write-Host "WARN  $($_.Exception.Message)"
        }
        Start-Sleep -Seconds $Interval
    }
}

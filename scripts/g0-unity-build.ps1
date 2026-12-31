# G0/v2 Unity build: builds the Windows standalone player and/or Android ARM64 APK via the real
# Unity Editor in batchmode, with optional Windows smoke launch (checks the player log for exceptions).
#   powershell -ExecutionPolicy Bypass -File scripts\g0-unity-build.ps1 [-Target Windows|Android|All] [-UnityVersion 6000.3.31f1] [-Smoke]
# Outputs go to <repo>\Builds\Windows\DominoRushTumble.exe and <repo>\Builds\Android\DominoRushTumble-arm64.apk (gitignored).
[CmdletBinding()]
param(
    [ValidateSet('Windows', 'Android', 'All')]
    [string]$Target = 'Windows',
    [string]$UnityVersion = '6000.3.31f1',
    [switch]$Smoke
)

$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path (Split-Path -Parent $PSScriptRoot)).Path
$Project = Join-Path $Root 'unity\DominoRushTumble'
$logDir = Join-Path $env:TEMP 'kilo'
if (-not (Test-Path -LiteralPath $logDir)) { New-Item -ItemType Directory -Path $logDir -Force | Out-Null }

$unityExe = "D:\Unity\Hub\Editor\$UnityVersion\Editor\Unity.exe"
if (-not (Test-Path -LiteralPath $unityExe)) {
    $unityCli = Get-Command unity -ErrorAction SilentlyContinue
    if ($unityCli) {
        $printed = & $unityCli.Source --no-banner install-path --get 2>$null | Out-String
        if ($printed -match '(?m)^path\t(.+)$') {
            $candidate = Join-Path $Matches[1].Trim() (Join-Path $UnityVersion 'Editor\Unity.exe')
            if (Test-Path -LiteralPath $candidate) { $unityExe = $candidate }
        }
    }
}

if (-not (Test-Path -LiteralPath $unityExe)) { Write-Host "FAIL  Unity $UnityVersion Editor not found."; exit 2 }
$failed = $false
$windowsExe = Join-Path $Root 'Builds\Windows\DominoRushTumble.exe'
$androidApk = Join-Path $Root 'Builds\Android\DominoRushTumble-arm64.apk'

function Invoke-UnityBuild([string]$Method, [string]$LogName) {
    $log = Join-Path $logDir $LogName
    Remove-Item -LiteralPath $log -ErrorAction SilentlyContinue
    $args = @('-batchmode', '-quit', '-projectPath', "`"$Project`"", '-executeMethod', $Method, '-logFile', "`"$log`"")
    $proc = Start-Process -FilePath $unityExe -ArgumentList $args -Wait -PassThru -WindowStyle Hidden
    $code = $proc.ExitCode
    if ($code -ne 0) { Write-Host "FAIL  $Method exited $code (log $log)"; return $false }
    if (-not (Select-String -LiteralPath $log -Pattern 'GameLauncher: (Windows|Android).*build OK' -Quiet)) { Write-Host "FAIL  $Method did not log success (log $log)"; return $false }
    return $true
}

if ($Target -eq 'Windows' -or $Target -eq 'All') {
    Write-Host '=== Building Windows standalone player ==='
    if (-not (Invoke-UnityBuild 'GameLauncher.BuildWindowsPlayer' 'unity-build-windows.log')) { $failed = $true }
    elseif (-not (Test-Path -LiteralPath $windowsExe)) { Write-Host "FAIL  Windows player missing at $windowsExe"; $failed = $true }
    else { Write-Host ("PASS  Windows player: {0} ({1:N0} bytes)" -f $windowsExe, (Get-Item -LiteralPath $windowsExe).Length) }
}

if ($Target -eq 'Android' -or $Target -eq 'All') {
    Write-Host '=== Building Android ARM64 APK ==='
    if (-not (Invoke-UnityBuild 'GameLauncher.BuildAndroidArm64' 'unity-build-android.log')) { $failed = $true }
    elseif (-not (Test-Path -LiteralPath $androidApk)) { Write-Host "FAIL  Android APK missing at $androidApk"; $failed = $true }
    else { Write-Host ("PASS  Android ARM64 APK: {0} ({1:N0} bytes)" -f $androidApk, (Get-Item -LiteralPath $androidApk).Length) }
}

if ($Smoke -and (Test-Path -LiteralPath $windowsExe)) {
    Write-Host '=== Windows player smoke launch ==='
    $playerLog = Join-Path $logDir 'unity-player-smoke.log'
    Remove-Item -LiteralPath $playerLog -ErrorAction SilentlyContinue
    $proc = Start-Process -FilePath $windowsExe -ArgumentList @('-screen-fullscreen', '0', '-screen-width', '540', '-screen-height', '960', '-logFile', $playerLog) -PassThru
    Start-Sleep -Seconds 10
    if (-not $proc.HasExited) { $proc | Stop-Process -Force }
    Start-Sleep -Milliseconds 500
    if (-not (Test-Path -LiteralPath $playerLog)) { Write-Host 'FAIL  player log was not written'; $failed = $true }
    else {
        $exceptions = Select-String -LiteralPath $playerLog -Pattern '(?i)exception|nullreference|couldn''t find the required resources' -ErrorAction SilentlyContinue
        if ($exceptions) {
            Write-Host 'FAIL  player log contains exceptions:'
            $exceptions | Select-Object -First 12 | ForEach-Object { Write-Host ('  ' + $_.Line) }
            $failed = $true
        } else {
            Write-Host "PASS  Windows player ran for 10s with no exceptions (log $playerLog)"
        }
    }
}

if ($failed) { Write-Host 'Unity build: FAILED.'; exit 1 }
Write-Host 'Unity build: all requested targets passed.'
exit 0

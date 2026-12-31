# G0 UI screenshot gallery for the "Royal Storybook" skin.
#   powershell -ExecutionPolicy Bypass -File scripts\g0-ui-shots.ps1 [-OutDir shots] [-Only name1,name2] [-SkipBuild]
[CmdletBinding()]
param(
    [string]$OutDir = 'artifacts\ui-shots',
    [string]$Only = '',
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path (Split-Path -Parent $PSScriptRoot)).Path
$exe = Join-Path $Root 'Builds\Windows\DominoRushTumble.exe'
if (-not $SkipBuild) {
    powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'g0-unity-build.ps1') -Target Windows | Out-Host
}
if (-not (Test-Path -LiteralPath $exe)) { Write-Host "FAIL  missing $exe"; exit 2 }
$out = Join-Path $Root $OutDir
New-Item -ItemType Directory -Path $out -Force | Out-Null

# name, width, height, extra args
$gallery = @(
    @('home-1080', 1080, 1920, @()),
    @('home-540', 540, 960, @()),
    @('home-390', 390, 844, @()),
    @('home-320', 320, 568, @()),
    @('home-tablet', 820, 1180, @()),
    @('push-1080', 1080, 1920, @('-shotPush')),
    @('hub-1080', 1080, 1920, @('-shotSheet', 'hub')),
    @('raid-1080', 1080, 1920, @('-shotSheet', 'raid')),
    @('album-1080', 1080, 1920, @('-shotSheet', 'album')),
    @('quests-1080', 1080, 1920, @('-shotSheet', 'quests')),
    @('events-1080', 1080, 1920, @('-shotSheet', 'events')),
    @('pass-1080', 1080, 1920, @('-shotSheet', 'pass')),
    @('shop-1080', 1080, 1920, @('-shotSheet', 'shop')),
    @('guild-1080', 1080, 1920, @('-shotSheet', 'guild')),
    @('league-1080', 1080, 1920, @('-shotSheet', 'league')),
    @('awards-1080', 1080, 1920, @('-shotSheet', 'awards')),
    @('world-1080', 1080, 1920, @('-shotSheet', 'world')),
    @('how-1080', 1080, 1920, @('-shotSheet', 'how')),
    @('settings-1080', 1080, 1920, @('-shotSheet', 'settings')),
    @('dev-1080', 1080, 1920, @('-shotSheet', 'dev')),
    @('quests-390', 390, 844, @('-shotSheet', 'quests')),
    @('shop-390', 390, 844, @('-shotSheet', 'shop')),
    @('settings-390', 390, 844, @('-shotSheet', 'settings')),
    @('album-390', 390, 844, @('-shotSheet', 'album')),
    @('build-select-1080', 1080, 1920, @('-shotBuildSelect')),
    @('build-level-1080', 1080, 1920, @('-shotBuildLevel', 'sv-01')),
    @('build-auto-1080', 1080, 1920, @('-shotBuildLevel', 'sv-01', '-shotBuildAuto')),
    @('build-topple-1080', 1080, 1920, @('-shotBuildLevel', 'sv-01', '-shotBuildAuto', '-shotBuildTopple')),
    @('build-codex-1080', 1080, 1920, @('-shotBuildCodex')),
    @('build-select-390', 390, 844, @('-shotBuildSelect')),
    @('build-level-390', 390, 844, @('-shotBuildLevel', 'sv-01')),
    @('world0-1080', 1080, 1920, @('-shotWorld', '0')),
    @('world1-1080', 1080, 1920, @('-shotWorld', '1')),
    @('world2-1080', 1080, 1920, @('-shotWorld', '2')),
    @('world3-1080', 1080, 1920, @('-shotWorld', '3')),
    @('world4-1080', 1080, 1920, @('-shotWorld', '4')),
    @('world5-1080', 1080, 1920, @('-shotWorld', '5'))
)
$filter = @()
if ($Only -ne '') { $filter = $Only.Split(',') | ForEach-Object { $_.Trim() } }
$failed = 0
$lines = New-Object System.Collections.Generic.List[string]
foreach ($entry in $gallery) {
    $name = $entry[0]
    if ($filter.Count -gt 0 -and ($filter -notcontains $name)) { continue }
    $w = $entry[1]; $h = $entry[2]; $extra = $entry[3]
    $shot = Join-Path $out ($name + '.png')
    if (Test-Path -LiteralPath $shot) { Remove-Item -LiteralPath $shot -Force }
    $argList = @('-screen-fullscreen', '0', '-screen-width', '960', '-screen-height', '720', '-logFile', (Join-Path $env:TEMP ("kilo\ui-shot-" + $name + ".log")), '-shotPath', $shot, '-shotDelay', '1.2', '-shotWidth', "$w", '-shotHeight', "$h") + $extra
    $proc = Start-Process -FilePath $exe -ArgumentList $argList -PassThru
    $deadline = (Get-Date).AddSeconds(90)
    while (-not $proc.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    if (-not $proc.HasExited) { try { $proc.Kill() } catch { } }
    if (Test-Path -LiteralPath $shot) {
        Write-Host ("PASS  " + $name)
        $lines.Add($name + "`t" + $w + "x" + $h + "`tPASS")
    } else {
        Write-Host ("FAIL  " + $name)
        $lines.Add($name + "`t" + $w + "x" + $h + "`tFAIL")
        $failed++
    }
}
$lines | Set-Content -LiteralPath (Join-Path $out 'manifest.tsv') -Encoding UTF8
Write-Host ("UI shots complete: " + ($lines.Count - $failed) + "/" + $lines.Count)
if ($failed -gt 0) { exit 1 }





# Repeatable, read-only browser capture of the running game, for the preview-first delivery loop.
#
#   powershell -ExecutionPolicy Bypass -File scripts\preview-shots.ps1 -BaseUrl http://localhost:5081
#
# Captures the named screens at a phone and a desktop width with installed Microsoft Edge (headless),
# writes flat preview-<stamp>-<screen>-<width>.png files plus preview-<stamp>.json into the dashboard
# folder (C:\DominoRush\progress, or DOMINORUSH_PROGRESS; serve.ps1 serves top-level files only), and keeps the newest three sets.
#
# The run is GET-only: it opens the home page and read-only feature sheets and never presses PLACE,
# TOPPLE or a dev action, so game data is not touched. Screens that need a mutation or an attack
# session (topple mid/finale, timing game) are skipped with a message.
[CmdletBinding()]
param(
    [string]$BaseUrl = 'http://localhost:5081',
    [string]$Root = '',
    [string]$OutputDirectory = $(if ($env:DOMINORUSH_PROGRESS) { $env:DOMINORUSH_PROGRESS } else { 'C:\DominoRush\progress' }),
    [int]$Keep = 3,
    [int]$Port = 9333
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$BaseUrl = $BaseUrl.TrimEnd('/')
if ($Keep -lt 1) { Write-Host 'FAIL  -Keep must be at least 1.'; exit 1 }
if (-not $PSBoundParameters.ContainsKey('OutputDirectory') -and -not (Test-Path -LiteralPath $OutputDirectory -PathType Container)) {
    Write-Host "FAIL  No dashboard folder at $OutputDirectory; nothing was captured. Pass -OutputDirectory or set DOMINORUSH_PROGRESS."
    exit 1
}
$Invariant = [System.Globalization.CultureInfo]::InvariantCulture

function Find-Edge {
    if ($env:DOMINORUSH_EDGE) {
        if (Test-Path -LiteralPath $env:DOMINORUSH_EDGE -PathType Leaf) { return $env:DOMINORUSH_EDGE }
        throw "DOMINORUSH_EDGE points at a missing file: $env:DOMINORUSH_EDGE"
    }
    foreach ($candidate in @(
            'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',
            'C:\Program Files\Microsoft\Edge\Application\msedge.exe')) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    throw 'Microsoft Edge was not found. Install it or set DOMINORUSH_EDGE to msedge.exe.'
}

try { $edge = Find-Edge } catch { Write-Host "FAIL  $($_.Exception.Message)"; exit 1 }

# The server must answer before any capture; a missing feed is a clear failure, not a silent empty set.
try {
    $health = Invoke-RestMethod -Uri "$BaseUrl/api/v1/health" -Method Get -TimeoutSec 5 -UseBasicParsing
    Write-Host "PASS  Server $BaseUrl (version $($health.version), config $($health.configVersion))"
}
catch {
    Write-Host "FAIL  Server is unreachable at $BaseUrl/api/v1/health. Start it with start-all.cmd first."
    Write-Host "      $($_.Exception.Message)"
    exit 1
}

$portName = ([Uri]$BaseUrl).Port
$mode = switch ($portName) { 5080 { 'production' } 5081 { 'dev' } 5082 { 'pilot' } default { 'custom' } }
$stamp = (Get-Date).ToString('yyyyMMdd-HHmmss', $Invariant)
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ("dominorush-preview-" + $stamp)
$userData = Join-Path $tempRoot 'edge-profile'
New-Item -ItemType Directory -Path $userData -Force | Out-Null

$screens = @(
    @{ Name = 'home'; Url = '/?source=screenshot'; Feature = ''; Note = '' },
    @{ Name = 'season'; Url = '/?source=screenshot'; Feature = 'season'; Note = '' },
    @{ Name = 'daily-gift'; Url = '/?source=screenshot'; Feature = 'daily'; Note = '' },
    @{ Name = 'empire'; Url = '/?source=screenshot'; Feature = 'empire'; Note = '' },
    @{ Name = 'battle'; Url = '/?source=screenshot'; Feature = 'battle'; Note = '' },
    @{ Name = 'machine'; Url = '/?source=screenshot'; Feature = 'machine'; Note = '' },
    @{ Name = 'merge-island'; Url = '/?source=screenshot'; Feature = 'side-games'; Note = '' },
    @{ Name = 'lab-showcase'; Url = '/lab.html?view=showcase&env=frozen-kingdom&quality=high&demo=attack&at=900'; Feature = ''; Note = '' },
    @{ Name = 'lab-topple'; Url = '/lab.html?view=showcase&env=frozen-kingdom&quality=high&demo=topple&at=900'; Feature = ''; Note = '' },
    @{ Name = 'lab-powers'; Url = '/lab.html?view=showcase&quality=high&demo=powers&at=900'; Feature = ''; Note = '' }
)
$skipped = @(
    @{ Name = 'topple-mid'; Reason = 'needs a live PLACE/TOPPLE mutation; the harness is read-only' },
    @{ Name = 'topple-finale'; Reason = 'needs a live TOPPLE mutation; capture from lab.html?demo=topple in a manual review' },
    @{ Name = 'battle-timing'; Reason = 'needs an attack session; open it from a manual review' }
)
$widths = @(
    @{ Label = '390'; Width = 390; Height = 844 },
    @{ Label = '1280'; Width = 1280; Height = 900 }
)

# Read-only guard: remember the game data tree so a capture that mutated it is visible in the log.
$dataPath = switch ($mode) {
    'production' { Join-Path $Root 'data' }
    'dev' { Join-Path $Root 'data\dev' }
    'pilot' { Join-Path $Root 'data\pilot' }
    default { '' }
}
function Get-TreeStamp([string]$Path) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return 'absent' }
    $files = @(Get-ChildItem -LiteralPath $Path -Recurse -File -ErrorAction SilentlyContinue)
    $latest = ($files | Measure-Object -Property LastWriteTimeUtc -Maximum).Maximum
    return ('{0}|{1}' -f $files.Count, $latest)
}
$dataStampBefore = Get-TreeStamp $dataPath

# --- Edge and DevTools ------------------------------------------------------
$process = Start-Process -FilePath $edge -PassThru -ArgumentList @(
    '--headless', '--disable-gpu', '--hide-scrollbars', '--no-first-run', '--no-default-browser-check',
    "--remote-debugging-port=$Port", '--remote-allow-origins=*', "--user-data-dir=$userData", 'about:blank')
$ws = $null
try {
    $deadline = (Get-Date).AddSeconds(20)
    $page = $null
    while ((Get-Date) -lt $deadline) {
        try {
            $targets = Invoke-RestMethod -Uri "http://127.0.0.1:$Port/json/list" -TimeoutSec 2 -UseBasicParsing
            $pageTargets = @($targets | Where-Object { $_.type -eq 'page' })
            if ($pageTargets.Count -gt 0) {
                $page = $pageTargets[0]
                break
            }
        }
        catch { }
        Start-Sleep -Milliseconds 250
    }
    if ($null -eq $page) { throw 'Edge DevTools did not expose a page target.' }
    $socketUrl = [string]$page.webSocketDebuggerUrl
    if (-not $socketUrl) { throw 'Edge DevTools returned a page target without a WebSocket URL.' }
    # Edge may advertise localhost; connect over IPv4 explicitly so a ::1-first resolver does not fail.
    $webSocketScheme = 'w' + 's://'
    $socketUrl = $socketUrl.Replace($webSocketScheme + 'localhost:', $webSocketScheme + '127.0.0.1:')

    $ws = New-Object System.Net.WebSockets.ClientWebSocket
    # Loopback DevTools must not go through a system proxy.
    $ws.Options.Proxy = New-Object System.Net.WebProxy
    $connect = $ws.ConnectAsync([Uri]$socketUrl, [Threading.CancellationToken]::None)
    try {
        if (-not $connect.Wait(10000)) { throw 'Timed out connecting to Edge DevTools.' }
    }
    catch {
        $inner = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message }
        throw "Could not connect to Edge DevTools: $inner"
    }

    $script:cdpId = 0
    function Receive-Cdp {
        $buffer = New-Object byte[] 65536
        $stream = New-Object System.IO.MemoryStream
        do {
            $segment = New-Object 'System.ArraySegment[byte]' -ArgumentList @(, $buffer)
            $result = $ws.ReceiveAsync($segment, [Threading.CancellationToken]::None).Result
            if ($result.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Close) { throw 'Edge DevTools closed the connection.' }
            $stream.Write($buffer, 0, $result.Count)
        } while (-not $result.EndOfMessage)
        $text = [Text.Encoding]::UTF8.GetString($stream.ToArray())
        $stream.Dispose()
        return ($text | ConvertFrom-Json)
    }

    function Send-Cdp([string]$Method, $Params) {
        $script:cdpId++
        $id = $script:cdpId
        $message = @{ id = $id; method = $Method; params = $Params } | ConvertTo-Json -Depth 10 -Compress
        $bytes = [Text.Encoding]::UTF8.GetBytes($message)
        $segment = New-Object 'System.ArraySegment[byte]' -ArgumentList @(, $bytes)
        $ws.SendAsync($segment, [System.Net.WebSockets.WebSocketMessageType]::Text, $true, [Threading.CancellationToken]::None).Wait()
        while ($true) {
            $response = Receive-Cdp
            if ($response.id -eq $id) {
                if ($response.error) { throw ("DevTools {0} failed: {1}" -f $Method, $response.error.message) }
                return $response.result
            }
        }
    }

    function Invoke-Js([string]$Expression) {
        $result = Send-Cdp 'Runtime.evaluate' @{ expression = $Expression; awaitPromise = $true; returnByValue = $true }
        if ($result.exceptionDetails) {
            throw ("Page script failed: " + $result.exceptionDetails.text)
        }
        return $result.result.value
    }

    function Wait-For([string]$Condition, [int]$TimeoutMs = 9000) {
        $expression = "new Promise((resolve) => { const end = Date.now() + $TimeoutMs; const tick = () => { try { if ($Condition) { return resolve(true); } } catch (e) {} if (Date.now() > end) { return resolve(false); } setTimeout(tick, 100); }; tick(); })"
        return [bool](Invoke-Js $expression)
    }

    Send-Cdp 'Page.enable' @{} | Out-Null
    Send-Cdp 'Runtime.enable' @{} | Out-Null

    $captured = New-Object System.Collections.Generic.List[object]
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

    foreach ($viewport in $widths) {
        Send-Cdp 'Emulation.setDeviceMetricsOverride' @{ width = $viewport.Width; height = $viewport.Height; deviceScaleFactor = 1; mobile = ($viewport.Width -lt 600) } | Out-Null
        foreach ($screen in $screens) {
            $url = $BaseUrl + $screen.Url
            Send-Cdp 'Page.navigate' @{ url = $url } | Out-Null
            $readyCondition = if ($screen.Url -like '/lab.html*') {
                "document.readyState === 'complete' && document.querySelector('#lab-types') !== null && document.querySelector('#lab-types').children.length > 0"
            }
            else {
                "document.readyState === 'complete' && document.querySelector('#place-button') !== null"
            }
            $ready = Wait-For $readyCondition 12000
            if (-not $ready) { Wait-For "document.readyState === 'complete'" 3000 | Out-Null }
            Start-Sleep -Milliseconds 400

            $ok = $true
            if ($screen.Feature) {
                $selector = "[data-feature=\`"$($screen.Feature)\`"]"
                $click = "new Promise((resolve) => { const end = Date.now() + 8000; const tick = () => { const b = document.querySelector('$selector'); if (b && !b.hidden) { b.click(); return setTimeout(() => resolve(true), 700); } if (Date.now() > end) { return resolve(false); } setTimeout(tick, 100); }; tick(); })"
                $ok = [bool](Invoke-Js $click)
                if (-not $ok) {
                    Write-Host "SKIP  $($screen.Name) at $($viewport.Label) px: feature is not offered by this server."
                    continue
                }
            }
            Start-Sleep -Milliseconds 500

            $shot = Send-Cdp 'Page.captureScreenshot' @{ format = 'png'; fromSurface = $true; captureBeyondViewport = $false }
            $file = "preview-$stamp-$($screen.Name)-$($viewport.Label).png"
            $path = Join-Path $OutputDirectory $file
            [IO.File]::WriteAllBytes($path, [Convert]::FromBase64String($shot.data))
            $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
            $captured.Add([ordered]@{
                name   = $screen.Name
                width  = $viewport.Width
                file   = $file
                sha256 = $hash
            })
            Write-Host "PASS  $($screen.Name) at $($viewport.Label) px -> $file"
        }
    }

    foreach ($skip in $skipped) {
        Write-Host "SKIP  $($skip.Name): $($skip.Reason)"
    }

    if ($captured.Count -eq 0) { throw 'No screens were captured.' }

    $manifest = [ordered]@{
        schemaVersion   = 1
        capturedAt      = (Get-Date).ToString('yyyy-MM-ddTHH:mm:sszzz', $Invariant)
        baseUrl         = $BaseUrl
        mode            = $mode
        productVersion  = [string]$health.version
        configVersion   = [string]$health.configVersion
        widths          = @($widths | ForEach-Object { $_.Width })
        screens         = $captured
        skipped         = @($skipped | ForEach-Object { [ordered]@{ name = $_.Name; reason = $_.Reason } })
    }
    $manifestName = "preview-$stamp.json"
    $manifestPath = Join-Path $OutputDirectory $manifestName
    [IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 8), (New-Object Text.UTF8Encoding($false)))
    $manifestHash = (Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $manifestMtime = (Get-Item -LiteralPath $manifestPath).LastWriteTime.ToString('yyyy-MM-ddTHH:mm:sszzz', $Invariant)
    Write-Host "PASS  Manifest $manifestName ($($captured.Count) screens, mtime $manifestMtime, sha256 $manifestHash)"

    # Keep only the newest -Keep sets; the gallery reads only files that still exist.
    $sets = @(Get-ChildItem -LiteralPath $OutputDirectory -File | Where-Object { $_.Name -match '^preview-(\d{8}-\d{6})' } |
        ForEach-Object { [regex]::Match($_.Name, '^preview-(\d{8}-\d{6})').Groups[1].Value } | Sort-Object -Unique -Descending)
    $pruned = 0
    for ($i = $Keep; $i -lt $sets.Count; $i++) {
        $old = "preview-" + $sets[$i]
        foreach ($file in @(Get-ChildItem -LiteralPath $OutputDirectory -File -Filter "$old*")) {
            Remove-Item -LiteralPath $file.FullName -Force
            $pruned++
        }
    }
    if ($pruned -gt 0) { Write-Host "PASS  Pruned $pruned file(s); kept the newest $Keep sets." }
    $dataStampAfter = Get-TreeStamp $dataPath
    if ($dataPath) {
        if ($dataStampAfter -eq $dataStampBefore) { Write-Host "PASS  Game data unchanged: $dataPath" }
        else { Write-Host "WARN  Game data changed during capture: $dataPath ($dataStampBefore -> $dataStampAfter)" }
    }
    Write-Host "PASS  Preview set $stamp in $OutputDirectory ($($captured.Count) PNG files)."
    exit 0
}
catch {
    Write-Host "FAIL  $($_.Exception.Message)"
    exit 1
}
finally {
    if ($null -ne $ws) {
        try { $ws.Dispose() } catch { }
    }
    if ($null -ne $process) {
        try { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue } catch { }
    }
    Start-Sleep -Milliseconds 300
    try { Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue } catch { }
}

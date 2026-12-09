# Shows whether the local live-testing servers are up and healthy.
#   powershell -ExecutionPolicy Bypass -File scripts\local-status.ps1
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$statePath = Join-Path $root '.local-servers\servers.json'
$known = @(
    [pscustomobject]@{ name = 'production'; port = 5080; url = 'http://localhost:5080/'; devPanel = $null },
    [pscustomobject]@{ name = 'dev'; port = 5081; url = 'http://localhost:5081/'; devPanel = 'http://localhost:5081/dev/' },
    [pscustomobject]@{ name = 'pilot'; port = 5082; url = 'http://localhost:5082/'; devPanel = $null }
)

if (Test-Path $statePath) {
    $state = Get-Content -LiteralPath $statePath -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($record in @($state)) {
        $knownItem = $known | Where-Object { $_.name -eq $record.name } | Select-Object -First 1
        if ($knownItem) { $knownItem.port = [int]$record.port; $knownItem.url = [string]$record.url }
    }
}

$rows = foreach ($mode in $known) {
    $listener = Get-NetTCPConnection -LocalPort $mode.port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $listener) {
        [pscustomobject]@{ Mode = $mode.name; Status = 'down'; Version = ''; Config = ''; Url = $mode.url; DevPanel = $mode.devPanel }
        continue
    }

    try {
        $port = $mode.port
        $health = Invoke-RestMethod -Uri "http://localhost:$port/api/v1/health" -TimeoutSec 3
        [pscustomobject]@{ Mode = $mode.name; Status = 'up'; Version = $health.version; Config = $health.configVersion; Url = $mode.url; DevPanel = $mode.devPanel }
    }
    catch {
        [pscustomobject]@{ Mode = $mode.name; Status = 'not responding'; Version = ''; Config = ''; Url = $mode.url; DevPanel = $mode.devPanel }
    }
}

$rows | Format-Table -AutoSize

# Rebuilds the DEV sandbox config (config\dev\game-config.dev.json) from the active production config.
#
# The sandbox is a fork: its own value edits and its own player data are kept. This script is for a
# structural change, such as a new core (v15 line), so DEV shows the same features as production.
# The dev server detects the new file and resets the dev player on the next start.
#
#   powershell -ExecutionPolicy Bypass -File scripts\sync-dev-config.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\sync-dev-config.ps1 -Version v15
[CmdletBinding()]
param(
    [string]$Version = ''
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'offline-env.ps1')
$root = $global:DominoRushRoot
$configDir = Join-Path $root 'config'
$target = Join-Path $configDir 'dev\game-config.dev.json'

function Read-Version([string]$path) {
    try {
        $document = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
        if ($document.configVersion -is [string] -and $document.configVersion.Length -gt 0) {
            return $document.configVersion
        }
    }
    catch {
        return $null
    }
    return $null
}

if (-not $Version) {
    # Same order as FileGameConfigProvider: shortest version string first, then ordinal.
    $installed = foreach ($file in Get-ChildItem -LiteralPath $configDir -File -Filter 'game-config.*.json') {
        if ($file.Name -eq 'game-config.schema.json') { continue }
        $version = Read-Version $file.FullName
        if ($version) { [pscustomobject]@{ Version = $version; Path = $file.FullName } }
    }
    if (-not $installed) { throw "No installed game config found in $configDir." }
    $Version = ($installed | Sort-Object @{ Expression = { $_.Version.Length } }, @{ Expression = { $_.Version } } | Select-Object -Last 1).Version
}

$source = Join-Path $configDir "game-config.$Version.json"
if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
    throw "The production config '$Version' was not found at $source."
}

$json = [IO.File]::ReadAllText($source)
$updated = [regex]::Replace($json, '("configVersion"\s*:\s*")[^"]+(")', '${1}dev${2}', 1)
try {
    $relabelled = $updated | ConvertFrom-Json
}
catch {
    throw "The relabelled dev config is not valid JSON: $($_.Exception.Message)"
}
if ($updated -eq $json -or $relabelled.configVersion -ne 'dev') {
    throw "The configVersion field could not be relabelled in $source."
}

# A backup is made only when the current file is replaced; the dev panel keeps its own .bak files too.
if (Test-Path -LiteralPath $target -PathType Leaf) {
    Copy-Item -LiteralPath $target -Destination ($target + '.sync.bak') -Force
}

[IO.File]::WriteAllText($target, $updated, (New-Object Text.UTF8Encoding($false)))
$node = Get-Content -LiteralPath $target -Raw | ConvertFrom-Json
$core = if ($node.core -and $node.core.mode) { $node.core.mode } else { 'sequence' }
Write-Host "PASS  DEV config rebuilt from production '$Version' -> $target (version 'dev', core '$core')."
Write-Host "      Restart DEV (start-all.cmd) so the sandbox loads it and resets the dev player."

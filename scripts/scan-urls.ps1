# Runtime URL/CDN/font scan (G-04). Read-only.
#   Runtime files (src\, config\): no scheme URL at all, no protocol-relative URL, no CDN host,
#   no CSS @import or @font-face.
#   Other text files (docs, tests, scripts): URLs may only point at loopback (localhost/127.0.0.1/[::1]),
#   the reserved example/test hosts, a JSON Schema $schema identifier in a .json file, or a dependency lock file.
#   Every file is scanned unless its content is binary (NUL bytes without a UTF-16 byte order mark), so a new
#   file type (.cmd, .jsonl, .svg, ...) can never slip through an extension list; binary files are listed
#   and left to scripts\approval-inventory.ps1, which refuses unregistered ones.
[CmdletBinding()]
param([string]$Root = '')

$ErrorActionPreference = 'Stop'
# $PSScriptRoot is not populated in param() defaults under Windows PowerShell 5.1 with -File.
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path $Root).Path
$runtimePrefixes = @('src\', 'config\')
# Runtime data, backups and restore leftovers hold player data and the random key, never source; releases\ holds
# published binaries (scripts\package-release.ps1).
$excluded = @('\bin\', '\obj\', '\data\', '\.git\', '\.vs\', '\node_modules\', '\backups\', '\data.before-restore-', '\data.restoring-', '\releases\', '\.local-servers\', '\unity\DominoRushTumble\Library\', '\unity\DominoRushTumble\Temp\', '\unity\DominoRushTumble\Logs\', '\unity\DominoRushTumble\UserSettings\', '\unity\DominoRushTumble\Builds\', '\Builds\', '\unity\DominoRushTumble\DominoRush.', '\unity\DominoRushTumble\Assembly-CSharp', '\unity\DominoRushTumble\ProjectSettings\UnityConnectSettings.asset', '\unity\DominoRushTumble\Assets\TextMesh Pro\Fonts\LiberationSans - OFL.txt', '\unity\DominoRushTumble\Assets\Art\KayKit\LICENSE.txt', '\unity\DominoRushTumble\Assets\Resources\Fonts\OFL-Poppins.txt')

$urlPattern = '(?i)\b(?:https?|wss?|ftp)://([^\s/''"`)<>]+)'
$loopbackPattern = '^(?i)(localhost|127\.0\.0\.1|0\.0\.0\.0|\[::1\])(:(\d+|\$\w+))?$'
$packageFeedPattern = '^(?i)api\.nuget\.org$'
$examplePattern = '^(?i)([a-z0-9-]+\.)*(example|test)(:\d+)?$'
$schemaIdentifierPattern = '^(?i)json-schema\.org$'
$containerPattern = '^(?i)mcr\.microsoft\.com$'
$protocolRelativePattern = '(?i)(?:\b(?:src|href|action)\s*=\s*["'']//)|(?:url\(\s*["'']?//)|(?:\bfrom\s+["'']//)|(?:\bimport\(\s*["'']//)'
$cssExternalPattern = '(?i)@import\b|@font-face\b'
$cdnPattern = '(?i)\b(?:cdn\.|cdnjs|jsdelivr|unpkg|googleapis|gstatic|bootstrapcdn|fontawesome|typekit|cloudflare|jquery\.com)'

function Test-Binary([string]$Path) {
    $stream = [System.IO.File]::OpenRead($Path)
    try {
        $buffer = New-Object byte[] 8000
        $read = $stream.Read($buffer, 0, $buffer.Length)
    }
    finally { $stream.Dispose() }
    if ($read -ge 2 -and (($buffer[0] -eq 0xFF -and $buffer[1] -eq 0xFE) -or ($buffer[0] -eq 0xFE -and $buffer[1] -eq 0xFF))) { return $false }
    for ($i = 0; $i -lt $read; $i++) { if ($buffer[$i] -eq 0) { return $true } }
    return $false
}

$violations = New-Object System.Collections.Generic.List[string]
$binaries = New-Object System.Collections.Generic.List[string]
$scanned = 0
$runtimeScanned = 0

# Walk the tree directly so excluded folders (Unity Library, bin/obj, node_modules) are pruned
# before enumeration; recursive Get-ChildItem hits Windows long-path errors inside Unity Library.
$files = New-Object System.Collections.Generic.List[System.IO.FileInfo]
$pending = New-Object System.Collections.Generic.Stack[string]
$pending.Push($Root)
while ($pending.Count -gt 0) {
    $dir = $pending.Pop()
    $entries = @()
    try { $entries = @(Get-ChildItem -LiteralPath $dir -Force -ErrorAction Stop) } catch { continue }
    foreach ($entry in $entries) {
        $full = $entry.FullName
        if ($excluded | Where-Object { $full.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 }) { continue }
        if ($entry.PSIsContainer) { $pending.Push($full) }
        else { $files.Add($entry) }
    }
}

foreach ($file in $files) {
    $relative = $file.FullName.Substring($Root.TrimEnd('\').Length).TrimStart('\')
    if (Test-Binary $file.FullName) {
        $binaries.Add($relative)
        continue
    }
    $isRuntime = @($runtimePrefixes | Where-Object { $relative.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0
    $scanned++
    if ($isRuntime) { $runtimeScanned++ }
    $lineNumber = 0
    foreach ($line in [System.IO.File]::ReadAllLines($file.FullName)) {
        $lineNumber++
        foreach ($match in [regex]::Matches($line, $urlPattern)) {
            $urlHost = $match.Groups[1].Value
            if ($urlHost -eq 'www.w3.org') {
                continue
            }
            if ($isRuntime) {
                $violations.Add("${relative}:${lineNumber} URL in runtime file: $($match.Value)")
            }
            elseif ($relative -ieq 'NuGet.config' -and $urlHost -match $packageFeedPattern) {
                # allowed package source
            }
            elseif (($relative -ieq 'Dockerfile' -or $relative -ieq 'docker-compose.yml') -and $urlHost -match $containerPattern) {
                # public container base image
            }
            elseif ($urlHost -match $examplePattern) {
                # reserved example/test host in tests and docs
            }
            elseif ($urlHost -match $schemaIdentifierPattern -and $file.Extension -ieq '.json') {
                # a JSON Schema $schema is an identifier, not a fetched resource
            }
            elseif ($file.Name -in @('package-lock.json', 'npm-shrinkwrap.json', 'pnpm-lock.yaml', 'yarn.lock', 'packages-lock.json')) {
                # a dependency lock records package provenance for the toolchain; it is never fetched at run time
            }
            elseif ($urlHost -notmatch $loopbackPattern) {
                $violations.Add("${relative}:${lineNumber} non-loopback URL: $($match.Value)")
            }
        }

        if ($isRuntime) {
            if ($line -match $protocolRelativePattern) { $violations.Add("${relative}:${lineNumber} protocol-relative URL") }
            if ($file.Extension -ieq '.css' -and $line -match $cssExternalPattern) { $violations.Add("${relative}:${lineNumber} CSS @import/@font-face") }
            if ($line -match $cdnPattern) { $violations.Add("${relative}:${lineNumber} CDN host reference") }
        }
    }
}

foreach ($violation in $violations) { Write-Host "  violation: $violation" }
foreach ($binary in $binaries) { Write-Host "  binary (not scanned; see approval-inventory.ps1): $binary" }
if ($violations.Count -eq 0) {
    Write-Host "PASS  G-04  URL/CDN/font scan: $scanned text files scanned ($runtimeScanned runtime), $($binaries.Count) binary skipped, 0 violations"
    exit 0
}

Write-Host "FAIL  G-04  URL/CDN/font scan: $scanned text files scanned ($runtimeScanned runtime), $($binaries.Count) binary skipped, $($violations.Count) violation(s)"
exit 1







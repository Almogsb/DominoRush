# Dependency and hygiene inventory.
# Development is open-world since 2026-12-09: public packages, tools and services are allowed
# under their own licenses, so this script no longer gates on internal approvals.
# It verifies that the pinned SDK is installed and the repository carries no secrets or
# runtime data, and it reports the dependency surface for review.
#   powershell -ExecutionPolicy Bypass -File scripts\approval-inventory.ps1 [-AfterBuild]
[CmdletBinding()]
param(
    [string]$Root = '',
    [switch]$AfterBuild
)

$ErrorActionPreference = 'Stop'
# $PSScriptRoot is not populated in param() defaults under Windows PowerShell 5.1 with -File.
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path $Root).Path
$results = New-Object System.Collections.Generic.List[object]
# Runtime data, backups and restore leftovers hold player data and the random key, never source;
# releases\ holds published binaries.
$excluded = @('\bin\', '\obj\', '\data\', '\.git\', '\.vs\', '\node_modules\', '\backups\', '\data.before-restore-', '\data.restoring-', '\releases\', '\.local-servers\', '\unity\DominoRushTumble\Library\', '\unity\DominoRushTumble\Temp\', '\unity\DominoRushTumble\Logs\', '\unity\DominoRushTumble\UserSettings\', '\unity\DominoRushTumble\Builds\', '\Builds\', '\unity\DominoRushTumble\DominoRush.', '\unity\DominoRushTumble\Assembly-CSharp', '\unity\DominoRushTumble\ProjectSettings\UnityConnectSettings.asset')

function Add-Result([string]$Id, [bool]$Passed, [string]$Detail) {
    $results.Add([pscustomobject]@{ Id = $Id; Passed = $Passed; Detail = $Detail })
}

function Get-RepoFiles {
    $result = New-Object System.Collections.Generic.List[System.IO.FileInfo]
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
            else { $result.Add($entry) }
        }
    }
    return $result
}

# Binary content (NUL bytes without a UTF-16 byte order mark) whatever the file extension is.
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

$files = @(Get-RepoFiles)

# DEP-01: the SDK pinned by global.json is installed.
$global = Get-Content (Join-Path $Root 'global.json') -Raw | ConvertFrom-Json
$sdk = [string]$global.sdk.version
$sdkPath = (& dotnet --list-sdks | Where-Object { $_ -like "$sdk *" } | Select-Object -First 1)
$sdkOk = [bool]($sdkPath -and $global.sdk.rollForward -eq 'disable')
Add-Result 'DEP-01' $sdkOk "global.json pins SDK $sdk (rollForward=$($global.sdk.rollForward)); installed=$([bool]$sdkPath) $sdkPath"

# DEP-02: report the dependency surface. Open-world policy: informational, never a blocker.
$projectFiles = @($files | Where-Object { $_.Extension -in '.csproj', '.props', '.targets' })
$packageRefs = @($projectFiles | Select-String -Pattern '<(PackageReference|PackageVersion|GlobalPackageReference|DotNetCliToolReference)\b')
$frameworkRefs = @($projectFiles | Select-String -Pattern '<FrameworkReference\s+Include="([^"]+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Sort-Object -Unique)
$nugetFiles = @($files | Where-Object { $_.Name -ieq 'NuGet.config' })
$sources = @()
if ($nugetFiles.Count -gt 0) {
    [xml]$nuget = Get-Content $nugetFiles[0].FullName -Raw
    $sources = @($nuget.SelectNodes('//add') | ForEach-Object { $_.value })
}
$managerFiles = @($files | Where-Object { $_.Name -in 'packages.config', 'package.json', 'package-lock.json', 'yarn.lock', 'pnpm-lock.yaml', '.npmrc', 'Directory.Packages.props', 'paket.dependencies' })
$binaryAssets = @($files | Where-Object { $_.Extension -in '.woff', '.woff2', '.ttf', '.otf', '.eot', '.png', '.jpg', '.jpeg', '.gif', '.webp', '.ico', '.svg', '.mp3', '.wav', '.ogg', '.mp4', '.dll', '.exe', '.nupkg' -or (Test-Binary $_.FullName) })
Add-Result 'DEP-02' $true ("package references={0}; framework references={1}; package-manager files={2}; binary/font/audio assets={3}; nuget sources={4}" -f $packageRefs.Count, ($frameworkRefs -join ','), $managerFiles.Count, $binaryAssets.Count, $sources.Count)
if ($packageRefs.Count -gt 0) { foreach ($item in $packageRefs) { Write-Host "  reference: $item" } }
if ($binaryAssets.Count -gt 0) { foreach ($item in $binaryAssets) { Write-Host "  asset: $($item.FullName.Substring($Root.Length).TrimStart('\'))" } }

# DEP-03: no secrets in text files.
$secretPatterns = @(
    '-----BEGIN (?:RSA|EC|OPENSSH|DSA|PGP) PRIVATE KEY-----',
    'ghp_[A-Za-z0-9]{36}',
    'github_pat_[A-Za-z0-9_]{20,}',
    'AKIA[0-9A-Z]{16}',
    'AIza[0-9A-Za-z_\-]{35}'
)
$secretHits = New-Object System.Collections.Generic.List[string]
foreach ($file in $files) {
    if (Test-Binary $file.FullName) { continue }
    try { $text = Get-Content $file.FullName -Raw -ErrorAction Stop } catch { continue }
    foreach ($pattern in $secretPatterns) {
        if ($text -match $pattern) {
            $secretHits.Add($file.FullName.Substring($Root.Length).TrimStart('\'))
            break
        }
    }
}
Add-Result 'DEP-03' ($secretHits.Count -eq 0) "files with private keys or known token patterns=$($secretHits.Count)"
foreach ($hit in $secretHits) { Write-Host "  secret candidate: $hit" }

# DEP-04: runtime data and the random key are ignored, and no env/secret file is tracked.
$ignore = @()
$ignorePath = Join-Path $Root '.gitignore'
if (Test-Path $ignorePath) { $ignore = @(Get-Content $ignorePath) }
$requiredIgnores = @('data/', 'backups/', '*.tmp', 'bin/', 'obj/')
$missingIgnores = @($requiredIgnores | Where-Object { $ignore -notcontains $_ })
$runtimeData = @((Join-Path $Root 'data'), (Join-Path $Root 'backups')) | Where-Object { Test-Path $_ }
$envFiles = @($files | Where-Object { $_.Name -in '.env', '.env.local', 'secrets.json' })
Add-Result 'DEP-04' (($missingIgnores.Count + $envFiles.Count) -eq 0) "required ignore rules missing=$($missingIgnores.Count); runtime data folders present=$($runtimeData.Count) (ignored); env/secret files=$($envFiles.Count)"
foreach ($item in $runtimeData) { Write-Host "  runtime data (ignored, not scanned): $item" }
foreach ($item in $envFiles) { Write-Host "  tracked env/secret file: $item" }

if ($AfterBuild) {
    # Informational: how many packages the restore resolved and from which sources.
    $assets = @(Get-ChildItem -Path (Join-Path $Root 'src'), (Join-Path $Root 'tests') -Recurse -File -Filter 'project.assets.json' -ErrorAction SilentlyContinue)
    $packages = 0
    $projectLibraries = 0
    $sourceFiles = 0
    foreach ($asset in $assets) {
        $text = Get-Content $asset.FullName -Raw
        $json = $text | ConvertFrom-Json
        foreach ($library in $json.libraries.PSObject.Properties) {
            if ($library.Value.type -eq 'project') { $projectLibraries++ } else { $packages++ }
        }
        $sourcesMatch = [regex]::Match($text, '"sources"\s*:\s*\{(?<body>[^}]*)\}')
        if ($sourcesMatch.Success -and $sourcesMatch.Groups['body'].Value.Trim().Length -gt 0) { $sourceFiles++ }
    }
    Add-Result 'DEP-05' $true "restored projects=$($assets.Count); resolved packages=$packages (project references=$projectLibraries); projects with restore sources=$sourceFiles"
}

foreach ($result in $results) {
    $status = if ($result.Passed) { 'PASS' } else { 'FAIL' }
    Write-Host ("{0}  {1}  {2}" -f $status, $result.Id, $result.Detail)
}

$failed = @($results | Where-Object { -not $_.Passed }).Count
Write-Host ("Dependency inventory: {0} passed, {1} failed" -f ($results.Count - $failed), $failed)
if ($failed -gt 0) { exit 1 }
exit 0


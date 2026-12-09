# Approval inventory (G-01..G-03). Read-only; never contacts a network.
# Verifies that only APPROVED components are used and that no package source or package is reachable.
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
# Runtime data, backups and restore leftovers hold player data and the random key, never source; releases\ holds
# published binaries (scripts\package-release.ps1).
$excluded = @('\bin\', '\obj\', '\data\', '\.git\', '\.vs\', '\backups\', '\data.before-restore-', '\data.restoring-', '\releases\')

function Add-Result([string]$Id, [bool]$Passed, [string]$Detail) {
    $results.Add([pscustomobject]@{ Id = $Id; Passed = $Passed; Detail = $Detail })
}

function Get-RepoFiles {
    Get-ChildItem -Path $Root -Recurse -File -Force | Where-Object {
        $full = $_.FullName
        -not ($excluded | Where-Object { $full.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
    }
}

function Get-RegisterRow([string[]]$Register, [string]$Component) {
    $Register | Where-Object { $_ -match ('^\|\s*' + [regex]::Escape($Component)) } | Select-Object -First 1
}

function Test-Approved([string]$Row) {
    return [bool]($Row -and ($Row -match '\|\s*APPROVED\s*\|\s*$'))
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

$register = Get-Content (Join-Path $Root 'LICENSE_AND_APPROVALS.md')
$files = @(Get-RepoFiles)

# G-01: pinned SDK = APPROVED row and installed; OS components used by the prototype are APPROVED.
$global = Get-Content (Join-Path $Root 'global.json') -Raw | ConvertFrom-Json
$sdk = [string]$global.sdk.version
$sdkRow = Get-RegisterRow $register 'Company-approved SDK'
$installed = @(& dotnet --list-sdks | Where-Object { $_ -like "$sdk *" }).Count -gt 0
$sdkOk = ($global.sdk.rollForward -eq 'disable') -and (Test-Approved $sdkRow) -and $sdkRow.Contains($sdk) -and $installed
Add-Result 'G-01' $sdkOk "SDK $sdk pinned with rollForward=$($global.sdk.rollForward); register row APPROVED=$(Test-Approved $sdkRow); installed=$installed"

$browserRow = Get-RegisterRow $register 'Browser runtime on target machines'
Add-Result 'G-01' (Test-Approved $browserRow) "Browser runtime register row APPROVED=$(Test-Approved $browserRow)"

$shellVersion = $PSVersionTable.PSVersion.ToString()
$shellRow = Get-RegisterRow $register 'Windows PowerShell'
$shellOk = (Test-Approved $shellRow) -and $shellRow.Contains($shellVersion)
Add-Result 'G-01' $shellOk "Windows PowerShell $shellVersion matches an APPROVED register row=$shellOk"

# G-02: package sources, fallback folders and audit sources are cleared; no nested NuGet.config.
$nugetFiles = @($files | Where-Object { $_.Name -ieq 'NuGet.config' })
[xml]$nuget = Get-Content (Join-Path $Root 'NuGet.config') -Raw
$sectionsCleared = $true
foreach ($section in 'packageSources', 'auditSources', 'fallbackPackageFolders') {
    $node = $nuget.configuration.SelectSingleNode($section)
    if (-not $node -or -not $node.SelectSingleNode('clear')) { $sectionsCleared = $false }
}
$addCount = @($nuget.SelectNodes('//add')).Count
$sourcesOk = $sectionsCleared -and ($addCount -eq 0) -and ($nugetFiles.Count -eq 1)
Add-Result 'G-02' $sourcesOk "NuGet.config files=$($nugetFiles.Count); sources/audit/fallback cleared=$sectionsCleared; <add> entries=$addCount"

# G-03: no package references, package-manager files, node_modules or binary assets.
$projectFiles = @($files | Where-Object { $_.Extension -in '.csproj', '.props', '.targets' })
$packageRefs = @($projectFiles | Select-String -Pattern '<(PackageReference|PackageVersion|GlobalPackageReference|DotNetCliToolReference)\b')
$frameworkRefs = @($projectFiles | Select-String -Pattern '<FrameworkReference\s+Include="([^"]+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Sort-Object -Unique)
$unexpectedFrameworks = @($frameworkRefs | Where-Object { $_ -ne 'Microsoft.AspNetCore.App' })
$managerFiles = @($files | Where-Object { $_.Name -in 'packages.config', 'package.json', 'package-lock.json', 'yarn.lock', 'pnpm-lock.yaml', '.npmrc', 'Directory.Packages.props', 'paket.dependencies' })
$nodeModules = @(Get-ChildItem -Path $Root -Recurse -Directory -Force -Filter 'node_modules' -ErrorAction SilentlyContinue)
$binaryAssets = @($files | Where-Object { $_.Extension -in '.woff', '.woff2', '.ttf', '.otf', '.eot', '.png', '.jpg', '.jpeg', '.gif', '.webp', '.ico', '.svg', '.mp3', '.wav', '.ogg', '.mp4', '.dll', '.exe', '.nupkg' -or (Test-Binary $_.FullName) })
$packagesOk = ($packageRefs.Count -eq 0) -and ($unexpectedFrameworks.Count -eq 0) -and ($managerFiles.Count -eq 0) -and ($nodeModules.Count -eq 0) -and ($binaryAssets.Count -eq 0)
Add-Result 'G-03' $packagesOk ("package references={0}; framework references={1}; package-manager files={2}; node_modules={3}; font/image/audio/binary assets={4}" -f $packageRefs.Count, ($frameworkRefs -join ','), $managerFiles.Count, $nodeModules.Count, $binaryAssets.Count)
foreach ($item in @($packageRefs) + @($managerFiles) + @($binaryAssets)) { Write-Host "  found: $item" }

if ($AfterBuild) {
    # Every restored project resolved zero packages from zero sources: nothing could have been downloaded.
    # Project-to-project references are also listed under "libraries" (type "project") and are allowed.
    $assets = @(Get-ChildItem -Path (Join-Path $Root 'src'), (Join-Path $Root 'tests') -Recurse -File -Filter 'project.assets.json')
    $packages = 0
    $projectLibraries = 0
    $sources = 0
    foreach ($asset in $assets) {
        $text = Get-Content $asset.FullName -Raw
        $json = $text | ConvertFrom-Json
        foreach ($library in $json.libraries.PSObject.Properties) {
            if ($library.Value.type -eq 'project') { $projectLibraries++ } else { $packages++ }
        }
        # Parsed from the raw text: NuGet omits "sources" when none is configured, and Windows PowerShell 5.1
        # does not round-trip an empty JSON object.
        $sourcesMatch = [regex]::Match($text, '"sources"\s*:\s*\{(?<body>[^}]*)\}')
        if ($sourcesMatch.Success -and $sourcesMatch.Groups['body'].Value.Trim().Length -gt 0) { $sources++ }
    }
    $projects = @($files | Where-Object { $_.Extension -eq '.csproj' }).Count
    $assetsOk = ($assets.Count -eq $projects) -and ($packages -eq 0) -and ($sources -eq 0)
    Add-Result 'G-03' $assetsOk "restored projects=$($assets.Count)/$projects; resolved packages=$packages (project references=$projectLibraries); projects with restore sources=$sources"
}

foreach ($result in $results) {
    $status = if ($result.Passed) { 'PASS' } else { 'FAIL' }
    Write-Host ("{0}  {1}  {2}" -f $status, $result.Id, $result.Detail)
}

$failed = @($results | Where-Object { -not $_.Passed }).Count
Write-Host ("Approval inventory: {0} passed, {1} failed" -f ($results.Count - $failed), $failed)
if ($failed -gt 0) { exit 1 }
exit 0

# CycloneDX software bill of materials from the restored NuGet assets (C1, WP4.4x).
#
#   powershell -ExecutionPolicy Bypass -File scripts\generate-sbom.ps1
#       Write docs\parallel\generated\SBOM.json from every src/tests obj\project.assets.json.
#   powershell -ExecutionPolicy Bypass -File scripts\generate-sbom.ps1 -Check -FailOnDrift
#       Fail when the committed SBOM differs from the restored packages, so a dependency bump cannot
#       ship without regenerating it.
#
# The BOM is deterministic: components sorted by name and version, no timestamps or machine paths.
# It lists NuGet packages only; project references are build graph, not third-party supply.
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$OutputPath = '',
    [switch]$Check,
    [switch]$FailOnDrift
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (-not $OutputPath) { $OutputPath = Join-Path $Root 'docs\parallel\generated\SBOM.json' }
$Invariant = [System.Globalization.CultureInfo]::InvariantCulture

$props = Get-Content -Raw -LiteralPath (Join-Path $Root 'Directory.Build.props')
$versionMatch = [regex]::Match($props, '<Version>\s*([^<\s]+)\s*</Version>')
$productVersion = if ($versionMatch.Success) { $versionMatch.Groups[1].Value } else { '0.0.0' }

$assets = @(Get-ChildItem -LiteralPath $Root -Recurse -Filter 'project.assets.json' -File -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '[\\/](src|tests)[\\/]' -and $_.FullName -match '[\\/]obj[\\/]' })
if ($assets.Count -eq 0) {
    Write-Host 'FAIL  No project.assets.json found; run dotnet restore first.'
    exit 1
}

$libraries = @{}
foreach ($file in $assets) {
    $document = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    if ($null -eq $document.libraries) { continue }
    foreach ($property in $document.libraries.PSObject.Properties) {
        if ([string]$property.Value.type -ne 'package') { continue }
        $key = [string]$property.Name
        if (-not $libraries.ContainsKey($key)) { $libraries[$key] = $property.Value }
    }
}

$components = New-Object 'System.Collections.Generic.List[object]'
foreach ($key in ($libraries.Keys | Sort-Object)) {
    $slash = $key.LastIndexOf('/')
    if ($slash -lt 1) { continue }
    $name = $key.Substring(0, $slash)
    $packageVersion = $key.Substring($slash + 1)
    $purl = "pkg:nuget/$name@$packageVersion"
    $hashes = @()
    $sha512 = [string]$libraries[$key].sha512
    if ($sha512) {
        $bytes = [Convert]::FromBase64String($sha512)
        $hashes = @([ordered]@{
            alg     = 'SHA-512'
            content = ([BitConverter]::ToString($bytes) -replace '-', '').ToLowerInvariant()
        })
    }

    $component = [ordered]@{
        type    = 'library'
        name    = $name
        version = $packageVersion
        purl    = $purl
        'bom-ref' = $purl
    }
    if ($hashes.Count -gt 0) { $component.hashes = $hashes }
    $components.Add([pscustomobject]$component)
}

$bom = [ordered]@{
    bomFormat   = 'CycloneDX'
    specVersion = '1.5'
    version     = 1
    metadata    = [ordered]@{
        tools     = @([ordered]@{ vendor = 'Domino Rush'; name = 'generate-sbom.ps1'; version = '1.0' })
        component = [ordered]@{
            type    = 'application'
            name    = 'DominoRush'
            version = $productVersion
            'bom-ref' = "pkg:generic/DominoRush@$productVersion"
        }
    }
    components  = @($components | Sort-Object { $_.name }, { $_.version })
}

$json = ($bom | ConvertTo-Json -Depth 12) -replace "`r`n", "`n"
$json = $json.TrimEnd() + "`n"

if ($Check) {
    if (-not (Test-Path -LiteralPath $OutputPath -PathType Leaf)) {
        Write-Host "FAIL  SBOM not found: $OutputPath. Run scripts\generate-sbom.ps1."
        exit 1
    }
    $current = ([System.IO.File]::ReadAllText($OutputPath, [System.Text.Encoding]::UTF8)) -replace "`r`n", "`n"
    if ($current -cne $json) {
        Write-Host "FAIL  SBOM drift: $OutputPath does not match the restored packages ($($components.Count) components)."
        if ($FailOnDrift) { exit 1 }
        exit 0
    }
    Write-Host "SBOM is current: $($components.Count) NuGet packages."
    exit 0
}

$directory = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $directory -PathType Container)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
[System.IO.File]::WriteAllText($OutputPath, $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "PASS  SBOM written: $OutputPath ($($components.Count) NuGet packages, CycloneDX 1.5)."
exit 0

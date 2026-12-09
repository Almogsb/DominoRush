# Finds a dotnet host that has the SDK pinned by global.json.
# Prints the full path (one line). Falls back to the dotnet on PATH so -NoBuild can still run an existing build.
#   $dotnet = & scripts\find-dotnet.ps1 -Root <repository>
[CmdletBinding()]
param([string]$Root = '')

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path $Root).Path
$version = [string]((Get-Content (Join-Path $Root 'global.json') -Raw | ConvertFrom-Json).sdk.version)

$candidates = New-Object System.Collections.Generic.List[string]
if ($env:DOMINORUSH_DOTNET) { $candidates.Add($env:DOMINORUSH_DOTNET) }
$candidates.Add((Join-Path $env:USERPROFILE '.dotnet403\dotnet.exe'))
$candidates.Add((Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'))
$candidates.Add((Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'))
$candidates.Add((Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'))
$onPath = Get-Command dotnet -ErrorAction SilentlyContinue
if ($onPath) { $candidates.Add($onPath.Source) }

foreach ($candidate in ($candidates | Select-Object -Unique)) {
    if (-not (Test-Path -LiteralPath $candidate)) { continue }
    $sdks = & $candidate --list-sdks 2>$null
    if ($sdks -match ('(?m)^' + [regex]::Escape($version) + '\s')) {
        Write-Output $candidate
        exit 0
    }
}

if ($onPath) {
    Write-Output $onPath.Source
    exit 0
}

throw "No dotnet host was found. Install .NET SDK $version or set DOMINORUSH_DOTNET to its dotnet.exe."

# Security baseline: secrets/hygiene inventory, URL/CDN scan and, when online, a NuGet vulnerability scan.
#   powershell -ExecutionPolicy Bypass -File scripts\security-scan.ps1 [-SkipOnline]
[CmdletBinding()]
param([switch]$SkipOnline)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dotnet = & (Join-Path $PSScriptRoot 'find-dotnet.ps1') -Root $root
$env:PATH = (Split-Path -Parent $dotnet) + ';' + $env:PATH
$failed = 0

Write-Host '=== Dependency and secret inventory'
& (Join-Path $PSScriptRoot 'approval-inventory.ps1') -Root $root
if ($LASTEXITCODE -ne 0) { $failed++ }

Write-Host '=== URL/CDN/font scan'
& (Join-Path $PSScriptRoot 'scan-urls.ps1') -Root $root
if ($LASTEXITCODE -ne 0) { $failed++ }

if (-not $SkipOnline) {
    Write-Host '=== NuGet vulnerability scan (network)'
    $output = & $dotnet list (Join-Path $root 'DominoRush.slnx') package --vulnerable --include-transitive 2>&1
    $output | Write-Host
    $noVulnerable = @($output | Select-String -SimpleMatch 'has no vulnerable packages').Count
    $projects = @($output | Select-String -SimpleMatch 'The given project').Count
    if ($LASTEXITCODE -ne 0 -or $projects -eq 0 -or $noVulnerable -ne $projects) {
        Write-Host "FAIL  The vulnerability scan did not clear every project ($noVulnerable/$projects)."
        $failed++
    } else {
        Write-Host "PASS  No vulnerable packages in $projects project(s)."
    }
}

if ($failed -gt 0) { Write-Host "FAIL  Security baseline: $failed check(s) failed."; exit 1 }
Write-Host 'PASS  Security baseline.'

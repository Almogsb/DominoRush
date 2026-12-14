# Verifies the Authenticode signer of every managed PE in a package directory.
#   powershell -ExecutionPolicy Bypass -File scripts\verify-signatures.ps1 -AppDirectory <app> -Thumbprint <40 hex>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string]$AppDirectory,
    [Parameter(Mandatory = $true)] [string]$Thumbprint
)

$ErrorActionPreference = 'Stop'
$app = (Resolve-Path -LiteralPath $AppDirectory).Path
$expected = $Thumbprint.ToUpperInvariant()
$files = @(Get-ChildItem -LiteralPath $app -Recurse -File -Filter '*.dll')
$bad = @()
foreach ($file in $files) {
    $signature = Get-AuthenticodeSignature -LiteralPath $file.FullName
    if ($null -eq $signature.SignerCertificate -or $signature.SignerCertificate.Thumbprint -ne $expected) {
        $bad += "$($file.Name): $($signature.Status)"
    }
}
if ($bad.Count -gt 0) {
    Write-Host "FAIL  Unsigned or foreign files: $($bad -join '; ')"
    exit 1
}
Write-Host "PASS  Every $($files.Count) managed file is signed by $expected."


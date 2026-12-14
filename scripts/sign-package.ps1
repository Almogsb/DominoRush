# Signs every managed PE in a package directory with an Authenticode certificate from CurrentUser\My.
#   powershell -ExecutionPolicy Bypass -File scripts\sign-package.ps1 -AppDirectory <app> -Thumbprint <40 hex>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string]$AppDirectory,
    [Parameter(Mandatory = $true)] [string]$Thumbprint
)

$ErrorActionPreference = 'Stop'
$app = (Resolve-Path -LiteralPath $AppDirectory).Path
$certificate = Get-Item -LiteralPath "Cert:\CurrentUser\My\$($Thumbprint.ToUpperInvariant())"
if (-not $certificate.HasPrivateKey) { throw 'The signing certificate has no private key.' }

$signed = 0
foreach ($file in Get-ChildItem -LiteralPath $app -Recurse -File -Filter '*.dll') {
    $signature = Set-AuthenticodeSignature -LiteralPath $file.FullName -Certificate $certificate
    if ($null -eq $signature.SignerCertificate -or $signature.SignerCertificate.Thumbprint -ne $certificate.Thumbprint) {
        throw "Signing $($file.FullName) failed: $($signature.StatusMessage)"
    }
    $signed++
}
Write-Host "PASS  Signed $signed file(s) with $($certificate.Thumbprint)."


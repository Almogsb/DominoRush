# Creates a self-signed development certificate for localhost in CurrentUser\My and prints its thumbprint.
# Use it with: --host-mode InternalShared --listen 127.0.0.1:5443 --allowed-hosts localhost `
#              --tls-cert-thumbprint <thumbprint> --tls-cert-store CurrentUser
# This is a development certificate only; the shared pilot needs an internal-CA certificate.
#   powershell -ExecutionPolicy Bypass -File scripts\new-dev-cert.ps1 [-Days 365] [-Remove <thumbprint>]
[CmdletBinding()]
param(
    [int]$Days = 365,
    [string]$Remove = ''
)

$ErrorActionPreference = 'Stop'
if ($Remove) {
    $path = "Cert:\CurrentUser\My\$Remove"
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    Write-Host "Removed development certificate $Remove."
    exit 0
}

$certificate = New-SelfSignedCertificate `
    -DnsName 'localhost', '127.0.0.1', '::1' `
    -CertStoreLocation 'Cert:\CurrentUser\My' `
    -NotAfter (Get-Date).AddDays($Days) `
    -KeyUsage DigitalSignature, KeyEncipherment `
    -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.1')
Write-Host "Development certificate $($certificate.Thumbprint) is in CurrentUser\My (expires $($certificate.NotAfter.ToString('yyyy-MM-dd')))."
Write-Host "Remove it with: scripts\new-dev-cert.ps1 -Remove $($certificate.Thumbprint)"

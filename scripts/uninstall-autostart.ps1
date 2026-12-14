# Removes the per-user Startup shortcut created by install-autostart.ps1.
#   powershell -ExecutionPolicy Bypass -File scripts\uninstall-autostart.ps1 [-Name DominoRushServer]
[CmdletBinding()]
param([string]$Name = 'DominoRushServer')

$ErrorActionPreference = 'Stop'
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Startup')) "$Name.lnk"
if (-not (Test-Path -LiteralPath $shortcutPath)) { Write-Host "PASS  No startup shortcut named $Name was present."; exit 0 }
Remove-Item -LiteralPath $shortcutPath -Force
Write-Host "PASS  Removed the startup shortcut $shortcutPath."

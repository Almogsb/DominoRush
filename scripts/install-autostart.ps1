# Installs or removes a per-user Startup shortcut, so the server starts at logon without a Windows
# service or admin rights. Stop it before upgrading.
#   powershell -ExecutionPolicy Bypass -File scripts\install-autostart.ps1 -Source
#   powershell -ExecutionPolicy Bypass -File scripts\install-autostart.ps1 -DeployRoot D:\DominoRush
#   powershell -ExecutionPolicy Bypass -File scripts\install-autostart.ps1 -Remove
[CmdletBinding()]
param(
    [string]$Name = 'DominoRushServer',
    [string]$DeployRoot = '',
    [switch]$Source,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'
$startup = [Environment]::GetFolderPath('Startup')
$shortcutPath = Join-Path $startup "$Name.lnk"
if ($Remove) {
    if (Test-Path -LiteralPath $shortcutPath) { Remove-Item -LiteralPath $shortcutPath -Force }
    Write-Host "PASS  Removed the startup shortcut $shortcutPath."
    exit 0
}

$root = Split-Path -Parent $PSScriptRoot
if ($Source) {
    $launcher = Join-Path $root 'scripts\run-server.ps1'
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$launcher`" -NoBuild"
} else {
    if (-not $DeployRoot) { throw 'Pass -DeployRoot (the folder install-release.ps1 installed into) or -Source.' }
    $DeployRoot = (Resolve-Path -LiteralPath $DeployRoot).ProviderPath
    . (Join-Path $PSScriptRoot 'release-common.ps1')
    $state = Get-DeployState $DeployRoot
    if (-not $state -or -not $state.current) { throw "Nothing is installed in $DeployRoot; run install-release.ps1 first." }
    # start-release.ps1 always starts the current version, so the shortcut keeps working after an upgrade.
    $launcher = Join-Path $DeployRoot "versions\$($state.current)\scripts\start-release.ps1"
    if (-not (Test-Path -LiteralPath $launcher)) { throw "Missing $launcher." }
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$launcher`" -DeployRoot `"$DeployRoot`""
}

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = 'powershell.exe'
$shortcut.Arguments = $arguments
$shortcut.WorkingDirectory = $root
$shortcut.WindowStyle = 7
$shortcut.Description = 'Domino Rush server'
$shortcut.Save()
Write-Host "PASS  Installed the startup shortcut $shortcutPath."

# Prints the Editor folder of an installed Unity version (it holds Unity.exe and Data\Managed), or nothing.
#   $editor = & scripts\find-unity.ps1 -UnityVersion 6000.3.31f1
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$UnityVersion)

$roots = @('D:\Unity\Hub\Editor', "$env:ProgramFiles\Unity\Hub\Editor")
$unityCli = Get-Command unity -ErrorAction SilentlyContinue
if ($unityCli) {
    # The CLI writes hints to stderr; under 'Stop', Windows PowerShell 5.1 turns those into a terminating error.
    $ErrorActionPreference = 'Continue'
    $printed = & $unityCli.Source --no-banner install-path --get 2>$null | Out-String
    if ($printed -match '(?m)^path\t(.+)$') { $roots += $Matches[1].Trim() }
}
foreach ($root in $roots) {
    $editor = "$root\$UnityVersion\Editor"
    if (Test-Path -LiteralPath "$editor\Unity.exe") { return $editor }
}

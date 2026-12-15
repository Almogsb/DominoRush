# PX-04: architecture fitness. Verifies the declared project references and the dependency direction.
#
#   powershell -ExecutionPolicy Bypass -File scripts\check-architecture.ps1
#
# Rules:
#   Domain -> nothing
#   Application -> Domain
#   Infrastructure -> Domain, Application
#   Server -> Domain, Application, Infrastructure
# and no source file may `using` a layer above it. The Domain I/O check itself lives in the
# DOM-01 spec; this script covers the project graph and the C# using direction.
[CmdletBinding()]
param([string]$Root = '')

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path

$problems = New-Object 'System.Collections.Generic.List[string]'

$expected = [ordered]@{
    'DominoRush.Domain'         = @()
    'DominoRush.Application'    = @('DominoRush.Domain')
    'DominoRush.Infrastructure' = @('DominoRush.Domain', 'DominoRush.Application')
    'DominoRush.Server'         = @('DominoRush.Domain', 'DominoRush.Application', 'DominoRush.Infrastructure')
}

foreach ($project in $expected.Keys) {
    $file = Join-Path $Root ('src\' + $project + '\' + $project + '.csproj')
    if (-not (Test-Path -LiteralPath $file)) {
        $problems.Add(('{0} is missing.' -f $file))
        continue
    }
    $text = [System.IO.File]::ReadAllText($file)
    $actual = @([regex]::Matches($text, 'ProjectReference\s+Include="[^"]*\\?(?<name>DominoRush\.[A-Za-z]+)\.csproj"') |
        ForEach-Object { $_.Groups['name'].Value } | Sort-Object -Unique)
    $want = @($expected[$project] | Sort-Object)
    $missing = @($want | Where-Object { $actual -notcontains $_ })
    $extra = @($actual | Where-Object { $want -notcontains $_ })
    foreach ($reference in $missing) { $problems.Add(('{0} does not declare a reference to {1}.' -f $project, $reference)) }
    foreach ($reference in $extra) { $problems.Add(('{0} declares {1}, which breaks the dependency direction.' -f $project, $reference)) }
}

$forbidden = @{
    'src\DominoRush.Domain'         = @('DominoRush.Application', 'DominoRush.Infrastructure', 'DominoRush.Server')
    'src\DominoRush.Application'    = @('DominoRush.Infrastructure', 'DominoRush.Server')
    'src\DominoRush.Infrastructure' = @('DominoRush.Server')
}
foreach ($folder in $forbidden.Keys) {
    $path = Join-Path $Root $folder
    if (-not (Test-Path -LiteralPath $path)) { continue }
    foreach ($file in Get-ChildItem -LiteralPath $path -Recurse -Filter *.cs -File) {
        $lineNumber = 0
        foreach ($line in [System.IO.File]::ReadAllLines($file.FullName)) {
            $lineNumber++
            foreach ($layer in $forbidden[$folder]) {
                if ($line -match ('^\s*using\s+static\s+' + [regex]::Escape($layer) + '(\s|\.|;)') -or
                    $line -match ('^\s*using\s+' + [regex]::Escape($layer) + '(\s|\.|;)')) {
                    $relative = $file.FullName.Substring($Root.Length).TrimStart('\')
                    $problems.Add(('{0}:{1} uses {2}; the dependency direction is downward only.' -f $relative, $lineNumber, $layer))
                }
            }
        }
    }
}

if ($problems.Count -eq 0) {
    Write-Host 'Architecture is current: the project graph and using direction match the declared layers.'
    exit 0
}

foreach ($problem in $problems) { Write-Host ('DRIFT  ' + $problem) }
Write-Host ('Architecture check: {0} problem(s).' -f $problems.Count)
exit 1

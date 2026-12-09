# One-way migration from a file data directory into SQLite or PostgreSQL.
# Stop the server first so the source is quiescent and the target audit root is not in use.
#   powershell -ExecutionPolicy Bypass -File scripts\migrate-data-to-store.ps1 -From data -Store sqlite -Data data
#   ... -Store postgres -Database "Host=...;Username=...;Database=..."
[CmdletBinding()]
param(
    [string]$From = 'data',
    [ValidateSet('sqlite', 'postgres')] [string]$Store = 'sqlite',
    [string]$Database = '',
    [string]$Data = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dotnet = & (Join-Path $PSScriptRoot 'find-dotnet.ps1') -Root $root
$env:PATH = (Split-Path -Parent $dotnet) + ';' + $env:PATH
$source = (Resolve-Path -LiteralPath (Join-Path $root $From)).Path
$server = Join-Path $root 'src\DominoRush.Server\bin\Release\net10.0\DominoRush.Server.dll'
if (-not (Test-Path -LiteralPath $server)) {
    throw "Build first: $server is missing. Run scripts\offline-check.ps1 or dotnet build."
}

$lock = Join-Path $source '.server.lock'
if (Test-Path -LiteralPath $lock) {
    try {
        $stream = [System.IO.File]::Open($lock, 'Open', 'Read', 'ReadWrite, Delete')
        $stream.Dispose()
    }
    catch {
        throw 'The source server is running. Stop it (stop-all.cmd) before migrating.'
    }
}

$arguments = @('--migrate-from', $source, '--store', $Store)
if ($Data) { $arguments += @('--data', (Join-Path $root $Data)) }
if ($Database) { $arguments += @('--database', $Database) }
Write-Host "Migrating $source into $Store"
& $dotnet $server @arguments
exit $LASTEXITCODE

# Consistent logical backup of the PostgreSQL store.
#   powershell -ExecutionPolicy Bypass -File scripts\backup-postgres.ps1 -ConnectionString "host=127.0.0.1 port=5432 user=... dbname=..." -OutFile backups\pg.dump [-PgDump C:\path\pg_dump.exe]
# The connection string is libpq syntax for pg_dump; the server itself uses Npgsql syntax.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string]$ConnectionString,
    [Parameter(Mandatory = $true)] [string]$OutFile,
    [string]$PgDump = 'pg_dump'
)

$ErrorActionPreference = 'Stop'
$directory = Split-Path -Parent $OutFile
if ($directory) { New-Item -ItemType Directory -Path $directory -Force | Out-Null }
# Dump beside the target first, so a failed dump never replaces the last good backup.
$temporary = "$OutFile.tmp"
& $PgDump --dbname=$ConnectionString --format=custom --no-owner --no-privileges --file=$temporary
if ($LASTEXITCODE -ne 0) {
    Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue
    Write-Host 'FAIL  pg_dump failed.'
    exit 1
}
Move-Item -LiteralPath $temporary -Destination $OutFile -Force
$hash = (Get-FileHash -LiteralPath $OutFile -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host ("PASS  PostgreSQL backup $OutFile (SHA-256 $hash)")


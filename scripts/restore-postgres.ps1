# Restore a logical PostgreSQL backup. This replaces the tables in the target database, in one transaction:
# a failed restore changes nothing.
#   powershell -ExecutionPolicy Bypass -File scripts\restore-postgres.ps1 -ConnectionString "host=127.0.0.1 port=5432 user=... dbname=..." -File backups\pg.dump [-PgRestore C:\path\pg_restore.exe]
# The connection string is libpq syntax for pg_restore; the server itself uses Npgsql syntax.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string]$ConnectionString,
    [Parameter(Mandatory = $true)] [string]$File,
    [string]$PgRestore = 'pg_restore'
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $File)) { Write-Host "FAIL  Backup not found: $File"; exit 1 }
& $PgRestore --dbname=$ConnectionString --clean --if-exists --single-transaction --exit-on-error --no-owner --no-privileges $File
if ($LASTEXITCODE -ne 0) { Write-Host 'FAIL  pg_restore failed; the database was not changed.'; exit 1 }
Write-Host "PASS  PostgreSQL restore from $File"


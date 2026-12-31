# Restore/DR drill (WP4.3x): back up the live data, restore it into a temporary directory, verify every
# manifest hash and the absence of extra files, then start a server against the restored copy and check
# health and deep readiness. It never writes to the live data directory and never exposes a secret.
#
#   powershell -ExecutionPolicy Bypass -File scripts\drill-restore.ps1 [-DataDirectory data] [-Port 5094]
#
# The drill writes docs\operations\restore-drill.md with the date, timings, counts and verdict, and exits 1
# on any mismatch. A green run is restore evidence, not a failover/DR proof; record it in the gate bundle.
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$DataDirectory = '',
    [int]$Port = 5094
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (-not $DataDirectory) { $DataDirectory = Join-Path $Root 'data' }
if (-not (Test-Path -LiteralPath $DataDirectory -PathType Container)) {
    Write-Host "FAIL  No data directory at $DataDirectory."
    exit 1
}

$drillRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("DominoRushDrill-" + [guid]::NewGuid().ToString('N'))
$backupRoot = Join-Path $drillRoot 'backups'
$restoreTarget = Join-Path $drillRoot 'restored'
$logs = Join-Path $drillRoot 'logs'
New-Item -ItemType Directory -Path $backupRoot, $logs -Force | Out-Null
$server = $null
$reportRows = New-Object 'System.Collections.Generic.List[string]'

function Add-Row([string]$Key, [string]$Value) { $script:reportRows.Add("| $Key | $Value |") }

try {
    $started = [System.Diagnostics.Stopwatch]::StartNew()
    & (Join-Path $PSScriptRoot 'backup-data.ps1') -Root $Root -DataDirectory $DataDirectory -BackupRoot $backupRoot | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "backup-data.ps1 failed with $LASTEXITCODE" }
    $backup = Get-ChildItem -LiteralPath $backupRoot -Directory | Sort-Object Name | Select-Object -Last 1
    if ($null -eq $backup) { throw 'No backup directory was written.' }
    $backupSeconds = [Math]::Round($started.Elapsed.TotalSeconds, 2)

    $restoreWatch = [System.Diagnostics.Stopwatch]::StartNew()
    & (Join-Path $PSScriptRoot 'restore-data.ps1') -Root $Root -Backup $backup.FullName -DataDirectory $restoreTarget | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "restore-data.ps1 failed with $LASTEXITCODE" }
    $restoreSeconds = [Math]::Round($restoreWatch.Elapsed.TotalSeconds, 2)

    $manifestPath = Join-Path $backup.FullName 'backup-manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath)) { throw 'The backup has no backup-manifest.json.' }
    $manifest = Get-Content -Raw -LiteralPath $manifestPath | ConvertFrom-Json
    $expected = @($manifest.files)
    $verified = 0
    foreach ($entry in $expected) {
        $relative = [string]$entry.path
        $target = Join-Path $restoreTarget $relative
        if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { throw "Restored file is missing: $relative" }
        $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
        if ($hash -ne [string]$entry.sha256) { throw "Restored file hash differs: $relative" }
        $verified++
    }

    $expectedPaths = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $expected) { [void]$expectedPaths.Add(([string]$entry.path).Replace('\', '/')) }
    $extra = @(Get-ChildItem -LiteralPath $restoreTarget -Recurse -File | ForEach-Object {
        $_.FullName.Substring($restoreTarget.Length).TrimStart('\').Replace('\', '/')
    } | Where-Object { -not $expectedPaths.Contains($_) })
    if ($extra.Count -gt 0) { throw "The restore wrote files not in the manifest: $($extra -join ', ')" }

    $serverDll = Join-Path $Root 'src\DominoRush.Server\bin\Release\net10.0\DominoRush.Server.dll'
    $startSeconds = $null
    if (Test-Path -LiteralPath $serverDll) {
        $dotnet = Join-Path $env:USERPROFILE '.dotnet403\dotnet.exe'
        if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
        $startWatch = [System.Diagnostics.Stopwatch]::StartNew()
        $server = Start-Process -FilePath $dotnet -ArgumentList @($serverDll, '--port', "$Port", '--data', $restoreTarget, '--config', (Join-Path $Root 'config'), '--webroot', (Join-Path $Root 'src\DominoRush.Server\wwwroot')) -PassThru -RedirectStandardOutput (Join-Path $logs 'server.out.log') -RedirectStandardError (Join-Path $logs 'server.err.log') -WindowStyle Hidden
        $healthy = $false
        for ($i = 0; $i -lt 60; $i++) {
            Start-Sleep -Milliseconds 500
            try {
                $health = Invoke-RestMethod -Uri "http://localhost:$Port/api/v1/health" -TimeoutSec 2
                if ($health.status -eq 'ok') { $healthy = $true; break }
            }
            catch { }
            if ($server.HasExited) { break }
        }

        if (-not $healthy) {
            $tail = if (Test-Path -LiteralPath (Join-Path $logs 'server.err.log')) { Get-Content -LiteralPath (Join-Path $logs 'server.err.log') -Tail 8 | Out-String } else { '' }
            throw "The restored data did not start a healthy server. $tail"
        }

        Start-Sleep -Milliseconds 300
        $ready = Invoke-RestMethod -Uri "http://localhost:$Port/api/v1/health/ready" -TimeoutSec 5
        $servedHealth = Invoke-RestMethod -Uri "http://localhost:$Port/api/v1/health" -TimeoutSec 5
        $startSeconds = [Math]::Round($startWatch.Elapsed.TotalSeconds, 2)
        Add-Row 'Restored server' "healthy on port $Port, config $($servedHealth.configVersion)"
        Add-Row 'Deep readiness' "$($ready.status) ($(($ready.checks | ForEach-Object { $_.name + '=' + $_.ok }) -join ', '))"
    }
    else {
        Add-Row 'Restored server' 'SKIPPED (Release server binary is not built)'
    }

    $totalSeconds = [Math]::Round($started.Elapsed.TotalSeconds, 2)
    Add-Row 'Backup' "$($backup.Name) in $backupSeconds s"
    Add-Row 'Restore' "$restoreSeconds s"
    Add-Row 'Server start' $(if ($null -ne $startSeconds) { "$startSeconds s" } else { 'skipped' })
    Add-Row 'RTO (backup + restore + start)' "$totalSeconds s"
    Add-Row 'Files verified' "$verified of $($expected.Count), no extras"
    Add-Row 'Source' "$DataDirectory"
    Add-Row 'Verdict' 'PASS'

    $body = @(
        '# Restore drill',
        '',
        "Run: $([DateTimeOffset]::UtcNow.ToString('yyyy-MM-dd HH:mm:ss')) UTC",
        '',
        '| Item | Result |',
        '|---|---|'
    ) + $reportRows + @(
        '',
        'This is a restore and load drill on a copy of the data. It is not a failover or RPO/RTO proof for a',
        'second host; the off-host failover and the 10k ladder remain open (WP4.3x).',
        ''
    )
    $reportPath = Join-Path $Root 'docs\operations\restore-drill.md'
    [System.IO.File]::WriteAllText($reportPath, ($body -join "`r`n"), (New-Object System.Text.UTF8Encoding($false)))
    Write-Host ''
    Write-Host "PASS  Restore drill: $verified files verified, no extras; report at $reportPath"
    exit 0
}
catch {
    Write-Host "FAIL  Restore drill: $($_.Exception.Message)"
    Add-Row 'Verdict' 'FAIL'
    exit 1
}
finally {
    if ($null -ne $server -and -not $server.HasExited) {
        try { Stop-Process -Id $server.Id -Force -ErrorAction SilentlyContinue } catch { }
    }
    Start-Sleep -Milliseconds 300
    try { Remove-Item -LiteralPath $drillRoot -Recurse -Force -ErrorAction SilentlyContinue } catch { }
}

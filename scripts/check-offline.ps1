# PWA-05: start a throwaway server, prove the offline shell in Edge, then stop it.
#
#   powershell -ExecutionPolicy Bypass -File scripts\check-offline.ps1
#
# Requires the Release build (scripts\offline-check.ps1 builds it) and tools\web installed.
[CmdletBinding()]
param([string]$Root = '')

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path

$node = Get-Command node -ErrorAction SilentlyContinue
if (-not $node) { Write-Host 'FAIL  Node.js is not installed.'; exit 1 }
$drill = Join-Path $Root 'tools\web\offline-drill.mjs'
$playwright = Join-Path $Root 'tools\web\node_modules\playwright-core\package.json'
if (-not (Test-Path -LiteralPath $playwright)) {
    Write-Host 'FAIL  tools\web\node_modules is missing; run: npm ci --prefix tools\web'
    exit 1
}

$dotnet = & (Join-Path $PSScriptRoot 'find-dotnet.ps1') -Root $Root
$server = Join-Path $Root 'src\DominoRush.Server\bin\Release\net10.0\DominoRush.Server.dll'
if (-not (Test-Path -LiteralPath $server)) {
    Write-Host 'FAIL  The Release server build is missing; run scripts\offline-check.ps1 first.'
    exit 1
}

$listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
$listener.Start()
$port = $listener.LocalEndpoint.Port
$listener.Stop()

$data = Join-Path ([System.IO.Path]::GetTempPath()) ('domino-offline-' + [Guid]::NewGuid().ToString('N'))
$profile = Join-Path ([System.IO.Path]::GetTempPath()) ('domino-offline-profile-' + [Guid]::NewGuid().ToString('N'))
$outPath = Join-Path ([System.IO.Path]::GetTempPath()) ('domino-offline-' + [Guid]::NewGuid().ToString('N') + '.log')
$errPath = $outPath + '.err'
New-Item -ItemType Directory -Force -Path $data | Out-Null
New-Item -ItemType Directory -Force -Path $profile | Out-Null

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $dotnet
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$arguments = @(
    $server,
    '--data', $data,
    '--config', (Join-Path $Root 'config'),
    '--webroot', (Join-Path $Root 'src\DominoRush.Server\wwwroot'),
    '--port', "$port"
) | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }
$psi.Arguments = $arguments -join ' '

$process = [System.Diagnostics.Process]::Start($psi)
$stdout = $process.StandardOutput.ReadToEndAsync()
$stderr = $process.StandardError.ReadToEndAsync()
$base = "http://127.0.0.1:$port"
$ready = $false
try {
    $deadline = (Get-Date).AddSeconds(45)
    while ((Get-Date) -lt $deadline) {
        if ($process.HasExited) { break }
        try {
            $response = Invoke-RestMethod -Uri "$base/api/v1/health" -TimeoutSec 2 -ErrorAction Stop
            if ($response.status -eq 'ok') { $ready = $true; break }
        } catch {
            Start-Sleep -Milliseconds 400
        }
    }

    if (-not $ready) {
        Write-Host 'FAIL  The throwaway server did not become healthy.'
        Start-Sleep -Milliseconds 500
        Write-Host $stdout.Result
        Write-Host $stderr.Result
        exit 1
    }

    Write-Host "=== Offline shell (Edge, cache reload) on $base/"
    & node $drill "$base/" $profile
    $exit = $LASTEXITCODE
}
finally {
    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        $process.WaitForExit(5000) | Out-Null
    }
    foreach ($folder in @($data, $profile)) {
        for ($attempt = 0; $attempt -lt 5; $attempt++) {
            try {
                Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction Stop
                break
            } catch {
                Start-Sleep -Milliseconds 300
            }
        }
    }
    Remove-Item -LiteralPath $outPath, $errPath -Force -ErrorAction SilentlyContinue
}

if ($exit -ne 0) { Write-Host "FAIL  Offline shell gate: $exit."; exit 1 }
Write-Host 'PASS  Offline shell gate.'

# Starts the local prototype server on localhost only (LocalPrototype host mode).
#   powershell -ExecutionPolicy Bypass -File scripts\run-server.ps1 [-Port 5080] [-DevAdmin] [-NoBuild]
#   powershell -ExecutionPolicy Bypass -File scripts\run-server.ps1 -Dev [-Port 5081] [-NoBuild]
#   powershell -ExecutionPolicy Bypass -File scripts\run-server.ps1 -Pilot [-Port 5082] [-NoBuild]
# Double-click shortcuts in the repository root: run-server.cmd (normal), run-dev-server.cmd (-Dev) and
# run-pilot-server.cmd (-Pilot).
#
# -DevAdmin enables POST /api/v1/admin/config/validate (local development only).
# -Dev starts the DEV SANDBOX instead of the normal game: it plays with config\dev\game-config.dev.json in
#   data\dev (never the real player or config\game-config.v*.json), serves the dev panel at /dev/ and the
#   /api/v1/dev endpoints, and listens on port 5081. It is built in Debug so it can run while a normal
#   server (Release build) is running.
# -Pilot starts a LOCAL MULTI-PLAYER PILOT (ADR-0013): the real config, its own data in data\pilot, and
#   --auth dev-users, so every browser tab picks a player name (loopback only; a name proves nothing). It is built
#   in its own Pilot configuration so it can run next to the normal and the dev servers, on port 5082. The pilot
#   forces DOMINORUSH_CORE=line (ADR-0041), so a name whose old test sequence still holds stones also plays the
#   current line core; production keeps that player on the sequence core until it is consumed.
[CmdletBinding()]
param(
    [int]$Port = 0,
    [switch]$Dev,
    [switch]$Pilot,
    [switch]$DevAdmin,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'offline-env.ps1')
$root = $global:DominoRushRoot
$dotnet = & (Join-Path $PSScriptRoot 'find-dotnet.ps1') -Root $root
$env:PATH = (Split-Path -Parent $dotnet) + ';' + $env:PATH

if ($Dev -and $Pilot) { throw 'Choose -Dev or -Pilot, not both.' }
$configuration = if ($Dev) { 'Debug' } elseif ($Pilot) { 'Pilot' } else { 'Release' }
if ($Port -eq 0) { $Port = if ($Dev) { 5081 } elseif ($Pilot) { 5082 } else { 5080 } }
$data = if ($Dev) { Join-Path $root 'data\dev' } elseif ($Pilot) { Join-Path $root 'data\pilot' } else { Join-Path $root 'data' }

if (-not $NoBuild) {
    & $dotnet build (Join-Path $root 'src\DominoRush.Server\DominoRush.Server.csproj') -c $configuration --disable-build-servers -nodeReuse:false -v:quiet
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Build failed. If a server of the same kind is still running, stop it (Ctrl+C in its window) and try again."
        exit $LASTEXITCODE
    }
}

$arguments = @(
    (Join-Path $root "src\DominoRush.Server\bin\$configuration\net10.0\DominoRush.Server.dll"),
    '--port', $Port,
    '--data', $data,
    '--config', (Join-Path $root 'config'),
    '--webroot', (Join-Path $root 'src\DominoRush.Server\wwwroot')
)

if ($Dev) {
    $arguments += @('--dev', '--dev-config', (Join-Path $root 'config\dev\game-config.dev.json'))
    # The dev config mirrors the active core. Force it for the sandbox too, so a leftover sequence placed by the
    # dev shortcuts cannot pin the sandbox player back to the legacy core while production plays the line.
    $env:DOMINORUSH_CORE = 'line'
    Write-Host "Domino Rush DEV SANDBOX (development only, separate config and data)"
    Write-Host "  Game:      http://localhost:$Port/"
    Write-Host "  Dev panel: http://localhost:$Port/dev/   (odds, parameters, simulation, shortcuts)"
    Write-Host "  Config:    config\dev\game-config.dev.json    Data: data\dev    (Ctrl+C to stop)"
}
elseif ($Pilot) {
    $arguments += @('--auth', 'dev-users')
    # ADR-0041: the pilot always plays the current line core, even for a name whose old test sequence still holds
    # stones. Production keeps such a player on the sequence core until that sequence is consumed.
    $env:DOMINORUSH_CORE = 'line'
    Write-Host "Domino Rush LOCAL PILOT (several players on this machine; real config, data in data\pilot)"
    Write-Host "  Game: http://localhost:$Port/   Each tab picks a player name in the strip at the top.   (Ctrl+C to stop)"
    Write-Host "  Core: line (forced for the pilot; every name plays the current line)"
}
else {
    if ($DevAdmin) { $arguments += '--dev-admin' }
    Write-Host "Domino Rush local prototype on http://localhost:$Port/ (Ctrl+C to stop)"
}

& $dotnet @arguments
exit $LASTEXITCODE


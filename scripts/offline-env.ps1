# Dot-source before any dotnet command:  . .\scripts\offline-env.ps1
# Process-scoped settings that keep the approved .NET SDK from contacting any network
# during restore, build, test or run. Compatible with Windows PowerShell 5.1.

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:MSBUILDDISABLENODEREUSE = '1'
$env:NUGET_CERT_REVOCATION_MODE = 'offline'

# Black-hole proxy: any HTTP(S) client honouring proxy variables fails fast instead of
# reaching a network. Loopback stays direct so local API specs can reach the test server.
$env:HTTP_PROXY = 'http://127.0.0.1:9'
$env:HTTPS_PROXY = 'http://127.0.0.1:9'
$env:ALL_PROXY = 'http://127.0.0.1:9'
$env:NO_PROXY = 'localhost,127.0.0.1,::1'

$global:DominoRushRoot = Split-Path -Parent $PSScriptRoot

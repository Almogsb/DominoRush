# Builds a release package of the server, offline, with the approved SDK only.
#   powershell -ExecutionPolicy Bypass -File scripts\package-release.ps1 [-Version 1.1.0] [-Output releases] [-Force]
#   powershell -ExecutionPolicy Bypass -File scripts\package-release.ps1 -AppDirectory src\DominoRush.Server\bin\Release\net10.0 [-Version <its version>]
#
# dotnet publish (framework-dependent, Release, -p:Version=<version>) writes into <Output>\.artifacts through
# --artifacts-path, never into the projects' bin\Release or bin\Debug, which a running server keeps locked. The package
# <Output>\DominoRush-<version>\ holds:
#   app\                    the published server (DominoRush.*.dll and .pdb, deps.json, runtimeconfig.json)
#   config\                 the installed configs game-config.v*.json and game-config.schema.json (never config\dev)
#   wwwroot\                the web client (never wwwroot\dev: the deployment never runs the dev sandbox)
#   scripts\                install, rollback, start, stop, launch and common release scripts, backup-data, restore-data
#   deployment.md, THIRD_PARTY_NOTICES.md
#   release-manifest.json   product, version, creation time (UTC), SDK version, runtime frameworks, data formats and
#                           every file with its size and SHA-256
# and <Output>\DominoRush-<version>.zip holds the same files. The server binary must report the package version
# (DominoRush.Server.dll --version). The version defaults to <Version> in Directory.Build.props.
# -AppDirectory packages an already-built server folder instead of publishing (the deployment specs use it to avoid a
# second publish); -Version must then be the version that binary reports, and defaults to it.
# A packaged version is never overwritten unless -Force is given: one version number names one build.
# -SignThumbprint signs every app DLL with the Authenticode certificate from CurrentUser\My.
param(
    [string]$Version = '',
    [string]$Output = '',
    [string]$AppDirectory = '',
    [switch]$Force,
    [string]$SignThumbprint = ''
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'offline-env.ps1')
. (Join-Path $PSScriptRoot 'release-common.ps1')
$root = $global:DominoRushRoot
$script:DeployAction = 'package'

function Exit-Package([string]$Reason) {
    Write-Host "FAIL  $Reason"
    exit 1
}

$Output = if ($Output) { Resolve-FullPath $Output } else { Join-Path $root 'releases' }
if ($AppDirectory) { $AppDirectory = Resolve-FullPath $AppDirectory }
New-Item -ItemType Directory -Path $Output -Force | Out-Null
# dotnet picks its SDK from global.json in the working directory: the pinned, approved SDK only from the repository.
Set-Location -LiteralPath $root

# The server binary to package.
$publishMode = -not $AppDirectory
if ($publishMode) {
    if (-not $Version) {
        $props = [System.IO.File]::ReadAllText((Join-Path $root 'Directory.Build.props'))
        $match = [regex]::Match($props, '<Version>\s*([^<\s]+)\s*</Version>')
        if (-not $match.Success) { Exit-Package 'no <Version> in Directory.Build.props; pass -Version.' }
        $Version = $match.Groups[1].Value
    }
    if (-not (Test-ReleaseVersion $Version)) { Exit-Package "invalid version '$Version' (use x.y.z or x.y.z-label)." }
    $artifacts = Join-Path $Output '.artifacts'
    $appSource = Join-Path $artifacts 'publish\DominoRush.Server\release'
    # A clean publish folder: files of an earlier build must never slip into this package.
    if (Test-Path -LiteralPath $appSource) { Remove-Item -LiteralPath $appSource -Recurse -Force }
    $project = Join-Path $root 'src\DominoRush.Server\DominoRush.Server.csproj'
    Write-Host "Publishing DominoRush.Server $Version (Release, framework-dependent) into $artifacts"
    & dotnet publish $project -c Release --artifacts-path $artifacts "-p:Version=$Version" -p:UseAppHost=false --disable-build-servers -nodeReuse:false -v:minimal
    if ($LASTEXITCODE -ne 0) { Exit-Package "dotnet publish failed (exit code $LASTEXITCODE)." }
}
else {
    $appSource = $AppDirectory
}
if (-not (Test-Path -LiteralPath (Join-Path $appSource 'DominoRush.Server.dll') -PathType Leaf)) { Exit-Package "DominoRush.Server.dll not found in $appSource." }

# The binary reports its own version and the newest data formats it reads (Program.cs, --version).
$identityText = (& dotnet (Join-Path $appSource 'DominoRush.Server.dll') --version | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { Exit-Package "DominoRush.Server.dll --version failed (exit code $LASTEXITCODE)." }
try { $identity = $identityText | ConvertFrom-Json } catch { Exit-Package "DominoRush.Server.dll --version printed no JSON: $identityText" }
if (-not $Version) { $Version = [string]$identity.version }
if (-not (Test-ReleaseVersion $Version)) { Exit-Package "invalid version '$Version' (use x.y.z or x.y.z-label)." }
if ([string]$identity.version -cne $Version) { Exit-Package "the server binary in $appSource reports version '$($identity.version)', not '$Version'." }
if ([string]$identity.product -cne 'DominoRush' -or [int]$identity.playerSchemaVersion -lt 1 -or [int]$identity.runSchemaVersion -lt 1) { Exit-Package "unexpected build identity: $identityText" }

$name = "DominoRush-$Version"
$packageDirectory = Join-Path $Output $name
$zipPath = Join-Path $Output "$name.zip"
if (((Test-Path -LiteralPath $packageDirectory) -or (Test-Path -LiteralPath $zipPath)) -and -not $Force) {
    Exit-Package "$name is already packaged in $Output. One version number names one build: use another -Version, or -Force to replace it."
}

$staging = Join-Path $Output ('.staging-' + [Guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $staging -Force | Out-Null

    # app\: the server, its project assemblies and the SQLite native runtime. The apphost exe, IIS web.config and
    # static web asset manifests are not used (the scripts run dotnet.exe; static files come from wwwroot\).
    $app = Join-Path $staging 'app'
    New-Item -ItemType Directory -Path $app -Force | Out-Null
    foreach ($item in @(Get-ChildItem -LiteralPath $appSource -Force)) {
        if ($item.PSIsContainer) {
            if ($item.Name -ieq 'wwwroot') { continue }
            if ($item.Name -ieq 'runtimes') {
                # Microsoft.Data.Sqlite carries native SQLite under runtimes; the Windows x64 pilot needs this one.
                $native = Join-Path $item.FullName 'win-x64\native\e_sqlite3.dll'
                if (Test-Path -LiteralPath $native) {
                    $nativeTarget = Join-Path $app 'runtimes\win-x64\native'
                    New-Item -ItemType Directory -Path $nativeTarget -Force | Out-Null
                    Copy-Item -LiteralPath $native -Destination $nativeTarget
                }
                continue
            }
            Exit-Package "unexpected directory $($item.FullName) in the server output; a framework-dependent build without packages has none."
        }
        if ($item.Name -match '(?i)\.(exe)$' -or $item.Name -ieq 'web.config' -or $item.Name -match '(?i)\.staticwebassets\..*json$') { continue }
        if ($item.Name -notmatch '(?i)\.(dll|pdb)$' -and $item.Name -notmatch '(?i)^DominoRush\.Server\.(deps|runtimeconfig)\.json$') {
            Exit-Package "unexpected file $($item.FullName) in the server output."
        }
        Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $app $item.Name)
    }

    $config = Join-Path $staging 'config'
    New-Item -ItemType Directory -Path $config -Force | Out-Null
    $configs = @(Get-ChildItem -LiteralPath (Join-Path $root 'config') -File -Filter 'game-config.v*.json')
    if ($configs.Count -eq 0) { Exit-Package 'no config\game-config.v*.json found.' }
    foreach ($file in $configs + @(Get-Item -LiteralPath (Join-Path $root 'config\game-config.schema.json'))) {
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $config $file.Name)
    }

    # Monthly adventures (continuation spec 7): the server refuses to start on an invalid season file, so all ship together.
    $seasonSource = Join-Path $root 'config\seasons'
    if (Test-Path -LiteralPath $seasonSource) {
        $seasonTarget = Join-Path $config 'seasons'
        New-Item -ItemType Directory -Path $seasonTarget -Force | Out-Null
        foreach ($file in @(Get-ChildItem -LiteralPath $seasonSource -File -Filter '*.json')) {
            Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $seasonTarget $file.Name)
        }
    }

    # Build/topple levels (ADR-0043): versioned content beside the economy config; an invalid level refuses the start.
    $levelSource = Join-Path $root 'config\build\levels'
    if (Test-Path -LiteralPath $levelSource) {
        $levelTarget = Join-Path $config 'build\levels'
        New-Item -ItemType Directory -Path $levelTarget -Force | Out-Null
        foreach ($file in @(Get-ChildItem -LiteralPath $levelSource -File -Filter '*.json')) {
            Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $levelTarget $file.Name)
        }
    }

    $rewardSource = Join-Path $root 'config\build\rewards.json'
    if (Test-Path -LiteralPath $rewardSource) {
        $buildConfig = Join-Path $config 'build'
        New-Item -ItemType Directory -Path $buildConfig -Force | Out-Null
        Copy-Item -LiteralPath $rewardSource -Destination (Join-Path $buildConfig 'rewards.json')
    }

    $webSource = Join-Path $root 'src\DominoRush.Server\wwwroot'
    $webTarget = Join-Path $staging 'wwwroot'
    foreach ($file in @(Get-ChildItem -LiteralPath $webSource -Recurse -File -Force)) {
        $relative = $file.FullName.Substring($webSource.Length + 1)
        if ($relative -match '(?i)^dev\\') { continue }
        $destination = Join-Path $webTarget $relative
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $destination
    }

    $scripts = Join-Path $staging 'scripts'
    New-Item -ItemType Directory -Path $scripts -Force | Out-Null
    foreach ($scriptName in 'install-release.ps1', 'rollback-release.ps1', 'start-release.ps1', 'stop-release.ps1', 'release-launch.ps1', 'release-common.ps1', 'backup-data.ps1', 'restore-data.ps1', 'verify-signatures.ps1', 'install-autostart.ps1', 'uninstall-autostart.ps1') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $scriptName) -Destination (Join-Path $scripts $scriptName)
    }
    Copy-Item -LiteralPath (Join-Path $root 'docs\deployment.md') -Destination (Join-Path $staging 'deployment.md')
    Copy-Item -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Destination (Join-Path $staging 'THIRD_PARTY_NOTICES.md')

    if ($SignThumbprint) {
        & (Join-Path $PSScriptRoot 'sign-package.ps1') -AppDirectory $app -Thumbprint $SignThumbprint
        if ($LASTEXITCODE -ne 0 -or -not $?) { Exit-Package "signing the app folder failed." }
    }
    $files = New-Object System.Collections.Generic.List[object]
    foreach ($file in @(Get-ChildItem -LiteralPath $staging -Recurse -File -Force)) {
        $files.Add([pscustomobject]@{
            path = $file.FullName.Substring($staging.Length + 1).Replace('\', '/')
            bytes = $file.Length
            sha256 = Get-Sha256 $file.FullName
        })
    }

    $sortedFiles = @($files.ToArray() | Sort-Object -Property path -CaseSensitive)
    $runtimeConfig = Read-JsonFile (Join-Path $app 'DominoRush.Server.runtimeconfig.json')
    $frameworks = @($runtimeConfig.runtimeOptions.frameworks | ForEach-Object { [pscustomobject]@{ name = $_.name; version = $_.version } })
    $manifest = [pscustomobject]@{
        format = 1
        product = 'DominoRush'
        version = $Version
        createdAt = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
        sdkVersion = (& dotnet --version | Out-String).Trim()
        source = $(if ($publishMode) { 'dotnet publish -c Release' } else { 'prebuilt app directory' })
        entryPoint = 'app/DominoRush.Server.dll'
        runtimeFrameworks = $frameworks
        dataFormats = [pscustomobject]@{ playerSchemaVersion = [int]$identity.playerSchemaVersion; runSchemaVersion = [int]$identity.runSchemaVersion }
        files = $sortedFiles
    }
    [System.IO.File]::WriteAllText((Join-Path $staging 'release-manifest.json'), (ConvertTo-Json -InputObject $manifest -Depth 6), (New-Object System.Text.UTF8Encoding($false)))
    $problems = Get-ReleaseProblems $staging $manifest
    if ($problems.Count -gt 0) { Exit-Package "the package does not verify against its own manifest: $($problems -join '; ')" }

    if (Test-Path -LiteralPath $packageDirectory) { Remove-Item -LiteralPath $packageDirectory -Recurse -Force }
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    Move-Item -LiteralPath $staging -Destination $packageDirectory

    # Forward-slash entry names (the zip format), sorted, the manifest first.
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $entries = @('release-manifest.json') + @($sortedFiles | ForEach-Object { $_.path })
        foreach ($entry in $entries) {
            $source = Join-Path $packageDirectory $entry.Replace('/', '\')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $source, $entry, [System.IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally { $archive.Dispose() }
}
finally {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue }
}

$manifestSha = Get-Sha256 (Join-Path $packageDirectory 'release-manifest.json')
Write-Host "Version: $Version"
Write-Host "Package folder: $packageDirectory"
Write-Host "Package zip: $zipPath"
Write-Host "Manifest SHA-256: $manifestSha"
Write-Host "Zip SHA-256: $(Get-Sha256 $zipPath)"
Write-Host ("PASS  DominoRush {0} packaged: {1} files, player schema {2}, run schema {3}; install it with scripts\install-release.ps1 -Package {4} -DeployRoot <directory> [-ExpectedManifestSha256 {5}]" -f $Version, $sortedFiles.Count, $identity.playerSchemaVersion, $identity.runSchemaVersion, $zipPath, $manifestSha)
exit 0





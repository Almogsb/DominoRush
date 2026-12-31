# Shared functions of the release scripts (package-release, install-release, rollback-release, start-release,
# stop-release and release-launch). Dot-source it; it only defines functions and script variables.
#
# Deployment root layout (docs/deployment.md):
#   current.json                 current version, the version a rollback returns to, the pre-upgrade backup, port,
#                                data directory and the history of installs and rollbacks
#   server.pid.json              PID file of the managed server: PID, process start time, version, port, app, logs
#   .deploy.lock                 held while a release script changes the deployment
#   versions\<version>\          unpacked packages, verified against their release-manifest.json before every start
#   backups\pre-<version>-<timestamp>\   backup-data.ps1 copies taken before each install, with the server stopped
#   logs\                        deploy.log and the output of every server start
#   data\                        player data (the default; -DataDirectory at the first install)
# Windows PowerShell 5.1 built-ins only. Nothing here contacts a network: the health check calls the managed server
# on the loopback interface.

$script:ReleaseScripts = $PSScriptRoot
$script:ReleaseProduct = 'DominoRush'
$script:ManifestName = 'release-manifest.json'
$script:StateName = 'current.json'
$script:RecordName = 'server.pid.json'
$script:LockName = '.deploy.lock'
$script:ServerEntryPoint = 'app/DominoRush.Server.dll'
$script:HealthPath = '/api/v1/health'
$script:DeployAction = 'release'
$script:DeployLog = $null
$script:DeployLock = $null
$script:LaunchedServers = @{}
$script:Utf8 = New-Object System.Text.UTF8Encoding($false)

function Write-Step([string]$Message) {
    Write-Host $Message
    if ($script:DeployLog) {
        $line = '{0} {1,-9} {2}' -f [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ'), $script:DeployAction, $Message
        try { [System.IO.File]::AppendAllText($script:DeployLog, $line + "`r`n", $script:Utf8) } catch { }
    }
}

function Exit-Failure([string]$Reason) {
    Write-Step "FAIL  $Reason"
    exit 1
}

function Test-ReleaseVersion([string]$Version) {
    return [bool]($Version -cmatch '^\d{1,9}\.\d{1,9}\.\d{1,9}(-[0-9A-Za-z][0-9A-Za-z.-]{0,40})?$')
}

# Resolved against the PowerShell location, also when the path does not exist yet; no trailing separator.
function Resolve-FullPath([string]$Path) {
    $full = [System.IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path))
    if ($full.Length -gt 3) { $full = $full.TrimEnd('\') }
    return $full
}

function Test-PathInside([string]$Path, [string]$Directory) {
    $full = [System.IO.Path]::GetFullPath($Path)
    $parent = [System.IO.Path]::GetFullPath($Directory).TrimEnd('\') + '\'
    return $full.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase)
}

function Test-SamePath([string]$First, [string]$Second) {
    return [string]::Equals([System.IO.Path]::GetFullPath($First).TrimEnd('\'), [System.IO.Path]::GetFullPath($Second).TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)
}

function Get-Sha256([string]$Path) {
    if (-not $script:Sha256) { $script:Sha256 = [System.Security.Cryptography.SHA256]::Create() }
    $stream = [System.IO.File]::OpenRead($Path)
    try { $hash = $script:Sha256.ComputeHash($stream) } finally { $stream.Dispose() }
    return ([System.BitConverter]::ToString($hash) -replace '-', '').ToLowerInvariant()
}

function Get-InnermostException($Exception) {
    $current = $Exception
    while ($current.InnerException) { $current = $current.InnerException }
    return $current
}

function Read-JsonFile([string]$Path) {
    return ([System.IO.File]::ReadAllText($Path, $script:Utf8) | ConvertFrom-Json)
}

# Temporary file then an atomic replace, so a crash never leaves a half-written state or PID file.
function Write-JsonFile([string]$Path, $Value) {
    $temp = "$Path.tmp"
    [System.IO.File]::WriteAllText($temp, (ConvertTo-Json -InputObject $Value -Depth 10), $script:Utf8)
    for ($attempt = 1; ; $attempt++) {
        try {
            if ([System.IO.File]::Exists($Path)) {
                [System.IO.File]::Replace($temp, $Path, [System.Management.Automation.Language.NullString]::Value)
            }
            else {
                [System.IO.File]::Move($temp, $Path)
            }
            return
        }
        catch {
            if ($attempt -ge 10) { throw }
            Start-Sleep -Milliseconds (25 * $attempt)
        }
    }
}

# One argument string for Start-Process, which joins its arguments without quoting them (CommandLineToArgvW rules).
function ConvertTo-ArgumentString([string[]]$Arguments) {
    $parts = New-Object System.Collections.Generic.List[string]
    foreach ($argument in $Arguments) {
        if ($argument -ne '' -and $argument -notmatch '[\s"]') { $parts.Add($argument); continue }
        $builder = New-Object System.Text.StringBuilder
        [void]$builder.Append('"')
        $backslashes = 0
        foreach ($c in $argument.ToCharArray()) {
            if ($c -eq [char]'\') { $backslashes++; continue }
            if ($c -eq [char]'"') { [void]$builder.Append([char]'\', 2 * $backslashes + 1) }
            elseif ($backslashes -gt 0) { [void]$builder.Append([char]'\', $backslashes) }
            [void]$builder.Append($c)
            $backslashes = 0
        }
        if ($backslashes -gt 0) { [void]$builder.Append([char]'\', 2 * $backslashes) }
        [void]$builder.Append('"')
        $parts.Add($builder.ToString())
    }
    return ($parts -join ' ')
}

# The arguments of a Windows command line (CommandLineToArgvW rules), to check what a process was started with.
function Split-CommandLine([string]$CommandLine) {
    $tokens = New-Object System.Collections.Generic.List[string]
    $current = New-Object System.Text.StringBuilder
    $inQuotes = $false
    $hasToken = $false
    $backslashes = 0
    foreach ($c in $CommandLine.ToCharArray()) {
        if ($c -eq [char]'\') { $backslashes++; $hasToken = $true; continue }
        if ($c -eq [char]'"') {
            if ($backslashes -gt 0) { [void]$current.Append([char]'\', [int][Math]::Floor($backslashes / 2)) }
            if ($backslashes % 2 -eq 1) { [void]$current.Append([char]'"') } else { $inQuotes = -not $inQuotes }
            $backslashes = 0
            $hasToken = $true
            continue
        }
        if ($backslashes -gt 0) { [void]$current.Append([char]'\', $backslashes); $backslashes = 0 }
        if (-not $inQuotes -and ($c -eq [char]' ' -or $c -eq [char]"`t")) {
            if ($hasToken) { $tokens.Add($current.ToString()); [void]$current.Clear(); $hasToken = $false }
            continue
        }
        [void]$current.Append($c)
        $hasToken = $true
    }
    if ($backslashes -gt 0) { [void]$current.Append([char]'\', $backslashes) }
    if ($hasToken) { $tokens.Add($current.ToString()) }
    return ,$tokens.ToArray()
}

# ---------------------------------------------------------------------------------------------------------------
# Release manifest

function Test-SafeRelativePath([string]$Relative) {
    if ([string]::IsNullOrEmpty($Relative) -or $Relative.Length -gt 200) { return $false }
    if ($Relative -match '[\\:<>"|?*\x00-\x1f]' -or $Relative.StartsWith('/')) { return $false }
    foreach ($segment in $Relative.Split('/')) {
        if ($segment -eq '' -or $segment -eq '.' -or $segment -eq '..' -or $segment.EndsWith('.') -or $segment.EndsWith(' ')) { return $false }
    }
    return $true
}

function Assert-ReleaseManifest($Manifest) {
    if (-not $Manifest) { throw 'the release manifest is empty.' }
    if ($Manifest.format -ne 1) { throw "unsupported release manifest format '$($Manifest.format)'." }
    if ([string]$Manifest.product -cne $script:ReleaseProduct) { throw "not a $($script:ReleaseProduct) release (product '$($Manifest.product)')." }
    if (-not (Test-ReleaseVersion ([string]$Manifest.version))) { throw "invalid version '$($Manifest.version)' in the release manifest." }
    if ([string]$Manifest.entryPoint -cne $script:ServerEntryPoint) { throw "unexpected entry point '$($Manifest.entryPoint)' in the release manifest." }
    $files = @($Manifest.files | Where-Object { $_ })
    if ($files.Count -eq 0) { throw 'the release manifest lists no files.' }
    if (@($files | Where-Object { [string]$_.path -ceq $script:ServerEntryPoint }).Count -ne 1) { throw "the release manifest does not list $($script:ServerEntryPoint)." }
}

function Read-ReleaseManifest([string]$Directory) {
    $path = Join-Path $Directory $script:ManifestName
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "$($script:ManifestName) not found in $Directory." }
    try { $manifest = Read-JsonFile $path }
    catch { throw "$($script:ManifestName) in $Directory is not valid JSON." }
    Assert-ReleaseManifest $manifest
    return $manifest
}

# Problems of a package directory against its manifest; an empty list means every listed file is present with its
# size and SHA-256 (sizes only with -SizesOnly) and nothing else is there.
function Get-ReleaseProblems([string]$Directory, $Manifest, [switch]$SizesOnly) {
    $problems = New-Object System.Collections.Generic.List[string]
    $root = [System.IO.Path]::GetFullPath($Directory).TrimEnd('\')
    $present = @{}
    if (Test-Path -LiteralPath $root -PathType Container) {
        foreach ($file in @(Get-ChildItem -LiteralPath $root -Recurse -Force -File)) {
            if ($file.Name -ceq $script:ManifestName -and $file.DirectoryName.TrimEnd('\') -ieq $root) { continue }
            $present[$file.FullName.ToLowerInvariant()] = $file
        }
    }
    $expected = @{}
    foreach ($entry in @($Manifest.files)) {
        $relative = [string]$entry.path
        if (-not (Test-SafeRelativePath $relative) -or $relative -ieq $script:ManifestName) { $problems.Add("unsafe path '$relative'"); continue }
        $full = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($root, $relative.Replace('/', '\')))
        if (-not $full.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) { $problems.Add("unsafe path '$relative'"); continue }
        $key = $full.ToLowerInvariant()
        if ($expected.ContainsKey($key)) { $problems.Add("listed twice: $relative"); continue }
        $expected[$key] = $true
        $file = $present[$key]
        if (-not $file) { $problems.Add("missing $relative"); continue }
        if ($file.Length -ne [long]$entry.bytes) { $problems.Add("size differs: $relative"); continue }
        if (-not $SizesOnly -and (Get-Sha256 $file.FullName) -ne ([string]$entry.sha256).ToLowerInvariant()) { $problems.Add("SHA-256 differs: $relative") }
    }
    foreach ($key in @($present.Keys | Sort-Object)) {
        if (-not $expected.ContainsKey($key)) { $problems.Add("not in the manifest: $($present[$key].FullName.Substring($root.Length + 1))") }
    }
    return ,$problems
}

# Same files with the same hashes: a package and an installed version of it.
function Get-ManifestFingerprint($Manifest) {
    $lines = @($Manifest.files) | ForEach-Object { '{0}|{1}|{2}' -f $_.path, $_.bytes, ([string]$_.sha256).ToLowerInvariant() } | Sort-Object
    return ([string]$Manifest.version) + "`n" + ($lines -join "`n")
}

# Copies a package folder with .NET calls (Copy-Item is slow per file); the caller verifies the copy.
function Copy-ReleaseFolder([string]$Source, [string]$Destination) {
    $from = [System.IO.Path]::GetFullPath($Source).TrimEnd('\')
    $to = [System.IO.Path]::GetFullPath($Destination).TrimEnd('\')
    foreach ($file in [System.IO.Directory]::GetFiles($from, '*', [System.IO.SearchOption]::AllDirectories)) {
        $target = $to + $file.Substring($from.Length)
        [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($target))
        [System.IO.File]::Copy($file, $target, $false)
    }
}

# The manifest of a zip or folder package without unpacking it, and the SHA-256 of its bytes.
function Read-PackageManifest([string]$PackagePath) {
    if (Test-Path -LiteralPath $PackagePath -PathType Container) {
        $manifest = Read-ReleaseManifest $PackagePath
        return [pscustomobject]@{ Manifest = $manifest; Sha256 = (Get-Sha256 (Join-Path $PackagePath $script:ManifestName)) }
    }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    try { $archive = [System.IO.Compression.ZipFile]::OpenRead($PackagePath) }
    catch { throw "not a readable zip archive: $((Get-InnermostException $_.Exception).Message)" }
    try {
        $entries = @($archive.Entries | Where-Object { $_.FullName -ceq $script:ManifestName })
        if ($entries.Count -ne 1) { throw "the archive has no $($script:ManifestName) at its root." }
        $buffer = New-Object System.IO.MemoryStream
        $stream = $entries[0].Open()
        try { $stream.CopyTo($buffer) } finally { $stream.Dispose() }
        $bytes = $buffer.ToArray()
    }
    finally { $archive.Dispose() }
    if (-not $script:Sha256) { $script:Sha256 = [System.Security.Cryptography.SHA256]::Create() }
    $sha = ([System.BitConverter]::ToString($script:Sha256.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant()
    try { $manifest = $script:Utf8.GetString($bytes) | ConvertFrom-Json }
    catch { throw "$($script:ManifestName) in the archive is not valid JSON." }
    Assert-ReleaseManifest $manifest
    return [pscustomobject]@{ Manifest = $manifest; Sha256 = $sha }
}

# Unpacks a release zip. Every entry is checked against the manifest inside the archive (missing, extra or resized
# files, unsafe paths, then every SHA-256) before anything is written; the unpacked files are verified again before
# every start.
function Expand-ReleaseArchive([string]$ZipPath, [string]$Destination) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $root = [System.IO.Path]::GetFullPath($Destination).TrimEnd('\')
    $problems = New-Object System.Collections.Generic.List[string]
    try { $archive = [System.IO.Compression.ZipFile]::OpenRead($ZipPath) }
    catch { $problems.Add("not a readable zip archive: $((Get-InnermostException $_.Exception).Message)"); return ,$problems }
    try {
        $files = @($archive.Entries | Where-Object { -not ($_.FullName.EndsWith('/') -or $_.FullName.EndsWith('\')) })
        $manifestEntries = @($files | Where-Object { $_.FullName -ceq $script:ManifestName })
        if ($manifestEntries.Count -ne 1) { $problems.Add("the archive has no $($script:ManifestName) at its root"); return ,$problems }
        $reader = New-Object System.IO.StreamReader($manifestEntries[0].Open(), $script:Utf8)
        try { $text = $reader.ReadToEnd() } finally { $reader.Dispose() }
        try { $manifest = $text | ConvertFrom-Json } catch { $problems.Add("$($script:ManifestName) in the archive is not valid JSON"); return ,$problems }
        try { Assert-ReleaseManifest $manifest } catch { $problems.Add($_.Exception.Message); return ,$problems }

        $listed = @{}
        foreach ($entry in @($manifest.files)) { $listed[([string]$entry.path).ToLowerInvariant()] = $entry }
        $seen = @{}
        foreach ($entry in $files) {
            $name = $entry.FullName.Replace('\', '/')
            if ($name -ceq $script:ManifestName) { continue }
            $key = $name.ToLowerInvariant()
            if ($seen.ContainsKey($key)) { $problems.Add("archive entry twice: $name"); continue }
            $seen[$key] = $true
            if (-not (Test-SafeRelativePath $name)) { $problems.Add("unsafe archive entry '$name'"); continue }
            if (-not $listed.ContainsKey($key)) { $problems.Add("not in the manifest: $name"); continue }
            if ($entry.Length -ne [long]$listed[$key].bytes) { $problems.Add("size differs: $name") }
        }
        foreach ($key in @($listed.Keys)) {
            if (-not $seen.ContainsKey($key)) { $problems.Add("missing $($listed[$key].path)") }
        }
        if ($problems.Count -gt 0) { return ,$problems }

        # Every SHA-256 from the archive itself, so a changed file is refused before anything is written.
        if (-not $script:Sha256) { $script:Sha256 = [System.Security.Cryptography.SHA256]::Create() }
        foreach ($entry in $files) {
            $name = $entry.FullName.Replace('\', '/')
            if ($name -ceq $script:ManifestName) { continue }
            $stream = $entry.Open()
            try { $hash = ([System.BitConverter]::ToString($script:Sha256.ComputeHash($stream)) -replace '-', '').ToLowerInvariant() } finally { $stream.Dispose() }
            if ($hash -ne ([string]$listed[$name.ToLowerInvariant()].sha256).ToLowerInvariant()) { $problems.Add("SHA-256 differs: $name") }
        }
        if ($problems.Count -gt 0) { return ,$problems }

        [void][System.IO.Directory]::CreateDirectory($root)
        foreach ($entry in $files) {
            $target = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($root, $entry.FullName.Replace('/', '\')))
            if (-not $target.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "unsafe archive entry '$($entry.FullName)'." }
            [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($target))
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $false)
        }
    }
    finally { $archive.Dispose() }
    return ,$problems
}

# ---------------------------------------------------------------------------------------------------------------
# Deployment root, state and lock

function Enter-DeployLock([string]$DeployRoot) {
    $path = Join-Path $DeployRoot $script:LockName
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        try {
            $script:DeployLock = New-Object System.IO.FileStream($path, [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None, 1, [System.IO.FileOptions]::DeleteOnClose)
            return
        }
        catch {
            if ($watch.Elapsed.TotalSeconds -ge 10) { Exit-Failure "another release script is changing $DeployRoot (it holds $($script:LockName)); try again when it has finished." }
            Start-Sleep -Milliseconds 200
        }
    }
}

# Resolves the deployment root, prepares its directories, opens deploy.log and takes the deployment lock (released
# when the script exits).
function Initialize-Deployment([string]$DeployRoot, [string]$Action, [switch]$Create) {
    $script:DeployAction = $Action
    $root = Resolve-FullPath $DeployRoot
    if ([System.IO.Path]::GetPathRoot($root).TrimEnd('\') -ieq $root.TrimEnd('\')) { Exit-Failure "a drive root ($root) cannot be a deployment root; use a directory." }
    if (-not (Test-Path -LiteralPath $root -PathType Container)) {
        if (-not $Create) { Exit-Failure "no deployment at $root (the directory does not exist)." }
        New-Item -ItemType Directory -Path $root -Force | Out-Null
    }
    $names = if ($Create) { @('versions', 'backups', 'logs') } else { @('logs') }
    foreach ($name in $names) { New-Item -ItemType Directory -Path (Join-Path $root $name) -Force | Out-Null }
    $script:DeployLog = Join-Path $root 'logs\deploy.log'
    Enter-DeployLock $root
    return $root
}

function New-DeployState([string]$DataDirectory, [int]$Port) {
    return [pscustomobject]@{
        format = 1
        current = $null
        previous = $null
        preUpgradeBackup = $null
        port = $Port
        dataDirectory = $DataDirectory
        updatedAt = $null
        history = @()
    }
}

function Get-DeployState([string]$DeployRoot) {
    $path = Join-Path $DeployRoot $script:StateName
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    try { $raw = Read-JsonFile $path }
    catch { Exit-Failure "$path is not valid JSON; repair it from the history in logs\deploy.log before using the release scripts." }
    if ($raw.format -ne 1) { Exit-Failure "unsupported $($script:StateName) format '$($raw.format)' in $DeployRoot." }
    $state = New-DeployState ([string]$raw.dataDirectory) ([int]$raw.port)
    $state.current = if ($raw.current) { [string]$raw.current } else { $null }
    $state.previous = if ($raw.previous) { [string]$raw.previous } else { $null }
    $state.preUpgradeBackup = if ($raw.preUpgradeBackup) { [string]$raw.preUpgradeBackup } else { $null }
    $state.updatedAt = $raw.updatedAt
    $state.history = if ($raw.history) { @($raw.history) } else { @() }
    return $state
}

function Save-DeployState([string]$DeployRoot, $State) {
    $State.updatedAt = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
    Write-JsonFile (Join-Path $DeployRoot $script:StateName) $State
}

function Add-DeployHistory($State, [string]$Action, [string]$Version, [string]$From, [string]$Result, [string]$Detail) {
    $entry = [pscustomobject]@{
        at = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
        action = $Action
        version = $Version
        from = $(if ($From) { $From } else { $null })
        result = $Result
        detail = $Detail
    }
    $history = @(@($State.history) + $entry)
    if ($history.Count -gt 100) { $history = @($history[($history.Count - 100)..($history.Count - 1)]) }
    $State.history = $history
}

function Get-VersionDirectory([string]$DeployRoot, [string]$Version) {
    return Join-Path (Join-Path $DeployRoot 'versions') $Version
}

# Problems of an installed version against its manifest (an empty list means it can be started) and the manifest.
function Test-InstalledVersion([string]$DeployRoot, [string]$Version) {
    $problems = New-Object System.Collections.Generic.List[string]
    $directory = Get-VersionDirectory $DeployRoot $Version
    if (-not (Test-Path -LiteralPath $directory -PathType Container)) {
        $problems.Add("$directory is missing")
        return [pscustomobject]@{ Problems = $problems; Manifest = $null }
    }
    try { $manifest = Read-ReleaseManifest $directory }
    catch {
        $problems.Add($_.Exception.Message)
        return [pscustomobject]@{ Problems = $problems; Manifest = $null }
    }
    if ([string]$manifest.version -cne $Version) { $problems.Add("versions\$Version holds the package of version $($manifest.version)") }
    foreach ($problem in (Get-ReleaseProblems $directory $manifest)) { $problems.Add($problem) }
    return [pscustomobject]@{ Problems = $problems; Manifest = $manifest }
}

# The installed version's files must still match its manifest; returns the manifest or exits.
function Assert-InstalledVersion([string]$DeployRoot, [string]$Version) {
    $check = Test-InstalledVersion $DeployRoot $Version
    if ($check.Problems.Count -gt 0) {
        foreach ($problem in $check.Problems) { Write-Step "  manifest: $problem" }
        Exit-Failure "versions\$Version cannot be started: it does not match its release manifest ($($check.Problems.Count) problem(s)); it was changed or damaged after the install. Reinstall the package."
    }
    return $check.Manifest
}

# ---------------------------------------------------------------------------------------------------------------
# The managed server process

function Get-DotnetPath {
    $candidate = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    $command = @(Get-Command 'dotnet.exe' -CommandType Application -ErrorAction SilentlyContinue)
    if ($command.Count -gt 0) { return $command[0].Source }
    throw 'dotnet.exe (the approved .NET runtime) was not found.'
}

function Get-ServerRecord([string]$DeployRoot) {
    $path = Join-Path $DeployRoot $script:RecordName
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    try { return Read-JsonFile $path } catch { return [pscustomobject]@{ unreadable = $true } }
}

# State of the server named by the PID file:
#   None     no PID file;
#   Stale    the recorded process has exited (its id may now belong to another process, which is left alone);
#   Running  the process is dotnet.exe running this deployment's server, started at the recorded time;
#   Foreign  anything else: the process is never stopped and the PID file is kept for the operator.
function Get-ServerStatus([string]$DeployRoot) {
    $record = Get-ServerRecord $DeployRoot
    if (-not $record) { return [pscustomobject]@{ State = 'None'; ProcessId = 0; Record = $null; Reason = 'no PID file' } }
    $processId = 0
    if ($record.unreadable -or -not [int]::TryParse([string]$record.pid, [ref]$processId) -or $processId -le 0) {
        return [pscustomobject]@{ State = 'Foreign'; ProcessId = 0; Record = $record; Reason = "the PID file $($script:RecordName) is unreadable" }
    }
    $process = Get-Process -Id $processId -ErrorAction SilentlyContinue
    if (-not $process) { return [pscustomobject]@{ State = 'Stale'; ProcessId = $processId; Record = $record; Reason = "process $processId has exited" } }
    try { $started = $process.StartTime.ToUniversalTime() }
    catch { return [pscustomobject]@{ State = 'Foreign'; ProcessId = $processId; Record = $record; Reason = "the start time of process $processId cannot be read" } }
    $recorded = [DateTime]::MinValue
    if (-not [DateTime]::TryParse([string]$record.processStartedAt, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind, [ref]$recorded)) {
        return [pscustomobject]@{ State = 'Foreign'; ProcessId = $processId; Record = $record; Reason = 'the PID file has no valid process start time' }
    }
    if ([Math]::Abs(($started - $recorded.ToUniversalTime()).TotalMilliseconds) -ge 1) {
        return [pscustomobject]@{ State = 'Stale'; ProcessId = $processId; Record = $record; Reason = "process $processId started at $($started.ToString('o')), not at the recorded $($record.processStartedAt): the recorded server has exited and its id was reused" }
    }
    # Started by this script run (same id and start time): its command line is known, no need to read it back.
    if ($script:LaunchedServers.ContainsKey("$processId|$($started.Ticks)")) {
        return [pscustomobject]@{ State = 'Running'; ProcessId = $processId; Record = $record; Reason = 'started by this script' }
    }
    $info = $null
    try { $info = Get-CimInstance -ClassName Win32_Process -Filter "ProcessId = $processId" -ErrorAction Stop } catch { }
    if (-not $info -or -not $info.CommandLine -or -not $info.ExecutablePath) {
        return [pscustomobject]@{ State = 'Foreign'; ProcessId = $processId; Record = $record; Reason = "the command line of process $processId cannot be read" }
    }
    $tokens = Split-CommandLine ([string]$info.CommandLine)
    $app = [string]$record.app
    $argument = ''
    if ($tokens.Count -ge 2) { $argument = $tokens[1] }
    $isDotnet = [System.IO.Path]::GetFileName([string]$info.ExecutablePath) -ieq 'dotnet.exe'
    $runsApp = $false
    try { $runsApp = $app -and $argument -and (Test-SamePath $argument $app) } catch { $runsApp = $false }
    $inside = $false
    try { $inside = $app -and (Test-PathInside $app (Join-Path $DeployRoot 'versions')) } catch { $inside = $false }
    if ($isDotnet -and $runsApp -and $inside) {
        return [pscustomobject]@{ State = 'Running'; ProcessId = $processId; Record = $record; Reason = 'verified' }
    }
    return [pscustomobject]@{ State = 'Foreign'; ProcessId = $processId; Record = $record; Reason = "process $processId ($($info.ExecutablePath)) is not a server of this deployment" }
}

# Stops the managed server only after Get-ServerStatus verified that the PID is this deployment's server.
# The server is ended with Stop-Process; its writes are crash-safe (atomic replace, delete-on-close data lock,
# torn audit lines tolerated), which is what a quiescent backup after the stop relies on.
function Stop-ManagedServer([string]$DeployRoot, [int]$TimeoutSeconds = 20) {
    $status = Get-ServerStatus $DeployRoot
    $recordPath = Join-Path $DeployRoot $script:RecordName
    if ($status.State -eq 'None') {
        return [pscustomobject]@{ Ok = $true; WasRunning = $false; Version = $null; Message = 'no managed server is running' }
    }
    if ($status.State -eq 'Stale') {
        Remove-Item -LiteralPath $recordPath -Force -ErrorAction SilentlyContinue
        return [pscustomobject]@{ Ok = $true; WasRunning = $false; Version = $null; Message = "the recorded server is not running ($($status.Reason)); stale PID file removed" }
    }
    if ($status.State -eq 'Foreign') {
        return [pscustomobject]@{ Ok = $false; WasRunning = $false; Version = $null; Message = "refusing to stop PID $($status.ProcessId): $($status.Reason). Only a server started by the release scripts from $DeployRoot\versions is stopped; check that process yourself and delete $recordPath if it is not this deployment's server." }
    }
    $process = Get-Process -Id $status.ProcessId -ErrorAction SilentlyContinue
    if ($process) {
        Stop-Process -Id $status.ProcessId -Force -ErrorAction SilentlyContinue
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            return [pscustomobject]@{ Ok = $false; WasRunning = $true; Version = $status.Record.version; Message = "PID $($status.ProcessId) did not exit within $TimeoutSeconds s" }
        }
    }
    Remove-Item -LiteralPath $recordPath -Force -ErrorAction SilentlyContinue
    return [pscustomobject]@{ Ok = $true; WasRunning = $true; Version = [string]$status.Record.version; Message = "stopped DominoRush $($status.Record.version) (PID $($status.ProcessId))" }
}

function Test-PortInUse([int]$Port) {
    foreach ($address in @([System.Net.IPAddress]::Loopback, [System.Net.IPAddress]::IPv6Loopback)) {
        $listener = New-Object System.Net.Sockets.TcpListener($address, $Port)
        try { $listener.Start() }
        catch {
            $inner = Get-InnermostException $_.Exception
            if ($inner -is [System.Net.Sockets.SocketException] -and ($inner.SocketErrorCode -eq 'AddressAlreadyInUse' -or $inner.SocketErrorCode -eq 'AccessDenied')) { return $true }
        }
        finally { $listener.Stop() }
    }
    return $false
}

# A server holds data\.server.lock (exclusive, delete on close) while it runs; same check as backup-data.ps1.
function Test-DataInUse([string]$DataDirectory) {
    if (-not (Test-Path -LiteralPath $DataDirectory -PathType Container)) { return $false }
    foreach ($lock in @(Get-ChildItem -LiteralPath $DataDirectory -Recurse -Force -File -Filter '.server.lock' -ErrorAction SilentlyContinue)) {
        try {
            $stream = [System.IO.File]::Open($lock.FullName, 'Open', 'Read', 'ReadWrite, Delete')
            $stream.Dispose()
        }
        catch [System.IO.IOException] { return $true }
    }
    return $false
}

function Get-LogTail([string]$Path, [int]$Lines = 12) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path -PathType Leaf)) { return @() }
    try {
        $stream = New-Object System.IO.FileStream($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]'ReadWrite, Delete')
        $reader = New-Object System.IO.StreamReader($stream, $script:Utf8)
        try { $text = $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    catch { return @() }
    return @($text -split "`r?`n" | Where-Object { $_.Trim() -ne '' } | Select-Object -Last $Lines)
}

# Starts a version in the background through release-launch.ps1, which the Windows shell starts without handle
# inheritance: a caller whose output is piped (a spec runner, Tee-Object, a CI log) is never kept waiting for the
# server. Writes the PID file; the server output goes to logs\server-<version>-<timestamp>.out.log and .err.log.
function Start-ManagedServer([string]$DeployRoot, [string]$Version, [int]$Port, [string]$DataDirectory) {
    $versionDirectory = Get-VersionDirectory $DeployRoot $Version
    $app = Join-Path $versionDirectory 'app\DominoRush.Server.dll'
    $logs = Join-Path $DeployRoot 'logs'
    New-Item -ItemType Directory -Path $logs -Force | Out-Null
    New-Item -ItemType Directory -Path $DataDirectory -Force | Out-Null
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $base = Join-Path $logs "server-$Version-$stamp"
    for ($n = 2; Test-Path -LiteralPath "$base.out.log"; $n++) { $base = Join-Path $logs "server-$Version-$stamp-$n" }
    $recordPath = Join-Path $DeployRoot $script:RecordName
    $requestPath = "$base.launch.json"
    $errorPath = "$base.launch-error.txt"
    Remove-Item -LiteralPath $recordPath -Force -ErrorAction SilentlyContinue
    $request = [pscustomobject]@{
        dotnet = Get-DotnetPath
        arguments = @($app, '--port', [string]$Port, '--data', $DataDirectory, '--config', (Join-Path $versionDirectory 'config'), '--webroot', (Join-Path $versionDirectory 'wwwroot'))
        workingDirectory = Join-Path $versionDirectory 'app'
        outLog = "$base.out.log"
        errLog = "$base.err.log"
        recordFile = $recordPath
        errorFile = $errorPath
        version = $Version
        port = $Port
        app = $app
        dataDirectory = $DataDirectory
    }
    Write-JsonFile $requestPath $request
    $launcherArguments = ConvertTo-ArgumentString @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $script:ReleaseScripts 'release-launch.ps1'), '-RequestFile', $requestPath)
    $launcher = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList $launcherArguments -WorkingDirectory $DeployRoot -WindowStyle Hidden -PassThru
    if (-not $launcher.WaitForExit(60000)) { throw 'release-launch.ps1 did not finish within 60 s.' }
    Remove-Item -LiteralPath $requestPath -Force -ErrorAction SilentlyContinue
    if ($launcher.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $recordPath -PathType Leaf)) {
        $why = if (Test-Path -LiteralPath $errorPath) { [System.IO.File]::ReadAllText($errorPath) } else { "exit code $($launcher.ExitCode)" }
        throw "the server could not be started: $why"
    }
    $record = Read-JsonFile $recordPath
    $launched = Get-Process -Id ([int]$record.pid) -ErrorAction SilentlyContinue
    if ($launched) {
        try { $script:LaunchedServers["$($record.pid)|$($launched.StartTime.ToUniversalTime().Ticks)"] = $true } catch { }
    }
    Write-Step "Started DominoRush $($Version): PID $($record.pid), http://localhost:$Port/, data $DataDirectory"
    Write-Step "Server output: $($record.outLog)"
    return $record
}

# GET /api/v1/health on the loopback interface, without any proxy.
function Get-ServerHealth([int]$Port, [int]$TimeoutMilliseconds = 2000) {
    $request = [System.Net.WebRequest]::Create("http://127.0.0.1:$Port" + $script:HealthPath)
    $request.Proxy = $null
    $request.Timeout = $TimeoutMilliseconds
    $request.ReadWriteTimeout = $TimeoutMilliseconds
    $request.KeepAlive = $false
    $response = $null
    try { $response = $request.GetResponse() }
    catch {
        $inner = $_.Exception
        while ($inner -and -not ($inner -is [System.Net.WebException])) { $inner = $inner.InnerException }
        if ($inner -and $inner.Response) { $response = $inner.Response }
        else { return [pscustomobject]@{ Reachable = $false; Status = 0; Body = $null; Error = (Get-InnermostException $_.Exception).Message } }
    }
    try {
        $reader = New-Object System.IO.StreamReader($response.GetResponseStream(), $script:Utf8)
        try { $body = $reader.ReadToEnd() } finally { $reader.Dispose() }
        return [pscustomobject]@{ Reachable = $true; Status = [int]$response.StatusCode; Body = $body; Error = $null }
    }
    # A busy machine can stall the answer half-way; the caller tries again until its own timeout.
    catch { return [pscustomobject]@{ Reachable = $false; Status = 0; Body = $null; Error = (Get-InnermostException $_.Exception).Message } }
    finally { $response.Close() }
}

# Healthy = HTTP 200, status "ok" and exactly the expected version, from the recorded process, within the timeout.
function Wait-ServerHealthy($Record, [string]$ExpectedVersion, [int]$TimeoutSeconds) {
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $last = 'no answer yet'
    $recorded = [DateTime]::Parse([string]$Record.processStartedAt, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
    while ($true) {
        $process = Get-Process -Id ([int]$Record.pid) -ErrorAction SilentlyContinue
        $alive = $false
        if ($process) { try { $alive = [Math]::Abs(($process.StartTime.ToUniversalTime() - $recorded).TotalMilliseconds) -lt 1 } catch { $alive = $false } }
        if (-not $alive) { return [pscustomobject]@{ Ok = $false; Health = $null; Reason = "the server process (PID $($Record.pid)) exited during start-up" } }
        $answer = Get-ServerHealth ([int]$Record.port)
        if ($answer.Reachable) {
            if ($answer.Status -ne 200) { return [pscustomobject]@{ Ok = $false; Health = $null; Reason = "$($script:HealthPath) answered HTTP $($answer.Status)" } }
            $health = $null
            try { $health = $answer.Body | ConvertFrom-Json } catch { }
            if (-not $health -or $health.status -cne 'ok') { return [pscustomobject]@{ Ok = $false; Health = $health; Reason = "$($script:HealthPath) did not report status ok" } }
            if ([string]$health.version -cne $ExpectedVersion) { return [pscustomobject]@{ Ok = $false; Health = $health; Reason = "the server reports version '$($health.version)' instead of '$ExpectedVersion'" } }
            return [pscustomobject]@{ Ok = $true; Health = $health; Reason = "version $($health.version), config $($health.configVersion), started $($health.startedAt)" }
        }
        $last = $answer.Error
        if ($watch.Elapsed.TotalSeconds -ge $TimeoutSeconds) { return [pscustomobject]@{ Ok = $false; Health = $null; Reason = "no healthy answer within $TimeoutSeconds s (last: $last)" } }
        Start-Sleep -Milliseconds 100
    }
}

function Write-ServerLogTail($Record) {
    if (-not $Record) { return }
    foreach ($path in @([string]$Record.errLog, [string]$Record.outLog)) {
        $tail = @(Get-LogTail $path 10)
        if ($tail.Count -gt 0) {
            Write-Step "Last lines of $path"
            foreach ($line in $tail) { Write-Step "  > $line" }
        }
    }
}

# Verifies the installed version, starts it and waits for its health check; a failed start is stopped again.
# Never throws.
function Start-AndCheck([string]$DeployRoot, [string]$Version, [int]$Port, [string]$DataDirectory, [int]$TimeoutSeconds) {
    $check = Test-InstalledVersion $DeployRoot $Version
    if ($check.Problems.Count -gt 0) {
        foreach ($problem in $check.Problems) { Write-Step "  manifest: $problem" }
        $reason = "versions\$Version does not match its release manifest ($($check.Problems.Count) problem(s)) and was not started"
        Write-Step "Health check failed: $reason"
        return [pscustomobject]@{ Ok = $false; Health = $null; Reason = $reason }
    }
    $record = $null
    try {
        $record = Start-ManagedServer $DeployRoot $Version $Port $DataDirectory
        $result = Wait-ServerHealthy $record $Version $TimeoutSeconds
    }
    catch { $result = [pscustomobject]@{ Ok = $false; Health = $null; Reason = $_.Exception.Message } }
    if ($result.Ok) {
        Write-Step "Health check passed: $($result.Reason)"
        return $result
    }
    Write-Step "Health check failed: $($result.Reason)"
    Write-ServerLogTail $record
    $stop = Stop-ManagedServer $DeployRoot
    if ($stop.WasRunning) { Write-Step "Stopped the failed start ($($stop.Message))." }
    elseif (-not $stop.Ok) { Write-Step "WARN  $($stop.Message)" }
    return $result
}

# ---------------------------------------------------------------------------------------------------------------
# Player data

function Invoke-SiblingScript([string]$Name, [hashtable]$Parameters) {
    # In this process (a script's exit code lands in $LASTEXITCODE); every stream is captured, Write-Host included.
    $scriptPath = Join-Path $script:ReleaseScripts $Name
    $global:LASTEXITCODE = 0
    try {
        $lines = @(& $scriptPath @Parameters *>&1 | ForEach-Object { "$_" })
        $code = $global:LASTEXITCODE
    }
    catch {
        $lines = @("$Name failed: $($_.Exception.Message)")
        $code = 1
    }
    foreach ($line in $lines) { if ($line.Trim() -ne '') { Write-Step "  | $line" } }
    return [pscustomobject]@{ ExitCode = $code; Output = ($lines -join "`n") }
}

function Get-OutputValue([string]$Output, [string]$Label) {
    $match = [regex]::Match($Output, '(?m)^' + [regex]::Escape($Label) + ':\s*(?<value>.+?)\s*$')
    if ($match.Success) { return $match.Groups['value'].Value }
    return $null
}

# backup-data.ps1 into backups\pre-<version>-<timestamp>; called with the server stopped, so the copy is quiescent.
function New-PreUpgradeBackup([string]$DeployRoot, [string]$DataDirectory, [string]$Version) {
    $backups = Join-Path $DeployRoot 'backups'
    New-Item -ItemType Directory -Path $DataDirectory -Force | Out-Null
    $run = Invoke-SiblingScript 'backup-data.ps1' @{ DataDirectory = $DataDirectory; BackupRoot = $backups }
    $made = Get-OutputValue $run.Output 'Backup directory'
    if ($run.ExitCode -ne 0 -or -not $made) { throw "backup-data.ps1 failed (exit code $($run.ExitCode))." }
    $target = Join-Path $backups ('pre-{0}-{1}' -f $Version, (Split-Path -Leaf $made))
    Move-Item -LiteralPath $made -Destination $target
    return $target
}

# restore-data.ps1: verified copy, the replaced data kept as <data>.before-restore-<timestamp>.
function Restore-DataBackup([string]$Backup, [string]$DataDirectory) {
    $run = Invoke-SiblingScript 'restore-data.ps1' @{ Backup = $Backup; DataDirectory = $DataDirectory }
    if ($run.ExitCode -ne 0) { throw "restore-data.ps1 refused the restore (exit code $($run.ExitCode))." }
    return [pscustomobject]@{ Previous = (Get-OutputValue $run.Output 'Previous data kept in') }
}

# Differences between the data directory and a backup-data.ps1 backup (the lock and *.tmp are skipped, as by the
# backup). An empty list means the data is exactly what the backup holds.
function Get-DataChanges([string]$DataDirectory, [string]$Backup) {
    $changes = New-Object System.Collections.Generic.List[string]
    $manifestPath = Join-Path $Backup 'backup-manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { $changes.Add("backup manifest missing in $Backup"); return ,$changes }
    $manifest = Read-JsonFile $manifestPath
    $expected = @{}
    foreach ($entry in @($manifest.files | Where-Object { $_ })) { $expected[([string]$entry.path).Replace('/', '\').ToLowerInvariant()] = $entry }
    $seen = @{}
    if (Test-Path -LiteralPath $DataDirectory -PathType Container) {
        $root = [System.IO.Path]::GetFullPath($DataDirectory).TrimEnd('\')
        foreach ($file in @(Get-ChildItem -LiteralPath $root -Recurse -Force -File)) {
            if ($file.Name -ieq '.server.lock' -or $file.Name.EndsWith('.tmp', [StringComparison]::OrdinalIgnoreCase)) { continue }
            $relative = $file.FullName.Substring($root.Length + 1)
            $key = $relative.ToLowerInvariant()
            $seen[$key] = $true
            if (-not $expected.ContainsKey($key)) { $changes.Add("added $relative"); continue }
            $entry = $expected[$key]
            if ($file.Length -ne [long]$entry.bytes -or (Get-Sha256 $file.FullName) -ne ([string]$entry.sha256).ToLowerInvariant()) { $changes.Add("changed $relative") }
        }
    }
    foreach ($key in @($expected.Keys)) {
        if (-not $seen.ContainsKey($key)) { $changes.Add("removed $($expected[$key].path)") }
    }
    return ,$changes
}

# Newest player schema and run schema found in the data directory.
function Get-DataFormats([string]$DataDirectory) {
    $result = [pscustomobject]@{ PlayerSchema = 0; RunSchema = 0 }
    $players = Join-Path $DataDirectory 'players'
    if (-not (Test-Path -LiteralPath $players -PathType Container)) { return $result }
    foreach ($player in @(Get-ChildItem -LiteralPath $players -Directory -Force)) {
        $state = Join-Path $player.FullName 'state.json'
        if (Test-Path -LiteralPath $state -PathType Leaf) {
            $match = [regex]::Match([System.IO.File]::ReadAllText($state), '"schemaVersion"\s*:\s*(\d+)')
            if ($match.Success -and [int]$match.Groups[1].Value -gt $result.PlayerSchema) { $result.PlayerSchema = [int]$match.Groups[1].Value }
        }
        $runs = Join-Path $player.FullName 'runs'
        if (Test-Path -LiteralPath $runs -PathType Container) {
            foreach ($run in @(Get-ChildItem -LiteralPath $runs -File -Force -Filter '*.json')) {
                $match = [regex]::Match([System.IO.File]::ReadAllText($run.FullName), '"runSchemaVersion"\s*:\s*(\d+)')
                if ($match.Success -and [int]$match.Groups[1].Value -gt $result.RunSchema) { $result.RunSchema = [int]$match.Groups[1].Value }
            }
        }
    }
    return $result
}

# Player files or runs newer than a version reads: that version would refuse them (migrations are one-way).
function Get-DataCompatibilityProblems([string]$DataDirectory, $Manifest) {
    $problems = New-Object System.Collections.Generic.List[string]
    $formats = $Manifest.dataFormats
    if (-not $formats) { return ,$problems }
    $found = Get-DataFormats $DataDirectory
    if ($found.PlayerSchema -gt [int]$formats.playerSchemaVersion) {
        $problems.Add("the player files use player schema $($found.PlayerSchema), but version $($Manifest.version) reads up to schema $($formats.playerSchemaVersion)")
    }
    if ($found.RunSchema -gt [int]$formats.runSchemaVersion) {
        $problems.Add("saved topple runs use run schema $($found.RunSchema), but version $($Manifest.version) reads up to run schema $($formats.runSchemaVersion)")
    }
    return ,$problems
}

# Config versions that started sequences were stamped with but that a version does not ship.
function Get-UnshippedConfigVersions([string]$DataDirectory, $Manifest) {
    $snapshots = Join-Path $DataDirectory 'config-snapshots'
    if (-not (Test-Path -LiteralPath $snapshots -PathType Container)) { return @() }
    $shipped = @{}
    foreach ($entry in @($Manifest.files)) {
        $match = [regex]::Match([string]$entry.path, '^config/game-config\.(?<version>.+)\.json$')
        if ($match.Success) { $shipped[$match.Groups['version'].Value] = $true }
    }
    $versions = @(Get-ChildItem -LiteralPath $snapshots -File -Force -Filter '*.json' | ForEach-Object { $_.Name.Split('.')[0] } | Sort-Object -Unique)
    return @($versions | Where-Object { -not $shipped.ContainsKey($_) })
}

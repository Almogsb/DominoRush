# Git delivery helper: validate a documented commit message, commit the selected
# changes and push them to the delivery remote.
#   powershell -ExecutionPolicy Bypass -File scripts\git-ship.ps1 -Message "feat(scope): summary" -Paths docs\README.md,STATUS.md
#   ... -Message "docs: ..." -All -NoPush   (every change, including untracked files)
# With -Paths only the named files are committed; anything else already staged stays staged.
#   ... -CheckOnly   (print status + staged diff stat, change nothing)
[CmdletBinding()]
param(
    [string]$Message,
    [string[]]$Paths,
    [switch]$All,
    [switch]$NoPush,
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Find-Git {
    $cmd = Get-Command git.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    foreach ($candidate in @(
        'C:\Program Files\Git\cmd\git.exe',
        'C:\Program Files\Git\bin\git.exe',
        (Join-Path $env:LOCALAPPDATA 'Programs\Git\cmd\git.exe')
    )) {
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    throw 'git.exe not found. Install Git for Windows (winget install Git.Git) and retry.'
}

$git = Find-Git
$branch = "$(& $git rev-parse --abbrev-ref HEAD)".Trim()

if ($CheckOnly) {
    Write-Host "Branch: $branch"
    & $git status --short
    exit $LASTEXITCODE
}

if (-not $Message -or $Message.Trim().Length -eq 0) {
    throw 'A documented commit message is required: -Message "<type(scope): summary>".'
}
$pattern = '^(feat|fix|docs|test|refactor|chore|ci|build|perf|style|revert)(\([a-z0-9._/-]+\))?!?: .+'
if ($Message -notmatch $pattern) {
    throw "Commit message must follow Conventional Commits: type(scope): summary. Got: $Message"
}
$subject = ($Message -split "`n")[0].Trim()
if ($subject.Length -gt 72) {
    throw "Commit subject is $($subject.Length) chars; keep it <= 72."
}

# "powershell -File" passes a comma-separated list as one string.
# shortcut: a file name that contains a comma cannot be named, use git directly for one.
$Paths = @($Paths -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($All -eq ($Paths.Count -gt 0)) { throw 'Name the files with -Paths <file,file>, or pass -All to commit every change (not both).' }

$only = @()
if (-not $All) {
    $only = @('--') + $Paths
    # A deletion that is already staged has nothing left to add.
    foreach ($p in $Paths) {
        if (& $git diff --cached --name-only --diff-filter=D -- $p) { if (-not (Test-Path -LiteralPath $p)) { continue } }
        & $git add -- $p
        if ($LASTEXITCODE -ne 0) { throw "git add failed for $p" }
    }
}
else {
    & $git add -A
    if ($LASTEXITCODE -ne 0) { throw 'git add -A failed' }
}

$staged = & $git diff --cached --name-only @only
if (-not $staged) {
    Write-Host 'Nothing staged: no changes to commit.'
    exit 0
}
Write-Host "Staged $((($staged | Measure-Object).Count)) file(s)."

& $git commit -m $Message @only
if ($LASTEXITCODE -ne 0) { throw 'git commit failed' }

if ($NoPush) {
    Write-Host 'Committed locally (-NoPush).'
    exit 0
}

& $git push origin $branch
if ($LASTEXITCODE -ne 0) { throw "git push origin $branch failed" }

$other = & $git remote | Where-Object { $_ -ne 'origin' -and $_ -match 'gitlab' }
foreach ($remote in @($other)) {
    if ($remote) {
        & $git push $remote $branch
        if ($LASTEXITCODE -ne 0) { throw "git push $remote $branch failed" }
    }
}

Write-Host "Pushed $branch to origin."

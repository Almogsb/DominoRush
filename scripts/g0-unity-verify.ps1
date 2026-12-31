# G0/v2 Unity verification: headless core tests, Unity presentation compile check, project structure
# verify, and optional real Editor EditMode/PlayMode tests (requires an activated Unity license).
#   powershell -ExecutionPolicy Bypass -File scripts\g0-unity-verify.ps1 [-UnityVersion 6000.3.31f1] [-UnityManagedDir <path>] [-EditorTests]
# Exit code 0 only when every requested check passes.
[CmdletBinding()]
param(
    [string]$UnityVersion = '6000.3.31f1',
    [string]$UnityManagedDir = '',
    [switch]$EditorTests
)

$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path (Split-Path -Parent $PSScriptRoot)).Path
$Project = Join-Path $Root 'unity\DominoRushTumble'

$dotnet = & (Join-Path $Root 'scripts\find-dotnet.ps1') -Root $Root
if (-not $dotnet -or -not (Test-Path -LiteralPath $dotnet)) { Write-Host 'FAIL  .NET SDK 10.0.403 was not found.'; exit 2 }

if (-not $UnityManagedDir) {
    $unityCli = Get-Command unity -ErrorAction SilentlyContinue
    $installRoot = ''
    if ($unityCli) {
        try {
            $printed = & $unityCli.Source --no-banner install-path --get 2>$null | Out-String
            if ($printed -match '(?m)^path\t(.+)$') { $installRoot = $Matches[1].Trim() }
        } catch { }
    }
    if ($installRoot) {
        $candidate = Join-Path $installRoot (Join-Path $UnityVersion 'Editor\Data\Managed')
        if (Test-Path -LiteralPath $candidate) { $UnityManagedDir = $candidate }
    }
    if (-not $UnityManagedDir) {
        $fallback = "D:\Unity\Hub\Editor\$UnityVersion\Editor\Data\Managed"
        if (Test-Path -LiteralPath $fallback) { $UnityManagedDir = $fallback }
    }
}

$failed = $false
Write-Host "=== Core logic tests (Unity C# sources, headless) ==="
$coreProject = Join-Path $Root 'unity\tests\DominoRushTumble.CoreTests\DominoRushTumble.CoreTests.csproj'
& $dotnet run --project $coreProject -c Release -- --repo $Root
if ($LASTEXITCODE -ne 0) { $failed = $true; Write-Host 'FAIL  core logic tests' } else { Write-Host 'PASS  core logic tests' }

Write-Host "`n=== Unity presentation compile check (UnityEngine reference assemblies) ==="
if (-not $UnityManagedDir -or -not (Test-Path -LiteralPath (Join-Path $UnityManagedDir 'UnityEngine\UnityEngine.CoreModule.dll'))) {
    Write-Host "FAIL  Unity $UnityVersion managed assemblies not found; pass -UnityManagedDir or install the Unity Editor."
    $failed = $true
} else {
    $compileProject = Join-Path $Root 'unity\tests\DominoRushTumble.UnityCompileCheck\DominoRushTumble.UnityCompileCheck.csproj'
    & $dotnet build $compileProject -c Release "-p:UnityManagedDir=$UnityManagedDir" --disable-build-servers -v:minimal
    if ($LASTEXITCODE -ne 0) { $failed = $true; Write-Host 'FAIL  Unity presentation compile check' } else { Write-Host 'PASS  Unity presentation compile check' }
}

Write-Host "`n=== Unity project structure verify (Unity CLI, no Editor launch) ==="
$unityCli = Get-Command unity -ErrorAction SilentlyContinue
if (-not $unityCli) {
    Write-Host 'SKIP  Unity CLI not on PATH; project structure verify skipped.'
} else {
    $verify = & $unityCli.Source --no-banner projects verify $Project 2>&1 | Out-String
    if ($verify -match '(?m)\terror\t') {
        Write-Host $verify
        $failed = $true
        Write-Host 'FAIL  Unity project structure verify reported errors.'
    } else {
        Write-Host 'PASS  Unity project structure verify: no errors.'
    }
}

if ($EditorTests) {
    if (-not $unityCli) {
        Write-Host 'FAIL  -EditorTests needs the Unity CLI on PATH.'
        $failed = $true
    } else {
        $outDir = Join-Path $env:TEMP 'kilo'
        if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
        foreach ($mode in @('EditMode', 'PlayMode')) {
            Write-Host "`n=== Unity Editor $mode tests ==="
            $xml = Join-Path $outDir ("g0-unity-{0}.xml" -f $mode.ToLowerInvariant())
            Remove-Item -LiteralPath $xml -ErrorAction SilentlyContinue
            $eap = $ErrorActionPreference
            $ErrorActionPreference = 'Continue'
            try {
                $testOutput = & $unityCli.Source test $Project --mode $mode --output $xml 2>&1 | Out-String
                $testExit = $LASTEXITCODE
            } finally {
                $ErrorActionPreference = $eap
            }

            Write-Host $testOutput
            $passed = $false
            if (Test-Path -LiteralPath $xml) {
                $text = Get-Content -LiteralPath $xml -Raw
                if ($text -match '<test-run [^>]*result="Passed"') { $passed = $true }
                if ($text -match '<test-run [^>]*testcasecount="(\d+)"') { Write-Host ("{0} tests reported: {1}" -f $mode, $Matches[1]) }
            }

            if ($testExit -eq 0 -and $passed) { Write-Host "PASS  Unity Editor $mode tests" } else { $failed = $true; Write-Host "FAIL  Unity Editor $mode tests (exit $testExit)" }
        }
    }
}

Write-Host "`nUnity verification: $(if ($failed) { 'FAILED' } else { 'all checks passed' })."
if ($failed) { exit 1 }
exit 0

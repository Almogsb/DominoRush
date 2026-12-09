# Local playtest report (Phase 5): reads saved TOPPLE runs and writes a Markdown report. Local files only;
# nothing is sent anywhere.
#   powershell -ExecutionPolicy Bypass -File scripts\playtest-report.ps1 [-Newest 100] [-DataDirectory data] [-OutputDirectory data\reports]
#
# Reads data\players\*\runs\*.json (the newest -Newest by file time), skips orphan runs that no committed
# state references (a crash before the commit, ADR-0002), and reports cycles, stones per TOPPLE, rewards per
# TOPPLE by type, where rewards come from (ledger entries grouped by sourceType: Stone, Mystery, Combo and any
# later source such as Reaction), safety limits, time from the first PLACE to the TOPPLE and time between
# TOPPLEs. Runs written by later phases may add or drop fields: unknown fields are ignored, missing ones skipped.
[CmdletBinding()]
param(
    [int]$Newest = 100,
    [string]$Root = '',
    [string]$DataDirectory = '',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
# $PSScriptRoot is not populated in param() defaults under Windows PowerShell 5.1 with -File.
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (-not $DataDirectory) { $DataDirectory = Join-Path $Root 'data' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $DataDirectory 'reports' }
if ($Newest -lt 1) { Write-Host 'FAIL  -Newest must be at least 1.'; exit 1 }
$Invariant = [System.Globalization.CultureInfo]::InvariantCulture

function Format-Number($Value, [string]$Format = 'N0') {
    if ($null -eq $Value) { return '-' }
    return ([double]$Value).ToString($Format, $Invariant)
}

function Format-Percent([double]$Part, [double]$Whole) {
    if ($Whole -eq 0) { return '-' }
    return (100.0 * $Part / $Whole).ToString('N1', $Invariant) + ' %'
}

function Format-Duration($Seconds) {
    if ($null -eq $Seconds) { return '-' }
    $span = [TimeSpan]::FromSeconds([double]$Seconds)
    if ($span.TotalDays -ge 1) { return '{0}d {1:00}h {2:00}m' -f [int][math]::Floor($span.TotalDays), $span.Hours, $span.Minutes }
    if ($span.TotalHours -ge 1) { return '{0}h {1:00}m {2:00}s' -f [int][math]::Floor($span.TotalHours), $span.Minutes, $span.Seconds }
    if ($span.TotalMinutes -ge 1) { return '{0}m {1:00}s' -f [int][math]::Floor($span.TotalMinutes), $span.Seconds }
    return ([double]$Seconds).ToString('N1', $Invariant) + 's'
}

# min, median, mean and max of a list of numbers; $null values are dropped.
function Get-Stats($Values) {
    $sorted = @($Values | Where-Object { $null -ne $_ } | ForEach-Object { [double]$_ } | Sort-Object)
    if ($sorted.Count -eq 0) { return $null }
    $middle = [int][math]::Floor($sorted.Count / 2)
    $median = if ($sorted.Count % 2 -eq 1) { $sorted[$middle] } else { ($sorted[$middle - 1] + $sorted[$middle]) / 2 }
    $sum = ($sorted | Measure-Object -Sum).Sum
    return [pscustomobject]@{ Min = $sorted[0]; Median = $median; Mean = $sum / $sorted.Count; Max = $sorted[-1]; Count = $sorted.Count }
}

# Windows PowerShell 5.1 leaves ISO dates as strings; newer versions turn them into DateTime.
function Get-Instant($Value) {
    if ($null -eq $Value) { return $null }
    if ($Value -is [DateTime]) { return [DateTimeOffset]$Value }
    if ($Value -is [DateTimeOffset]) { return $Value }
    $parsed = [DateTimeOffset]::MinValue
    if ([DateTimeOffset]::TryParse([string]$Value, $Invariant, [System.Globalization.DateTimeStyles]::None, [ref]$parsed)) { return $parsed }
    return $null
}

function Get-Property($Object, [string]$Name) {
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

$players = Join-Path $DataDirectory 'players'
if (-not (Test-Path -LiteralPath $players -PathType Container)) {
    Write-Host "FAIL  No players in $DataDirectory; play a few TOPPLEs first."
    exit 1
}

$players = (Resolve-Path -LiteralPath $players).Path

# Committed runs are named in their player's state; the raw text is enough to tell orphans apart.
$stateText = @{}
foreach ($player in @(Get-ChildItem -LiteralPath $players -Directory)) {
    $state = Join-Path $player.FullName 'state.json'
    if (Test-Path -LiteralPath $state) { $stateText[$player.Name] = [System.IO.File]::ReadAllText($state) }
}

$files = @(Get-ChildItem -LiteralPath $players -Recurse -File -Filter '*.json' | Where-Object { $_.Directory.Name -eq 'runs' } | Sort-Object LastWriteTimeUtc -Descending)
$runs = New-Object System.Collections.Generic.List[object]
$orphans = 0
$unreadable = 0
foreach ($file in $files) {
    if ($runs.Count -ge $Newest) { break }
    $playerId = $file.Directory.Parent.Name
    $runId = [System.IO.Path]::GetFileNameWithoutExtension($file.Name)
    if ($stateText.ContainsKey($playerId) -and -not $stateText[$playerId].Contains('"' + $runId + '"')) { $orphans++; continue }
    try { $run = [System.IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json }
    catch { $unreadable++; continue }
    $runs.Add([pscustomobject]@{ Player = $playerId; Run = $run; CreatedAt = Get-Instant (Get-Property $run 'createdAt') })
}

if ($runs.Count -eq 0) {
    Write-Host "FAIL  No committed TOPPLE runs found under $players."
    exit 1
}

$ordered = @($runs | Sort-Object { $_.CreatedAt })
$stoneCounts = New-Object System.Collections.Generic.List[double]
$buildSeconds = New-Object System.Collections.Generic.List[double]
$gapSeconds = New-Object System.Collections.Generic.List[double]
$rewardsPerRun = @{}          # reward type -> list of per-run totals
$bySource = @{}               # source type -> reward type -> amount
$entriesBySource = @{}        # source type -> ledger entries
$typeTotals = @{}             # reward type -> amount
$depths = @{}                 # ability event depth -> count
$combos = @{}                 # combo id -> count
$versions = @{}
$safety = 0
$qualifying = 0
$lastByPlayer = @{}

foreach ($item in $ordered) {
    $run = $item.Run
    $stones = @(Get-Property $run 'stones')
    $stoneCounts.Add($stones.Count)
    $version = [string](Get-Property $run 'configVersion')
    if (-not $version) { $version = 'unknown' }
    $versions[$version] = 1 + [int]$versions[$version]
    if ((Get-Property $run 'safetyLimitReached') -eq $true) { $safety++ }
    if ((Get-Property $run 'isQualifying') -eq $true) { $qualifying++ }

    $firstPlaced = if ($stones.Count -gt 0) { Get-Instant (Get-Property $stones[0] 'placedAt') } else { $null }
    if ($null -ne $firstPlaced -and $null -ne $item.CreatedAt) { $buildSeconds.Add(($item.CreatedAt - $firstPlaced).TotalSeconds) }
    if ($null -ne $item.CreatedAt) {
        if ($lastByPlayer.ContainsKey($item.Player)) { $gapSeconds.Add(($item.CreatedAt - $lastByPlayer[$item.Player]).TotalSeconds) }
        $lastByPlayer[$item.Player] = $item.CreatedAt
    }

    $runTotals = @{}
    foreach ($entry in @(Get-Property $run 'rewardLedger')) {
        $type = [string](Get-Property $entry 'rewardType')
        $source = [string](Get-Property $entry 'sourceType')
        $amount = Get-Property $entry 'amount'
        if (-not $type -or $null -eq $amount) { continue }
        if (-not $source) { $source = 'Unknown' }
        $runTotals[$type] = [double]$runTotals[$type] + [double]$amount
        $typeTotals[$type] = [double]$typeTotals[$type] + [double]$amount
        if (-not $bySource.ContainsKey($source)) { $bySource[$source] = @{} }
        $bySource[$source][$type] = [double]$bySource[$source][$type] + [double]$amount
        $entriesBySource[$source] = 1 + [int]$entriesBySource[$source]
    }
    foreach ($type in $typeTotals.Keys) {
        if (-not $rewardsPerRun.ContainsKey($type)) { $rewardsPerRun[$type] = New-Object System.Collections.Generic.List[double] }
    }
    foreach ($type in @($rewardsPerRun.Keys)) { $rewardsPerRun[$type].Add([double]$runTotals[$type]) }

    foreach ($event in @(Get-Property $run 'abilityEvents')) {
        $depth = Get-Property $event 'depth'
        if ($null -ne $depth) { $depths[[int]$depth] = 1 + [int]$depths[[int]$depth] }
    }
    foreach ($combo in @(Get-Property $run 'comboAchievements')) {
        $id = [string](Get-Property $combo 'comboId')
        if ($id) { $combos[$id] = 1 + [int]$combos[$id] }
    }
}

# A reward type first seen in a later run has no entry for the earlier runs: they granted none of it.
foreach ($type in @($rewardsPerRun.Keys)) {
    while ($rewardsPerRun[$type].Count -lt $ordered.Count) { $rewardsPerRun[$type].Insert(0, 0) }
}

$cycles = $ordered.Count
$stones = Get-Stats $stoneCounts
$buckets = @(
    @{ Label = '1-4'; Min = 1; Max = 4 }, @{ Label = '5-9'; Min = 5; Max = 9 }, @{ Label = '10-24'; Min = 10; Max = 24 },
    @{ Label = '25-49'; Min = 25; Max = 49 }, @{ Label = '50-99'; Min = 50; Max = 99 }, @{ Label = '100+'; Min = 100; Max = [int]::MaxValue }
)
$rewardTypes = @($typeTotals.Keys | Sort-Object)
$knownSources = @('Stone', 'Mystery', 'Combo')
$sources = @($knownSources | Where-Object { $bySource.ContainsKey($_) }) + @($bySource.Keys | Where-Object { $knownSources -notcontains $_ } | Sort-Object)
$first = $ordered[0].CreatedAt
$last = $ordered[-1].CreatedAt

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('# Domino Rush local playtest report')
$lines.Add('')
$lines.Add("- Generated: $((Get-Date).ToString('yyyy-MM-dd HH:mm:ss', $Invariant)) (local time) by ``scripts\playtest-report.ps1``; local files only.")
$lines.Add("- Source: ``$players``, newest $Newest runs by file time; $cycles committed runs read, $orphans orphan runs skipped, $unreadable unreadable runs skipped.")
if ($null -ne $first) { $lines.Add("- TOPPLEs from $($first.ToString('yyyy-MM-dd HH:mm:ss', $Invariant)) to $($last.ToString('yyyy-MM-dd HH:mm:ss', $Invariant)) (UTC offset as saved).") }
$lines.Add("- Config versions: $((@($versions.Keys | Sort-Object | ForEach-Object { "$_ ($($versions[$_]))" })) -join ', ').")
$lines.Add('')
$lines.Add('## Cycles')
$lines.Add('')
$lines.Add('| Metric | Value |')
$lines.Add('|---|---:|')
$lines.Add("| TOPPLE cycles | $(Format-Number $cycles) |")
$lines.Add("| Stones placed | $(Format-Number (($stoneCounts | Measure-Object -Sum).Sum)) |")
$lines.Add("| Qualifying TOPPLEs | $(Format-Number $qualifying) ($(Format-Percent $qualifying $cycles)) |")
$lines.Add("| Safety limits reached | $(Format-Number $safety) |")
$lines.Add('')
$lines.Add('## Stones per TOPPLE')
$lines.Add('')
$lines.Add('| Min | Median | Mean | Max |')
$lines.Add('|---:|---:|---:|---:|')
$lines.Add("| $(Format-Number $stones.Min) | $(Format-Number $stones.Median 'N1') | $(Format-Number $stones.Mean 'N1') | $(Format-Number $stones.Max) |")
$lines.Add('')
$lines.Add('| Stones | TOPPLEs | Share |')
$lines.Add('|---|---:|---:|')
foreach ($bucket in $buckets) {
    $count = @($stoneCounts | Where-Object { $_ -ge $bucket.Min -and $_ -le $bucket.Max }).Count
    $lines.Add("| $($bucket.Label) | $count | $(Format-Percent $count $cycles) |")
}
$lines.Add('')
$lines.Add('## Rewards per TOPPLE')
$lines.Add('')
$lines.Add('| Reward type | Total | Min | Median | Mean | Max |')
$lines.Add('|---|---:|---:|---:|---:|---:|')
foreach ($type in $rewardTypes) {
    $stats = Get-Stats $rewardsPerRun[$type]
    $lines.Add("| $type | $(Format-Number $typeTotals[$type]) | $(Format-Number $stats.Min) | $(Format-Number $stats.Median 'N1') | $(Format-Number $stats.Mean 'N1') | $(Format-Number $stats.Max) |")
}
$lines.Add('')
$lines.Add('## Where rewards come from (ledger sourceType)')
$lines.Add('')
$lines.Add('| Source | Entries | ' + (($rewardTypes | ForEach-Object { "$_ (share)" }) -join ' | ') + ' |')
$lines.Add('|---|---:|' + (($rewardTypes | ForEach-Object { '---:' }) -join '|') + '|')
foreach ($source in $sources) {
    $cells = $rewardTypes | ForEach-Object { "$(Format-Number ([double]$bySource[$source][$_])) ($(Format-Percent ([double]$bySource[$source][$_]) ([double]$typeTotals[$_])))" }
    $lines.Add("| $source | $(Format-Number $entriesBySource[$source]) | " + ($cells -join ' | ') + ' |')
}
$lines.Add('')
foreach ($highlight in 'Combo', 'Mystery') {
    $amounts = $bySource[$highlight]
    if ($null -eq $amounts) { $amounts = @{} }
    $parts = $rewardTypes | ForEach-Object { "$_ $(Format-Percent ([double]$amounts[$_]) ([double]$typeTotals[$_]))" }
    $lines.Add("- Share from $highlight`: $($parts -join ', ').")
}
$lines.Add('')
$lines.Add('## Timing')
$lines.Add('')
$build = Get-Stats $buildSeconds
$gaps = Get-Stats $gapSeconds
$lines.Add('| Interval | Samples | Min | Median | Mean | Max |')
$lines.Add('|---|---:|---:|---:|---:|---:|')
foreach ($row in @(@{ Name = 'First PLACE to TOPPLE'; Stats = $build }, @{ Name = 'Between TOPPLEs'; Stats = $gaps })) {
    if ($null -eq $row.Stats) { $lines.Add("| $($row.Name) | 0 | - | - | - | - |"); continue }
    $s = $row.Stats
    $lines.Add("| $($row.Name) | $($s.Count) | $(Format-Duration $s.Min) | $(Format-Duration $s.Median) | $(Format-Duration $s.Mean) | $(Format-Duration $s.Max) |")
}

if ($depths.Count -gt 0 -or $combos.Count -gt 0) {
    $lines.Add('')
    $lines.Add('## Reactions and combos')
    $lines.Add('')
    if ($depths.Count -gt 0) {
        $lines.Add('- Ability events by depth: ' + ((@($depths.Keys | Sort-Object) | ForEach-Object { "depth $_ = $(Format-Number $depths[$_])" }) -join ', ') + '.')
    }
    if ($combos.Count -gt 0) {
        $lines.Add('- Combos achieved: ' + ((@($combos.Keys | Sort-Object) | ForEach-Object { "$_ $(Format-Number $combos[$_])" }) -join ', ') + '.')
    }
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$path = Join-Path (Resolve-Path -LiteralPath $OutputDirectory).Path ("playtest-{0}.md" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
[System.IO.File]::WriteAllText($path, ($lines -join "`r`n") + "`r`n", (New-Object System.Text.UTF8Encoding($false)))
Write-Host "PASS  Playtest report: $cycles TOPPLE cycles, $(Format-Number (($stoneCounts | Measure-Object -Sum).Sum)) stones"
Write-Host "Report: $path"
exit 0

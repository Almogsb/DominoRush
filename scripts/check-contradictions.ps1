# PX-05/C5: automated contradiction check across FACTS, contract, dashboard, STATUS and roadmap.
#
#   powershell -ExecutionPolicy Bypass -File scripts\check-contradictions.ps1
#       Check mode: exits 1 on any contradiction/drift between sources.
#
# Cross-checks (any mismatch = contradiction):
#   1. FACTS.md counts (generated) vs STATUS.md "Verified now" table, roadmap.json active-task evidence,
#      project-state.json meta.baselineSpecs, and the actual source (specs, configs, ADRs, browser specs).
#   2. Dashboard (project-state.json): baselineSpecs vs FACTS.md; topGaps map to open FINDINGS.md rows;
#      dimension weights/overall arithmetic; band; history shape; roadmap phase count.
#   3. Roadmap (roadmap.json): findings status vs FINDINGS.md rows; done tasks have evidence; done-phase/gate
#      consistency; active-task evidence spec counts vs FACTS.md.
#   4. API contract: api-routes.txt vs api.openapi.yaml route counts; client manifest route count.
#
# Historical records (dated STATUS.md log entries, done-task evidence snapshots) are exempt: they describe
# the state when written. Only current claims (the "Verified now" table, active tasks, dashboard meta) must
# match the generated facts.
[CmdletBinding()]
param(
    [string]$Root = ''
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path

$problems = New-Object 'System.Collections.Generic.List[string]'

function Add-Problem([string]$Message) {
    $problems.Add($Message)
    Write-Host ("DRIFT  " + $Message)
}

# ---------------------------------------------------------------------------
# 1) FACTS.md (generated) - the single source of truth for counts
# ---------------------------------------------------------------------------
$factsPath = Join-Path $Root 'docs\parallel\generated\FACTS.md'
if (-not (Test-Path -LiteralPath $factsPath)) {
    Add-Problem 'docs\parallel\generated\FACTS.md is missing; run scripts\generate-doc-facts.ps1.'
    exit 1
}
$factsText = [System.IO.File]::ReadAllText($factsPath)
$factsJson = $null
$match = [regex]::Match($factsText, '(?s)<!-- facts:json -->\s*```json\s*(?<json>\{.*?\})\s*```')
if ($match.Success) {
    try { $factsJson = $match.Groups['json'].Value | ConvertFrom-Json }
    catch { Add-Problem "FACTS.md facts:json is invalid: $($_.Exception.Message)"; exit 1 }
}
else {
    Add-Problem 'FACTS.md has no facts:json block; run scripts\generate-doc-facts.ps1.'
    exit 1
}

$specCount        = [int]$factsJson.specCount
$browserSpecCount = [int]$factsJson.browserSpecCount
$activeConfig     = [string]$factsJson.activeConfig
$configVersions   = [int]$factsJson.configVersions
$adrCount         = [int]$factsJson.adrCount
$adrHighest       = [int]$factsJson.adrHighest
$adrNext          = [string]$factsJson.adrNext
$expectedSpecs    = "$specCount/$specCount"

Write-Host "Facts: $specCount specs, $browserSpecCount browser specs, active config $activeConfig, $configVersions configs, $adrCount ADRs."

# ---------------------------------------------------------------------------
# 2) Re-verify the facts against the actual source (defense in depth; generate-doc-facts is primary)
# ---------------------------------------------------------------------------
# C# specs
$specDir = Join-Path $Root 'tests\DominoRush.SpecRunner\Specs'
if (Test-Path -LiteralPath $specDir) {
    $ids = New-Object 'System.Collections.Generic.List[string]'
    foreach ($file in @(Get-ChildItem -LiteralPath $specDir -Filter *.cs -File)) {
        foreach ($m in [regex]::Matches([System.IO.File]::ReadAllText($file.FullName), '\[Spec\("(?<id>[A-Za-z0-9]+(?:-[A-Za-z0-9]+)+)"')) {
            $ids.Add($m.Groups['id'].Value)
        }
    }
    if ($ids.Count -ne $specCount) {
        Add-Problem ("FACTS.md reports $specCount C# specs; the SpecRunner sources contain $($ids.Count).")
    }
}

# Browser specs
$browserFile = Join-Path $Root 'tests\web\presentation-specs.js'
if (Test-Path -LiteralPath $browserFile) {
    $actual = @([regex]::Matches([System.IO.File]::ReadAllText($browserFile), "(?m)^\s*spec\('(?<id>[^']+)'") | ForEach-Object { $_.Groups['id'].Value }).Count
    if ($actual -ne $browserSpecCount) {
        Add-Problem ("FACTS.md reports $browserSpecCount browser specs; presentation-specs.js has $actual.")
    }
}

# Config versions
$configDir = Join-Path $Root 'config'
$actualConfigs = @(Get-ChildItem -LiteralPath $configDir -Filter 'game-config.*.json' -File |
    Where-Object { $_.Name -ne 'game-config.schema.json' } |
    ForEach-Object { $_.Name.Substring('game-config.'.Length, $_.Name.Length - 'game-config.'.Length - '.json'.Length) })
if ($actualConfigs.Count -ne $configVersions) {
    Add-Problem ("FACTS.md reports $configVersions config versions; config\ has $($actualConfigs.Count).")
}

# ADRs
$adrDir = Join-Path $Root 'docs\adr'
if (Test-Path -LiteralPath $adrDir) {
    $adrFiles = @(Get-ChildItem -LiteralPath $adrDir -Filter '*.md' -File | Where-Object { $_.Name -match '^\d{4}-' })
    if ($adrFiles.Count -ne $adrCount) {
        Add-Problem ("FACTS.md reports $adrCount ADRs; docs\adr has $($adrFiles.Count).")
    }
    $numbers = @($adrFiles | ForEach-Object { [int]$_.Name.Substring(0, 4) } | Sort-Object)
    $highest = if ($numbers.Count -gt 0) { $numbers[-1] } else { 0 }
    if ($highest -ne $adrHighest) {
        Add-Problem ("FACTS.md highest ADR $adrHighest; docs\adr highest is $highest.")
    }
    $computedNext = ('{0:0000}' -f ($highest + 1))
    if ($computedNext -ne $adrNext) {
        Add-Problem ("FACTS.md next free ADR $adrNext; computed next is $computedNext.")
    }
}

# ---------------------------------------------------------------------------
# 3) FINDINGS.md states (used by the dashboard and roadmap cross-checks)
# ---------------------------------------------------------------------------
$findingsPath = Join-Path $Root 'docs\parallel\FINDINGS.md'
$findingStates = @{}
if (-not (Test-Path -LiteralPath $findingsPath)) {
    Add-Problem 'docs\parallel\FINDINGS.md is missing.'
}
else {
    $section = ''
    foreach ($line in [System.IO.File]::ReadAllLines($findingsPath, [System.Text.Encoding]::UTF8)) {
        if ($line -match '^##\s+(.+)$') { $section = $matches[1].Trim(); continue }
        $cells = $line.Split('|')
        if ($cells.Count -lt 5) { continue }
        $idMatch = [regex]::Match($cells[1], '\*\*(?<id>[A-Z][0-9]+)\*\*')
        if (-not $idMatch.Success) { continue }
        $fid = $idMatch.Groups['id'].Value
        if ($section -eq 'Closed findings') {
            $findingStates[$fid] = 'closed'
            continue
        }
        $stateCell = @($cells[2..($cells.Count - 2)] | Where-Object { $_.Trim() -in @('open', 'in-progress', 'closed', 'superseded') } | Select-Object -First 1)
        if ($stateCell) { $findingStates[$fid] = $stateCell.Trim() }
    }
    if ($findingStates.Count -eq 0) {
        Add-Problem 'FINDINGS.md has no finding rows; keep the open/closed tables in the documented shape.'
    }
}

# ---------------------------------------------------------------------------
# 4) project-state.json (dashboard) cross-checks
# ---------------------------------------------------------------------------
$statePath = Join-Path $Root 'docs\dashboard\project-state.json'
if (-not (Test-Path -LiteralPath $statePath)) {
    Add-Problem 'docs\dashboard\project-state.json is missing.'
}
else {
    $state = [System.IO.File]::ReadAllText($statePath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json

    # baselineSpecs must equal the generated count (DG0 truth rule).
    $meta = $state.meta
    if ($meta -and $meta.baselineSpecs -and [string]$meta.baselineSpecs -ne $expectedSpecs) {
        Add-Problem ("project-state.json meta.baselineSpecs '$($meta.baselineSpecs)' != FACTS.md '$expectedSpecs'.")
    }

    # topGaps must map to open findings.
    foreach ($dimension in @($state.dimensions)) {
        $dimId = [string]$dimension.id
        foreach ($gap in @($dimension.topGaps)) {
            $gapText = [string]$gap
            $gapMatch = [regex]::Match($gapText, '^(?<id>[A-Z][0-9]+):')
            if (-not $gapMatch.Success) {
                Add-Problem "project-state.json dimension $dimId topGap '$gapText' must start with a finding id."
            }
            else {
                $gapId = $gapMatch.Groups['id'].Value
                if (-not $findingStates.ContainsKey($gapId)) {
                    Add-Problem "project-state.json dimension $dimId topGap '$gapId' is not in FINDINGS.md."
                }
                elseif (@('open', 'in-progress') -notcontains $findingStates[$gapId]) {
                    Add-Problem "project-state.json dimension $dimId topGap '$gapId' is $($findingStates[$gapId]); only open findings may appear in topGaps."
                }
            }
        }
    }

    # Arithmetic: dimension weights sum to 1, overall = weighted mean (+/- 0.05), band matches rubric.
    $overall = [double]$state.overall
    $weightedOverall = 0.0
    $weightSum = 0.0
    foreach ($dimension in @($state.dimensions)) {
        $weightedOverall += [double]$dimension.weight * [double]$dimension.score
        $weightSum += [double]$dimension.weight
    }
    if ([math]::Abs($weightSum - 1.0) -gt 0.001) {
        Add-Problem ("project-state.json dimension weights sum to $weightSum; must be 1.000.")
    }
    if ([math]::Abs($weightedOverall - $overall) -gt 0.05) {
        Add-Problem ("project-state.json overall $overall != weighted mean $([math]::Round($weightedOverall, 2)) (+/- 0.05).")
    }
    $expectedBand = if ($overall -lt 4.5) { 'not-ready' } elseif ($overall -lt 6.0) { 'early' } elseif ($overall -lt 7.5) { 'on-track' } elseif ($overall -lt 9.0) { 'launch-capable' } else { 'exemplary' }
    if ([string]$state.band -ne $expectedBand) {
        Add-Problem ("project-state.json band '$($state.band)' != expected '$expectedBand' for overall $overall.")
    }

    # History shape.
    foreach ($entry in @($state.history)) {
        if ([string]$entry.date -notmatch '^\d{4}-\d{2}-\d{2}$') { Add-Problem "project-state.json history entry date '$($entry.date)' must be YYYY-MM-DD." }
        if ([string]$entry.gate -notmatch '^(baseline|G[0-5])$') { Add-Problem "project-state.json history entry gate '$($entry.gate)' must be baseline or G0..G5." }
    }

    $roadmapPhases = @($state.roadmap.phases)
    if ($roadmapPhases.Count -ne 6) {
        Add-Problem ("project-state.json roadmap.phases has $($roadmapPhases.Count) entries; expected 6.")
    }
}

# ---------------------------------------------------------------------------
# 5) STATUS.md cross-checks
#    Only the "Verified now" table carries current claims; the dated log at the
#    top is history and exempt.
# ---------------------------------------------------------------------------
$statusPath = Join-Path $Root 'STATUS.md'
if (-not (Test-Path -LiteralPath $statusPath)) {
    Add-Problem 'STATUS.md is missing.'
}
else {
    $statusText = [System.IO.File]::ReadAllText($statusPath)

    # Isolate the "Verified now" section (between '## Verified now' and the next '## ').
    $sectionMatch = [regex]::Match($statusText, '(?s)## Verified now\s*(?<body>.*?)(?:\r?\n## |\z)')
    $verifiedNow = if ($sectionMatch.Success) { $sectionMatch.Groups['body'].Value } else { '' }
    if (-not $sectionMatch.Success) {
        Add-Problem 'STATUS.md has no "## Verified now" section.'
    }

    # Spec-count claims in the current-state table must match FACTS.md.
    $countPattern = '(?<reported>\d+)/(?<total>\d+)\s+specs?'
    $exempt = '(?i)published|historical|history|baseline|unchanged|no behavior change|was \d|v\d+\.\d+\.\d+'
    foreach ($line in $verifiedNow -split "`r?`n") {
        $claim = [regex]::Match($line, $countPattern)
        if (-not $claim.Success) { continue }
        if ($line -match $exempt) { continue }
        $reported = [int]$claim.Groups['reported'].Value
        $total = [int]$claim.Groups['total'].Value
        if ($reported -ne $specCount -or $total -ne $specCount) {
            Add-Problem ("STATUS.md (Verified now) claims $reported/$total specs; FACTS.md has $specCount.")
        }
    }

    # The Active config row must name the generated active config.
    $activeRow = [regex]::Match($verifiedNow, '(?m)^\|\s*Active config\s*\|\s*\*\*v(?<version>\d+)\*\*')
    if ($activeRow.Success) {
        $claimedVersion = 'v' + $activeRow.Groups['version'].Value
        if ($claimedVersion -ne $activeConfig) {
            Add-Problem ("STATUS.md (Verified now) Active config row says $claimedVersion; FACTS.md active config is $activeConfig.")
        }
    }

    # Route-count claims in the current-state table must match the contract.
    $routesFile = Join-Path $Root 'contracts\api-routes.txt'
    $routeCount = 0
    if (Test-Path -LiteralPath $routesFile) {
        $routeCount = @([System.IO.File]::ReadAllLines($routesFile) | Where-Object { $_ -and -not $_.StartsWith('#') }).Count
    }
    foreach ($line in $verifiedNow -split "`r?`n") {
        $m = [regex]::Match($line, '(?<count>\d+)\s+routes\b')
        if (-not $m.Success) { continue }
        if ($line -match $exempt) { continue }
        $claimed = [int]$m.Groups['count'].Value
        if ($routeCount -gt 0 -and $claimed -ne $routeCount) {
            Add-Problem ("STATUS.md (Verified now) claims $claimed routes; contracts\api-routes.txt has $routeCount.")
        }
    }

    # The spec-suite row must positively state the current count (DOC-01 rule).
    $required = ('{0}/{0} specs passed' -f $specCount)
    if ($statusText.IndexOf($required, [System.StringComparison]::Ordinal) -lt 0) {
        Add-Problem ("STATUS.md does not state the current $required.")
    }
}

# ---------------------------------------------------------------------------
# 6) roadmap.json cross-checks
# ---------------------------------------------------------------------------
$roadmapPath = Join-Path $Root 'docs\roadmap\roadmap.json'
if (-not (Test-Path -LiteralPath $roadmapPath)) {
    Add-Problem 'docs\roadmap\roadmap.json is missing.'
}
else {
    $roadmap = Get-Content -LiteralPath $roadmapPath -Raw | ConvertFrom-Json

    # Finding status must agree with FINDINGS.md. Roadmap may record an open finding
    # as todo/active/blocked; a closed one must be done/cancelled.
    foreach ($finding in @($roadmap.findings)) {
        $fid = [string]$finding.id
        $fstatus = [string]$finding.status
        if ($findingStates.ContainsKey($fid)) {
            $registerState = $findingStates[$fid]
            $openStatuses = @('todo', 'active', 'blocked')
            $closedStatuses = @('done', 'cancelled')
            $expected = if ($registerState -in @('open', 'in-progress')) { $openStatuses } else { $closedStatuses }
            if ($expected -notcontains $fstatus) {
                Add-Problem ("roadmap.json finding $fid status '$fstatus' contradicts FINDINGS.md state '$registerState'.")
            }
        }
        else {
            Add-Problem ("roadmap.json finding $fid is not present in FINDINGS.md.")
        }
    }
    # Every FINDINGS.md open finding should be tracked in the roadmap.
    foreach ($entry in $findingStates.GetEnumerator()) {
        if (@('open', 'in-progress') -notcontains $entry.Value) { continue }
        if (@($roadmap.findings | Where-Object { [string]$_.id -eq $entry.Key }).Count -eq 0) {
            Add-Problem ("FINDINGS.md open finding $($entry.Key) is not tracked in roadmap.json.")
        }
    }

    # Done tasks must carry evidence; active-task evidence claims must match FACTS.md
    # (done-task evidence is a historical snapshot and exempt).
    foreach ($task in @($roadmap.tasks)) {
        if ([string]$task.status -eq 'done' -and @($task.evidence).Count -eq 0) {
            Add-Problem ("roadmap.json task $($task.id) is done but has no evidence.")
        }
        if ([string]$task.status -in @('active', 'todo')) {
            foreach ($e in @($task.evidence)) {
                $claim = [regex]::Match([string]$e, '(?<r>\d+)/(?<t>\d+)\s+specs')
                if ($claim.Success) {
                    $r = [int]$claim.Groups['r'].Value
                    $t = [int]$claim.Groups['t'].Value
                    if ($r -ne $specCount -or $t -ne $specCount) {
                        Add-Problem ("roadmap.json active task $($task.id) evidence claims $r/$t specs; FACTS.md has $specCount.")
                    }
                }
            }
        }
    }

    # A done phase's gate must not be active/todo.
    foreach ($phase in @($roadmap.phases)) {
        if ([string]$phase.status -ne 'done') { continue }
        $gateEntry = @($roadmap.gates | Where-Object { [string]$_.id -eq [string]$phase.gate }) | Select-Object -First 1
        if ($gateEntry -and @('active', 'todo') -contains [string]$gateEntry.status) {
            Add-Problem ("roadmap.json phase $($phase.id) is done but its gate $($phase.gate) is $($gateEntry.status).")
        }
    }

    # Exactly one gate may be active at a time.
    $activeGates = @($roadmap.gates | Where-Object { [string]$_.status -eq 'active' })
    if ($activeGates.Count -gt 1) {
        Add-Problem ("roadmap.json has $($activeGates.Count) active gates; at most one may be active.")
    }
    # The active gate must match the current phase's gate.
    $currentPhase = @($roadmap.phases | Where-Object { [string]$_.id -eq [string]$roadmap.currentPhase }) | Select-Object -First 1
    if ($currentPhase -and $activeGates.Count -eq 1) {
        if ([string]$activeGates[0].id -ne [string]$currentPhase.gate) {
            Add-Problem ("roadmap.json active gate '$($activeGates[0].id)' does not match currentPhase '$($roadmap.currentPhase)' gate '$($currentPhase.gate)'.")
        }
    }
}

# ---------------------------------------------------------------------------
# 7) API contract cross-checks
# ---------------------------------------------------------------------------
$routesFile = Join-Path $Root 'contracts\api-routes.txt'
$declaredRoutes = 0
if (Test-Path -LiteralPath $routesFile) {
    $declaredRoutes = @([System.IO.File]::ReadAllLines($routesFile) | Where-Object { $_ -and -not $_.StartsWith('#') }).Count
}

$openApiFile = Join-Path $Root 'contracts\api.openapi.yaml'
if ((Test-Path -LiteralPath $routesFile) -and (Test-Path -LiteralPath $openApiFile)) {
    $openApiRoutes = New-Object 'System.Collections.Generic.SortedSet[string]' ([System.StringComparer]::Ordinal)
    $current = $null
    foreach ($line in [System.IO.File]::ReadAllLines($openApiFile)) {
        if ($line -match '^  (?<path>/\S+):\s*$') { $current = $Matches['path']; continue }
        if ($current -and $line -match '^    (?<verb>get|post|put|delete):') {
            $null = $openApiRoutes.Add(($Matches['verb'].ToUpperInvariant() + ' ' + $current))
        }
    }
    if ($declaredRoutes -ne $openApiRoutes.Count) {
        Add-Problem ("contracts\api-routes.txt has $declaredRoutes routes; api.openapi.yaml declares $($openApiRoutes.Count).")
    }
}

$manifestName = 'tools\client\generated\client-manifest.json'
$manifestPath = Join-Path $Root $manifestName
if (-not (Test-Path -LiteralPath $routesFile)) { Add-Problem 'contracts\api-routes.txt is missing.' }
elseif (-not (Test-Path -LiteralPath $manifestPath)) { Add-Problem "$manifestName is missing." }
else {
    try { $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json } catch { $manifest = $null }
    $clientRoutes = @($manifest.routes | Where-Object { $_ } | ForEach-Object { "$($_.method) $($_.path)" })
    $contractRoutes = @([System.IO.File]::ReadAllLines($routesFile) | Where-Object { $_ -and -not $_.StartsWith('#') })
    if ($clientRoutes.Count -eq 0) { Add-Problem "$manifestName has no routes." }
    else {
        foreach ($difference in @(Compare-Object $contractRoutes $clientRoutes -CaseSensitive)) {
            $side = if ($difference.SideIndicator -eq '=>') { "$manifestName only" } else { 'contracts\api-routes.txt only' }
            Add-Problem "Route '$($difference.InputObject)' is in $side."
        }
    }
}

# ---------------------------------------------------------------------------
# REPORT
# ---------------------------------------------------------------------------
if ($problems.Count -eq 0) {
    Write-Host "PASS  No contradictions across FACTS, contract, dashboard, STATUS and roadmap."
    exit 0
}
Write-Host ("Contradiction check: {0} contradiction(s)." -f $problems.Count)
exit 1
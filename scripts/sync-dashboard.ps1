# Validate docs\dashboard\project-state.json and project it into the progress dashboard.
#
#   powershell -ExecutionPolicy Bypass -File scripts\sync-dashboard.ps1 -ValidateOnly
#       Validate ranges, weights, arithmetic, enums and history; print a summary; write nothing.
#   powershell -ExecutionPolicy Bypass -File scripts\sync-dashboard.ps1
#       The same validation, then merge health + roadmap into the dashboard status.json atomically.
#
# This is the only writer of the generated health/roadmap blocks. The dashboard lives outside the
# repository (C:\DominoRush\progress, or the folder in DOMINORUSH_PROGRESS), so the writing mode is not wired into CI or offline-check.ps1.
# All console output is ASCII; Hebrew labels stay in project-state.json and the page.
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$StatePath = '',
    [string]$DashboardPath = "$(if ($env:DOMINORUSH_PROGRESS) { $env:DOMINORUSH_PROGRESS } else { 'C:\DominoRush\progress' })\status.json",
    [switch]$ValidateOnly
)

$ErrorActionPreference = 'Stop'
# $PSScriptRoot is not populated in param() defaults under Windows PowerShell 5.1 with -File.
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (-not $StatePath) { $StatePath = Join-Path $Root 'docs\dashboard\project-state.json' }
$Invariant = [System.Globalization.CultureInfo]::InvariantCulture

function Get-Property($Object, [string]$Name) {
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

function Format-Score($Value) {
    return ([double]$Value).ToString('0.0', $Invariant)
}

function Get-Band([double]$Value) {
    if ($Value -lt 4.5) { return 'not-ready' }
    if ($Value -lt 6.0) { return 'early' }
    if ($Value -lt 7.5) { return 'on-track' }
    if ($Value -lt 9.0) { return 'launch-capable' }
    return 'exemplary'
}

$problems = New-Object 'System.Collections.Generic.List[string]'
function Add-Problem([string]$Message) { $problems.Add($Message) }

if (-not (Test-Path -LiteralPath $StatePath -PathType Leaf)) {
    Write-Host "FAIL  Project state not found: $StatePath"
    exit 1
}

try {
    $raw = [System.IO.File]::ReadAllText($StatePath, [System.Text.Encoding]::UTF8)
    $state = $raw | ConvertFrom-Json
}
catch {
    Write-Host "FAIL  Project state is not valid JSON: $($_.Exception.Message)"
    exit 1
}

# --- meta and thresholds ---------------------------------------------------
if ([int](Get-Property $state 'schemaVersion') -ne 1) { Add-Problem 'schemaVersion must be 1.' }
$meta = Get-Property $state 'meta'
if ($null -eq $meta) { Add-Problem 'meta is required.' }
else {
    foreach ($name in 'project', 'baselineDate', 'baselineSpecs', 'config', 'gaRoadmap', 'rubric', 'owner') {
        if ([string]::IsNullOrWhiteSpace([string](Get-Property $meta $name))) { Add-Problem "meta.$name is required." }
    }
    $specs = [string](Get-Property $meta 'baselineSpecs')
    if ($specs -and $specs -notmatch '^[0-9]+/[0-9]+$') {
        Add-Problem "meta.baselineSpecs must look like 238/238; found '$specs'."
    }

    # DG0 truth rule: the dashboard cites the generated count, never a hand-typed one.
    $factsPath = Join-Path $Root 'docs\parallel\generated\FACTS.md'
    if (-not (Test-Path -LiteralPath $factsPath -PathType Leaf)) {
        Add-Problem 'docs\parallel\generated\FACTS.md is missing; run scripts\generate-doc-facts.ps1.'
    }
    else {
        $factsText = [System.IO.File]::ReadAllText($factsPath, [System.Text.Encoding]::UTF8)
        $factsMatch = [regex]::Match($factsText, '<!-- facts:json -->\s*```json\s*(?<json>\{.*?\})\s*```', [System.Text.RegularExpressions.RegexOptions]::Singleline)
        if (-not $factsMatch.Success) {
            Add-Problem 'FACTS.md has no facts:json block; run scripts\generate-doc-facts.ps1.'
        }
        else {
            try { $facts = $factsMatch.Groups['json'].Value | ConvertFrom-Json }
            catch { $facts = $null; Add-Problem "FACTS.md facts:json is invalid: $($_.Exception.Message)" }
            if ($null -ne $facts -and $null -ne $facts.specCount -and $specs) {
                $generatedSpecs = "$([int]$facts.specCount)/$([int]$facts.specCount)"
                if ($specs -ne $generatedSpecs) {
                    Add-Problem "meta.baselineSpecs '$specs' must equal the generated '$generatedSpecs' (docs\parallel\generated\FACTS.md)."
                }
            }
        }
    }
}
$thresholds = Get-Property $state 'gaThresholds'
$perDimension = Get-Property $thresholds 'perDimension'
$overallThreshold = Get-Property $thresholds 'overall'
if ($null -eq $perDimension -or [double]$perDimension -lt 0 -or [double]$perDimension -gt 10) {
    Add-Problem 'gaThresholds.perDimension must be a number in [0, 10].'
}
if ($null -eq $overallThreshold -or [double]$overallThreshold -lt 0 -or [double]$overallThreshold -gt 10) {
    Add-Problem 'gaThresholds.overall must be a number in [0, 10].'
}

# DG0 truth rule: every topGaps entry maps to an open finding in docs\parallel\FINDINGS.md.
$findingsPath = Join-Path $Root 'docs\parallel\FINDINGS.md'
$findingStates = @{}
if (-not (Test-Path -LiteralPath $findingsPath -PathType Leaf)) {
    Add-Problem 'docs\parallel\FINDINGS.md is missing; every dashboard gap must map to a finding id.'
}
else {
    foreach ($line in [System.IO.File]::ReadAllLines($findingsPath, [System.Text.Encoding]::UTF8)) {
        $cells = $line.Split('|')
        if ($cells.Count -lt 5) { continue }
        $idMatch = [regex]::Match($cells[1], '\*\*(?<id>[A-Z][0-9]+)\*\*')
        if (-not $idMatch.Success) { continue }
        $stateCell = @($cells[2..($cells.Count - 2)] | Where-Object { $_.Trim() -in @('open', 'in-progress', 'closed', 'superseded') } | Select-Object -First 1)
        if ($stateCell) { $findingStates[$idMatch.Groups['id'].Value] = $stateCell.Trim() }
    }
    if ($findingStates.Count -eq 0) { Add-Problem 'FINDINGS.md has no finding rows; keep the open/closed tables in the documented shape.' }
}

# --- dimensions and criteria ----------------------------------------------
$dimensions = @(Get-Property $state 'dimensions')
$expectedDimensions = @('market', 'code', 'velocity', 'ops')
if ($dimensions.Count -ne 4) { Add-Problem "dimensions must have exactly 4 entries; found $($dimensions.Count)." }
else {
    $ids = @($dimensions | ForEach-Object { [string](Get-Property $_ 'id') })
    if (($ids -join ',') -ne ($expectedDimensions -join ',')) {
        Add-Problem ('dimensions must be market, code, velocity, ops in order; found ' + ($ids -join ', ') + '.')
    }
}

$dimensionWeightSum = 0.0
$criteriaIds = @{}
foreach ($dimension in $dimensions) {
    $dimensionId = [string](Get-Property $dimension 'id')
    $dimensionWeight = Get-Property $dimension 'weight'
    $dimensionScore = Get-Property $dimension 'score'
    $confidence = [string](Get-Property $dimension 'confidence')
    if (-not $dimensionWeight) { Add-Problem "Dimension $dimensionId has no weight." }
    else { $dimensionWeightSum += [double]$dimensionWeight }
    if ($null -eq $dimensionScore -or [double]$dimensionScore -lt 0 -or [double]$dimensionScore -gt 10) {
        Add-Problem "Dimension $dimensionId score must be in [0, 10]."
    }
    if (@('low', 'medium', 'high') -notcontains $confidence) {
        Add-Problem "Dimension $dimensionId confidence must be low, medium or high."
    }
    if ([string]::IsNullOrWhiteSpace([string](Get-Property $dimension 'labelHe'))) { Add-Problem "Dimension $dimensionId labelHe is required." }
    if ([string]::IsNullOrWhiteSpace([string](Get-Property $dimension 'labelEn'))) { Add-Problem "Dimension $dimensionId labelEn is required." }
    if ([string]::IsNullOrWhiteSpace([string](Get-Property $dimension 'summary'))) { Add-Problem "Dimension $dimensionId summary is required." }

    foreach ($gap in @(Get-Property $dimension 'topGaps')) {
        $gapText = [string]$gap
        $gapMatch = [regex]::Match($gapText, '^(?<id>[A-Z][0-9]+):')
        if (-not $gapMatch.Success) {
            Add-Problem "Dimension $dimensionId topGap '$gapText' must start with a finding id (for example 'M1: ...')."
        }
        else {
            $gapId = $gapMatch.Groups['id'].Value
            if (-not $findingStates.ContainsKey($gapId)) {
                Add-Problem "Dimension $dimensionId topGap '$gapId' is not in docs\parallel\FINDINGS.md."
            }
            elseif (@('open', 'in-progress') -notcontains $findingStates[$gapId]) {
                Add-Problem "Dimension $dimensionId topGap '$gapId' is $($findingStates[$gapId]); only open findings may appear in topGaps."
            }
        }
    }

    $criteria = @(Get-Property $dimension 'criteria')
    if ($criteria.Count -ne 5) { Add-Problem "Dimension $dimensionId must have exactly 5 criteria; found $($criteria.Count)." }
    $criteriaWeightSum = 0.0
    $weighted = 0.0
    foreach ($criterion in $criteria) {
        $criterionId = [string](Get-Property $criterion 'id')
        $criterionWeight = Get-Property $criterion 'weight'
        $criterionScore = Get-Property $criterion 'score'
        $evidence = [string](Get-Property $criterion 'evidence')
        if ([string]::IsNullOrWhiteSpace($criterionId)) { Add-Problem "Dimension $dimensionId has a criterion with no id." }
        elseif ($criteriaIds.ContainsKey($criterionId)) { Add-Problem "Duplicate criterion id: $criterionId." }
        else { $criteriaIds[$criterionId] = $true }
        if ($null -eq $criterionWeight -or [double]$criterionWeight -le 0 -or [double]$criterionWeight -gt 1) {
            Add-Problem "Criterion $criterionId weight must be in (0, 1]."
        }
        else { $criteriaWeightSum += [double]$criterionWeight }
        if ($null -eq $criterionScore -or [double]$criterionScore -lt 0 -or [double]$criterionScore -gt 10) {
            Add-Problem "Criterion $criterionId score must be in [0, 10]."
        }
        elseif ($null -ne $criterionWeight) {
            $weighted += [double]$criterionWeight * [double]$criterionScore
        }
        if ([string]::IsNullOrWhiteSpace($evidence)) { Add-Problem "Criterion $criterionId has no evidence string." }
        if ([string]::IsNullOrWhiteSpace([string](Get-Property $criterion 'labelEn'))) { Add-Problem "Criterion $criterionId labelEn is required." }
    }
    if ([math]::Abs($criteriaWeightSum - 1.0) -gt 0.001) {
        Add-Problem ("Dimension {0} criteria weights must sum to 1.000; found {1}." -f $dimensionId, $criteriaWeightSum.ToString('0.000', $Invariant))
    }
    if ($null -ne $dimensionScore -and [math]::Abs($weighted - [double]$dimensionScore) -gt 0.05) {
        Add-Problem ("Dimension {0} score {1} does not match its weighted criteria mean {2} (+/- 0.05)." -f $dimensionId, ([double]$dimensionScore).ToString('0.00', $Invariant), $weighted.ToString('0.00', $Invariant))
    }
}
if ($dimensions.Count -eq 4 -and [math]::Abs($dimensionWeightSum - 1.0) -gt 0.001) {
    Add-Problem ("Dimension weights must sum to 1.000; found {0}." -f $dimensionWeightSum.ToString('0.000', $Invariant))
}

# --- overall and band ------------------------------------------------------
$overall = Get-Property $state 'overall'
if ($null -eq $overall -or [double]$overall -lt 0 -or [double]$overall -gt 10) {
    Add-Problem 'overall must be a number in [0, 10].'
}
elseif ($dimensions.Count -eq 4) {
    $weightedOverall = 0.0
    foreach ($dimension in $dimensions) {
        $weightedOverall += [double](Get-Property $dimension 'weight') * [double](Get-Property $dimension 'score')
    }
    if ([math]::Abs($weightedOverall - [double]$overall) -gt 0.05) {
        Add-Problem ("overall {0} does not match the weighted dimension mean {1} (+/- 0.05)." -f ([double]$overall).ToString('0.00', $Invariant), $weightedOverall.ToString('0.00', $Invariant))
    }
    $expectedBand = Get-Band ([double]$overall)
    $band = [string](Get-Property $state 'band')
    if ($band -ne $expectedBand) {
        Add-Problem "band must be '$expectedBand' for overall $(([double]$overall).ToString('0.00', $Invariant)); found '$band'."
    }
}

# --- history ---------------------------------------------------------------
$history = @(Get-Property $state 'history')
if ($history.Count -gt 24) {
    $history = @($history | Select-Object -Last 24)
    $state.history = $history
    Write-Host "INFO  history exceeded 24 entries; the oldest were dropped for this projection."
}
if ($history.Count -gt 24) { Add-Problem "history has $($history.Count) entries; the maximum is 24." }
$historyKeys = @{}
foreach ($entry in $history) {
    $date = [string](Get-Property $entry 'date')
    $gate = [string](Get-Property $entry 'gate')
    if ($date -notmatch '^\d{4}-\d{2}-\d{2}$') { Add-Problem "history entry date '$date' must be YYYY-MM-DD." }
    if ($gate -notmatch '^(baseline|G[0-5])$') { Add-Problem "history entry gate '$gate' must be baseline or G0..G5." }
    $values = @()
    foreach ($name in 'overall', 'market', 'code', 'velocity', 'ops') {
        $value = Get-Property $entry $name
        if ($null -eq $value -or [double]$value -lt 0 -or [double]$value -gt 10) {
            Add-Problem "history entry $date $gate has an invalid $name score."
        }
        else { $values += ([double]$value).ToString('0.00', $Invariant) }
    }
    $key = $date + '|' + $gate + '|' + ($values -join '|')
    if ($historyKeys.ContainsKey($key)) { Add-Problem "Duplicate history entry: $date $gate with the same scores." }
    else { $historyKeys[$key] = $true }
}

# --- roadmap ---------------------------------------------------------------
$roadmap = Get-Property $state 'roadmap'
$phases = @(Get-Property $roadmap 'phases')
if ($phases.Count -ne 6) { Add-Problem "roadmap.phases must have exactly 6 entries; found $($phases.Count)." }
else {
    for ($i = 0; $i -lt 6; $i++) {
        $phase = $phases[$i]
        $expectedId = 'R' + $i
        $expectedGate = 'G' + $i
        $phaseId = [string](Get-Property $phase 'id')
        $gate = [string](Get-Property $phase 'gate')
        $status = [string](Get-Property $phase 'status')
        if ($phaseId -ne $expectedId) { Add-Problem "roadmap phase $i must be $expectedId; found '$phaseId'." }
        if ($gate -ne $expectedGate) { Add-Problem "roadmap phase $phaseId gate must be $expectedGate; found '$gate'." }
        if (@('done', 'active', 'todo', 'blocked') -notcontains $status) { Add-Problem "roadmap phase $phaseId status must be done, active, todo or blocked." }
        if ([string]::IsNullOrWhiteSpace([string](Get-Property $phase 'labelHe'))) { Add-Problem "roadmap phase $phaseId labelHe is required." }
        if ([string]::IsNullOrWhiteSpace([string](Get-Property $phase 'labelEn'))) { Add-Problem "roadmap phase $phaseId labelEn is required." }
        if ([string]::IsNullOrWhiteSpace([string](Get-Property $phase 'exit'))) { Add-Problem "roadmap phase $phaseId exit criterion is required." }
    }
}

# --- report ----------------------------------------------------------------
if ($problems.Count -gt 0) {
    foreach ($problem in $problems) { Write-Host "FAIL  $problem" }
    Write-Host "FAIL  Project state is invalid ($($problems.Count) problem(s)); nothing was written."
    exit 1
}

$overallText = Format-Score $overall
$bandValue = [string](Get-Property $state 'band')
Write-Host ("PASS  4 dimensions, weights {0}, overall {1}, band {2}" -f $dimensionWeightSum.ToString('0.000', $Invariant), $overallText, $bandValue)

if ($ValidateOnly) {
    Write-Host "PASS  Validate-only: $StatePath is valid; the dashboard was not touched."
    exit 0
}

if (-not (Test-Path -LiteralPath (Split-Path -Parent $DashboardPath) -PathType Container)) {
    Write-Host "SKIP  No dashboard folder at $(Split-Path -Parent $DashboardPath); the dashboard was not written."
    exit 0
}
if (-not (Test-Path -LiteralPath $DashboardPath -PathType Leaf)) {
    Write-Host "FAIL  Dashboard status file not found: $DashboardPath"
    exit 1
}

# --- projection ------------------------------------------------------------
$generatedAt = (Get-Date).ToString('yyyy-MM-ddTHH:mm:sszzz')
$previous = $null
if ($history.Count -ge 2) { $previous = $history[$history.Count - 2] }
$previousGate = if ($null -ne $previous) { [string](Get-Property $previous 'gate') } else { 'baseline' }

$projectedDimensions = @()
foreach ($dimension in $dimensions) {
    $dimensionId = [string](Get-Property $dimension 'id')
    $delta = 0.0
    if ($null -ne $previous) {
        $previousScore = Get-Property $previous $dimensionId
        if ($null -ne $previousScore) { $delta = [math]::Round([double](Get-Property $dimension 'score') - [double]$previousScore, 2) }
    }
    $projectedCriteria = @()
    foreach ($criterion in @(Get-Property $dimension 'criteria')) {
        $projectedCriteria += [ordered]@{
            id       = [string](Get-Property $criterion 'id')
            labelEn  = [string](Get-Property $criterion 'labelEn')
            weight   = [double](Get-Property $criterion 'weight')
            score    = [double](Get-Property $criterion 'score')
            evidence = [string](Get-Property $criterion 'evidence')
        }
    }
    $projectedDimensions += [ordered]@{
        id         = $dimensionId
        labelHe    = [string](Get-Property $dimension 'labelHe')
        labelEn    = [string](Get-Property $dimension 'labelEn')
        weight     = [double](Get-Property $dimension 'weight')
        score      = [double](Get-Property $dimension 'score')
        confidence = [string](Get-Property $dimension 'confidence')
        summary    = [string](Get-Property $dimension 'summary')
        summaryHe  = [string](Get-Property $dimension 'summaryHe')
        topGaps    = @(Get-Property $dimension 'topGaps')
        topGapsHe  = @(Get-Property $dimension 'topGapsHe')
        delta      = $delta
        previousGate = $previousGate
        criteria   = $projectedCriteria
    }
}

$previousEntry = [ordered]@{
    date    = [string](Get-Property $previous 'date')
    gate    = [string](Get-Property $previous 'gate')
    overall = [double](Get-Property $previous 'overall')
}
if ($null -eq $previous) {
    $previousEntry = [ordered]@{
        date    = [string](Get-Property $meta 'baselineDate')
        gate    = 'baseline'
        overall = [double]$overall
    }
}

$health = [ordered]@{
    schemaVersion = 1
    generatedAt   = $generatedAt
    overall       = [double]$overall
    overallText   = $overallText
    band          = $bandValue
    previous      = $previousEntry
    gaThresholds  = [ordered]@{
        perDimension = [double]$perDimension
        overall      = [double]$overallThreshold
    }
    meta          = [ordered]@{
        project       = [string](Get-Property $meta 'project')
        baselineDate  = [string](Get-Property $meta 'baselineDate')
        baselineSpecs = [string](Get-Property $meta 'baselineSpecs')
        specsNote     = [string](Get-Property $meta 'baselineSpecsNote')
        config        = [string](Get-Property $meta 'config')
        owner         = [string](Get-Property $meta 'owner')
        gaRoadmap     = [string](Get-Property $meta 'gaRoadmap')
        rubric        = [string](Get-Property $meta 'rubric')
    }
    dimensions    = $projectedDimensions
}

$projectedPhases = @()
foreach ($phase in $phases) {
    $projectedPhases += [ordered]@{
        id      = [string](Get-Property $phase 'id')
        gate    = [string](Get-Property $phase 'gate')
        labelHe = [string](Get-Property $phase 'labelHe')
        labelEn = [string](Get-Property $phase 'labelEn')
        status  = [string](Get-Property $phase 'status')
        exit    = [string](Get-Property $phase 'exit')
        exitHe  = [string](Get-Property $phase 'exitHe')
        preview = [string](Get-Property $phase 'preview')
        previewHe = [string](Get-Property $phase 'previewHe')
    }
}
$projectedRoadmap = [ordered]@{
    generatedAt = $generatedAt
    phases      = $projectedPhases
}

# Newest preview set, if scripts\preview-shots.ps1 has run. The page never probes other origins.
$previewSet = $null
$dashboardDirectory = Split-Path -Parent $DashboardPath
$manifests = @(Get-ChildItem -LiteralPath $dashboardDirectory -Filter 'preview-*.json' -File -ErrorAction SilentlyContinue | Sort-Object -Property Name -Descending)
if ($manifests.Count -gt 0) {
    $manifestFile = $manifests[0]
    try {
        $manifest = [System.IO.File]::ReadAllText($manifestFile.FullName, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
        $previewSet = [ordered]@{
            name          = $manifestFile.BaseName
            manifest      = $manifestFile.Name
            capturedAt    = [string](Get-Property $manifest 'capturedAt')
            serverUrl     = [string](Get-Property $manifest 'baseUrl')
            mode          = [string](Get-Property $manifest 'mode')
            configVersion = [string](Get-Property $manifest 'configVersion')
            screenCount   = @(Get-Property $manifest 'screens').Count
            sha256        = (Get-FileHash -LiteralPath $manifestFile.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    }
    catch {
        Write-Host "WARN  Ignoring unreadable preview manifest $($manifestFile.Name): $($_.Exception.Message)"
        $previewSet = $null
    }
}

# The lib is dot-sourced in this script's scope, so setting the script variable points it at -DashboardPath.
. (Join-Path $dashboardDirectory 'status-lib.ps1')
$script:StatusPath = $DashboardPath
$r0Status = 'active'
if ($phases.Count -gt 0) { $r0Status = [string](Get-Property $phases[0] 'status') }
$logText = "Health sync: overall $overallText/10 ($bandValue); roadmap R0 $r0Status; generated $((Get-Property $meta 'baselineSpecs')) specs; baseline $((Get-Property $meta 'baselineDate'))."

try {
    Update-Status {
        param($j)
        Set-Health $j $health
        Set-Roadmap $j $projectedRoadmap
        if ($null -ne $previewSet) { Add-PreviewSet $j $previewSet }
        # Never leave a broken image: the gallery lists only files that still exist in the dashboard folder.
        $j.gallery = @(@($j.gallery) | Where-Object { Test-Path -LiteralPath (Join-Path $dashboardDirectory ([string]$_.file)) -PathType Leaf })
        # One current sync line, never a growing stack of them. Other log entries are preserved.
        $j.log = @(@($j.log) | Where-Object { -not ([string](Get-Property $_ 'text')).StartsWith('Health sync:') })
        Add-StatusLog $j $logText
    }
}
catch {
    Write-Host "FAIL  Dashboard write failed: $($_.Exception.Message)"
    exit 1
}

# Read back: the file must parse and keep the pre-existing keys.
try {
    $check = [System.IO.File]::ReadAllText($DashboardPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    foreach ($key in 'phase', 'headline', 'now', 'preview', 'steps', 'tests', 'questions', 'log', 'gallery', 'health', 'roadmap') {
        if ($null -eq $check.PSObject.Properties[$key]) { throw "status.json lost the '$key' key." }
    }
}
catch {
    Write-Host "FAIL  Dashboard read-back failed: $($_.Exception.Message)"
    exit 1
}

Write-Host "PASS  Dashboard updated: $DashboardPath (health, roadmap, log)."
if ($null -ne $previewSet) { Write-Host "PASS  Preview set linked: $($previewSet.name)." }
else { Write-Host "INFO  No preview manifest yet; run scripts\preview-shots.ps1." }
exit 0

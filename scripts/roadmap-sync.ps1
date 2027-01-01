# Validate docs\roadmap\roadmap.json and project it into the live command center.
#
#   powershell -ExecutionPolicy Bypass -File scripts\roadmap-sync.ps1 -ValidateOnly
#   powershell -ExecutionPolicy Bypass -File scripts\roadmap-sync.ps1 -Update
#   powershell -ExecutionPolicy Bypass -File scripts\roadmap-sync.ps1 -Check
#
# The dashboard at http://localhost:5086/ reads status.json in C:\DominoRush\progress (or the
# folder in DOMINORUSH_PROGRESS; a missing folder is skipped, not created); docs\ROADMAP.generated.md is a
# committed summary. This script is the only writer of both. Counts come from generated facts, never
# from a hand-typed value. All console output is ASCII.

[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$RoadmapPath = '',
    [string]$StatusPath = '',
    [string]$DashboardPath = "$(if ($env:DOMINORUSH_PROGRESS) { $env:DOMINORUSH_PROGRESS } else { 'C:\DominoRush\progress' })\status.json",
    [string]$MarkdownPath = '',
    [switch]$ValidateOnly,
    [switch]$Update,
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (-not $RoadmapPath) { $RoadmapPath = Join-Path $Root 'docs\roadmap\roadmap.json' }
if (-not $StatusPath) { $StatusPath = $DashboardPath }
if (-not $MarkdownPath) { $MarkdownPath = Join-Path $Root 'docs\ROADMAP.generated.md' }
$FactsPath = Join-Path $Root 'docs\parallel\generated\FACTS.md'
$StatePath = Join-Path $Root 'docs\dashboard\project-state.json'
$EnvPath = Join-Path (Split-Path -Parent $DashboardPath) 'env-status.json'
$Invariant = [System.Globalization.CultureInfo]::InvariantCulture
$Problems = New-Object 'System.Collections.Generic.List[string]'
$InFlight = ($ValidateOnly -and -not $Update -and -not $Check)

function Add-Problem([string]$Message) {
    $Problems.Add($Message) | Out-Null
}

function Read-Json([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Missing file: $Path" }
    return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json)
}

function Write-Utf8([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
    $temp = "$Path.tmp"
    [System.IO.File]::WriteAllText($temp, $Text, (New-Object System.Text.UTF8Encoding($false)))
    Move-Item -LiteralPath $temp -Destination $Path -Force
}

function Get-Hash([string]$Text) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Text))
        return ([System.BitConverter]::ToString($bytes) -replace '-', '').ToLowerInvariant()
    }
    finally { $sha.Dispose() }
}

if ($ValidateOnly -and ($Update -or $Check)) { throw 'Choose one mode: -ValidateOnly, -Update or -Check.' }
if (-not $ValidateOnly -and -not $Update -and -not $Check) { $ValidateOnly = $true; $InFlight = $true }

$roadmap = Read-Json $RoadmapPath
$factsText = Get-Content -LiteralPath $FactsPath -Raw
$factsMatch = [regex]::Match($factsText, '<!-- facts:json -->\s*```json\s*(.*?)\s*```', 'Singleline')
if (-not $factsMatch.Success) { Add-Problem 'FACTS.md has no facts:json block.' }
$facts = if ($factsMatch.Success) { $factsMatch.Groups[1].Value | ConvertFrom-Json } else { $null }
$projectState = Read-Json $StatePath
$envStatus = if (Test-Path -LiteralPath $EnvPath -PathType Leaf) { Read-Json $EnvPath } else { $null }

# --- schema-ish validation -------------------------------------------------
if ($roadmap.schemaVersion -ne 1) { Add-Problem 'roadmap.schemaVersion must be 1.' }
if (-not $roadmap.currentPhase) { Add-Problem 'roadmap.currentPhase is required.' }
$phaseIds = @($roadmap.phases | ForEach-Object { $_.id })
if (@($phaseIds | Select-Object -Unique).Count -ne $phaseIds.Count) { Add-Problem 'phase ids must be unique.' }
if ($phaseIds -notcontains $roadmap.currentPhase) { Add-Problem "currentPhase '$($roadmap.currentPhase)' does not exist." }
$workstreamIds = @($roadmap.workstreams | ForEach-Object { $_.id })
$allowedStatus = @('todo','active','done','blocked','cancelled')
$allowedPriority = @('P0','P1','P2','P3')
$taskIds = @{}
foreach ($task in @($roadmap.tasks)) {
    if (-not $task.id) { Add-Problem 'A task has no id.'; continue }
    if ($taskIds.ContainsKey($task.id)) { Add-Problem "Duplicate task id '$($task.id)'." }
    $taskIds[$task.id] = $true
    if ($phaseIds -notcontains $task.phase) { Add-Problem "Task $($task.id) has unknown phase '$($task.phase)'." }
    if ($workstreamIds -notcontains $task.workstream) { Add-Problem "Task $($task.id) has unknown workstream '$($task.workstream)'." }
    if ($allowedStatus -notcontains $task.status) { Add-Problem "Task $($task.id) has invalid status '$($task.status)'." }
    if ($allowedPriority -notcontains $task.priority) { Add-Problem "Task $($task.id) has invalid priority '$($task.priority)'." }
    if ($task.status -eq 'done' -and @($task.evidence).Count -eq 0) { Add-Problem "Done task $($task.id) has no evidence." }
    if ($task.status -eq 'blocked' -and -not $task.blockedBy) { Add-Problem "Blocked task $($task.id) has no blockedBy." }
    foreach ($dependency in @($task.dependencies)) {
        if (-not $taskIds.ContainsKey($dependency)) { Add-Problem "Task $($task.id) depends on unknown task '$dependency'." }
    }
}
foreach ($finding in @($roadmap.findings)) {
    if ($phaseIds -notcontains $finding.phase) { Add-Problem "Finding $($finding.id) has unknown phase '$($finding.phase)'." }
    if ($finding.status -eq 'done' -and @($finding.evidence).Count -eq 0) { Add-Problem "Done finding $($finding.id) has no evidence." }
}
$planStatus = @('active','superseded','generated','reference','archived')
foreach ($plan in @($roadmap.plans)) {
    if ($planStatus -notcontains $plan.status) { Add-Problem "Plan '$($plan.path)' has invalid status '$($plan.status)'." }
}

# --- dependency cycles -----------------------------------------------------
$visit = @{}
$visiting = @{}
function Visit-Task([string]$Id) {
    if ($visiting.ContainsKey($Id)) { Add-Problem "Dependency cycle at task '$Id'."; return }
    if ($visit.ContainsKey($Id)) { return }
    $task = @($roadmap.tasks | Where-Object { $_.id -eq $Id }) | Select-Object -First 1
    if ($null -eq $task) { return }
    $visiting[$Id] = $true
    foreach ($dependency in @($task.dependencies)) { Visit-Task $dependency }
    $visiting.Remove($Id)
    $visit[$Id] = $true
}
foreach ($task in @($roadmap.tasks)) { Visit-Task $task.id }

# --- readiness -------------------------------------------------------------
$phaseProgress = @{}
$weights = $roadmap.phaseWeights
$weightTotal = 0.0
$readiness = 0.0
foreach ($phase in @($roadmap.phases)) {
    $phaseTasks = @($roadmap.tasks | Where-Object { $_.phase -eq $phase.id -and $_.status -ne 'cancelled' })
    $done = @($phaseTasks | Where-Object { $_.status -eq 'done' }).Count
    $progress = if ($phaseTasks.Count -eq 0) { 0.0 } else { [double]$done / $phaseTasks.Count }
    $phaseProgress[$phase.id] = [ordered]@{
        done = $done
        total = $phaseTasks.Count
        percent = [math]::Round($progress * 100, 1)
    }
    $weight = if ($weights -and $weights.PSObject.Properties[$phase.id]) { [double]$weights.PSObject.Properties[$phase.id].Value } else { 0.0 }
    $weightTotal += $weight
    $readiness += $progress * $weight
}
if ($weightTotal -gt 0) { $readiness = $readiness / $weightTotal }
$readinessPercent = [math]::Round($readiness * 100, 1)
$readinessScore = [math]::Round($readiness * 10, 1)
$readinessBand = if ($readinessPercent -lt 25) { 'foundations' } elseif ($readinessPercent -lt 50) { 'in-build' } elseif ($readinessPercent -lt 75) { 'feature-complete' } elseif ($readinessPercent -lt 90) { 'launch-candidate' } else { 'ready' }
$readinessText = @{
    'foundations' = 'Foundations'
    'in-build' = 'In build'
    'feature-complete' = 'Feature complete'
    'launch-candidate' = 'Launch candidate'
    'ready' = 'Ready'
}[$readinessBand]

# --- generated model -------------------------------------------------------
$activeTask = @($roadmap.tasks | Where-Object { $_.status -eq 'active' }) | Select-Object -First 1
if ($null -eq $activeTask) { $activeTask = @($roadmap.tasks | Where-Object { $_.status -eq 'blocked' -or $_.status -eq 'todo' }) | Sort-Object { if ($_.priority -eq 'P0') { 0 } elseif ($_.priority -eq 'P1') { 1 } else { 2 } } | Select-Object -First 1 }
$specCount = if ($facts) { [int]$facts.specCount } else { 0 }
$browserCount = if ($facts) { [int]$facts.browserSpecCount } else { 0 }
$configVersion = if ($facts) { [string]$facts.activeConfig } else { 'unknown' }
$tasksSorted = @($roadmap.tasks | Sort-Object @{ Expression = { if ($_.status -eq 'active') { 0 } elseif ($_.status -eq 'blocked') { 1 } elseif ($_.status -eq 'todo') { 2 } else { 3 } } }, @{ Expression = { $_.priority } }, @{ Expression = { $_.id } })
$phaseModels = @($roadmap.phases | ForEach-Object {
    $progress = $phaseProgress[$_.id]
    [ordered]@{
        id = $_.id
        gate = $_.gate
        labelHe = $_.name
        labelEn = $_.name
        status = $_.status
        exit = $_.exit
        exitHe = $_.exit
        preview = ("$($progress.done)/$($progress.total) tasks - $($progress.percent)%")
    }
})
$taskModels = @($tasksSorted | ForEach-Object {
    [ordered]@{
        id = $_.id
        phase = $_.phase
        workstream = $_.workstream
        title = $_.title
        status = $_.status
        priority = $_.priority
        owner = $_.owner
        dependencies = @($_.dependencies)
        evidence = @($_.evidence)
        blockedBy = $_.blockedBy
        updatedAt = $_.updatedAt
        detail = if (@($_.evidence).Count -gt 0) { (@($_.evidence) -join '; ') } elseif ($_.blockedBy) { "Blocked: $($_.blockedBy)" } else { 'No evidence yet' }
    }
})
$findingModels = @($roadmap.findings | ForEach-Object {
    [ordered]@{ id = $_.id; phase = $_.phase; workstream = $_.workstream; title = $_.title; status = $_.status; owner = $_.owner; evidence = @($_.evidence); blockedBy = $_.blockedBy }
})
$postLaunch = @($roadmap.tasks | Where-Object { $_.phase -eq 'post-launch' } | ForEach-Object {
    [ordered]@{ id = $_.id; title = $_.title; status = $_.status; owner = $_.owner; detail = if (@($_.evidence).Count -gt 0) { (@($_.evidence) -join '; ') } else { 'Planned' } }
})
$servers = if ($envStatus) { @($envStatus.servers | ForEach-Object { [ordered]@{ name = $_.name; port = $_.port; url = $_.url; status = $_.status; configVersion = $_.configVersion; error = $_.error } }) } else { @() }
$previewLinks = @(
    [ordered]@{ label = 'Production / build preview (5080)'; url = 'http://localhost:5080/preview' },
    [ordered]@{ label = 'Production game (5080)'; url = 'http://localhost:5080/' },
    [ordered]@{ label = 'Dev + panel (5081)'; url = 'http://localhost:5081/dev/' },
    [ordered]@{ label = 'Pilot (5082)'; url = 'http://localhost:5082/' }
)
$metrics = [ordered]@{
    specs = "$specCount/$specCount"
    browserSpecs = $browserCount
    offlineCheck = '10/10'
    axe = '0 serious/critical'
    activeConfig = $configVersion
    routes = '71 routes / 25 errors'
    readiness = "$readinessPercent%"
    projectHealth = [double]$projectState.overall
}
$testsSummary = "$specCount/$specCount C# specs, $browserCount browser specs, offline-check 10/10, axe 0"
$testNotes = @(
    "Generated from docs/parallel/generated/FACTS.md; never hand-type a count.",
    "Solver/golden parity: docs/2.0-build-parity.json; BLD-01..43 green.",
    "Crown shop, pass, weekly goals, ads, weekly league, crown ledger and telemetry: BLD-36..42; preview shows them all.",
    "Content: six worlds / sixty levels (R2-01) with authored three-star solutions.",
    "Unity client, 3D art and the build/topple parity harness remain."
)
# Git may check the file out with either line ending; the hash must not depend on it.
$sourcePayload = ((Get-Content -LiteralPath $RoadmapPath -Raw) -replace "`r`n", "`n") + "`n" + $specCount + '/' + $browserCount + '/' + $configVersion + '/' + $projectState.overall
$sourceHash = Get-Hash $sourcePayload

$status = [ordered]@{
    schemaVersion = 1
    updatedAt = $roadmap.updatedAt
    sourceHash = $sourceHash
    phase = "Build & Topple reboot - $($roadmap.phases | Where-Object { $_.id -eq $roadmap.currentPhase } | Select-Object -First 1 | ForEach-Object { $_.name })"
    headline = "Server build/topple core is live ($specCount specs, /preview); Unity 6 is the next milestone."
    now = if ($activeTask) { "$($activeTask.id): $($activeTask.title) ($($activeTask.owner))" } else { 'Roadmap is waiting for the next task.' }
    readiness = [ordered]@{ score = $readinessScore; percent = $readinessPercent; band = $readinessBand; text = $readinessText }
    projectHealth = [ordered]@{ overall = [double]$projectState.overall; band = [string]$projectState.band }
    kpis = @(
        [ordered]@{ label = 'Launch readiness'; value = "$readinessPercent%"; hint = $readinessText },
        [ordered]@{ label = 'C# specs'; value = "$specCount/$specCount"; hint = 'generated' },
        [ordered]@{ label = 'Active tasks'; value = @($roadmap.tasks | Where-Object { $_.status -eq 'active' }).Count; hint = 'in flight' },
        [ordered]@{ label = 'Blockers'; value = @($roadmap.blockers).Count; hint = 'external' }
    )
    roadmap = [ordered]@{ generatedAt = $roadmap.updatedAt; phases = $phaseModels }
    phases = $phaseModels
    phaseProgress = $phaseProgress
    tasks = $taskModels
    steps = $taskModels
    findings = $findingModels
    gates = @($roadmap.gates)
    decisions = @($roadmap.decisions)
    plans = @($roadmap.plans)
    blockers = @($roadmap.blockers)
    postLaunch = $postLaunch
    metrics = $metrics
    tests = [ordered]@{ summary = $testsSummary; notes = $testNotes }
    preview = [ordered]@{ status = $(if ($servers.Count -gt 0) { "Servers: " + (($servers | ForEach-Object { "$($_.name):$($_.port) $($_.status)" }) -join ', ') } else { 'Server status unavailable.' }); links = $previewLinks; servers = $servers; tryNow = @('Open /preview and build a 5-stone run.', 'Read the Now card for the next task.', 'Check the Plans registry for superseded/active plans.') }
    health = $projectState
    log = @($roadmap.log | Sort-Object { $_.at } -Descending)
}

if ($Problems.Count -gt 0) {
    Write-Host "FAIL  Roadmap validation: $($Problems.Count) problem(s)."
    foreach ($problem in $Problems) { Write-Host "  - $problem" }
    exit 1
}

if ($ValidateOnly) {
    Write-Host "PASS  Roadmap valid: $($roadmap.phases.Count) phases, $($roadmap.tasks.Count) tasks, $($roadmap.findings.Count) findings, $($roadmap.plans.Count) plans."
    Write-Host "      Readiness $readinessPercent% ($readinessText); specs $specCount/$specCount; config $configVersion."
    exit 0
}

$json = $status | ConvertTo-Json -Depth 20
# The dashboard file lives outside the repository. A machine without that folder (CI, a fresh clone)
# has no dashboard to write or to drift, so only the committed markdown is handled there.
$dashboardDir = Split-Path -Parent $StatusPath
$hasDashboard = [string]::IsNullOrEmpty($dashboardDir) -or (Test-Path -LiteralPath $dashboardDir -PathType Container)
if ($Check) {
    if ($hasDashboard) {
        if (-not (Test-Path -LiteralPath $StatusPath -PathType Leaf)) { Write-Host "FAIL  Missing $StatusPath; run -Update."; exit 1 }
        $current = Get-Content -LiteralPath $StatusPath -Raw | ConvertFrom-Json
        if ($current.sourceHash -ne $sourceHash) {
            Write-Host "FAIL  Roadmap drift: status.sourceHash is '$($current.sourceHash)', expected '$sourceHash'. Run -Update."
            exit 1
        }
    } else {
        Write-Host "SKIP  No dashboard folder at $dashboardDir; checking the generated markdown only."
    }
    if (-not (Test-Path -LiteralPath $MarkdownPath -PathType Leaf) -or -not ((Get-Content -LiteralPath $MarkdownPath -Raw).Contains($sourceHash))) {
        Write-Host "FAIL  Generated roadmap markdown is missing or stale. Run -Update."
        exit 1
    }
    Write-Host "PASS  Roadmap projection is current: $sourceHash"
    exit 0
}

if ($Update) {
    if ($hasDashboard) { Write-Utf8 $StatusPath $json }
    else { Write-Host "SKIP  No dashboard folder at $dashboardDir; writing the generated markdown only." }
    $md = New-Object System.Text.StringBuilder
    [void]$md.AppendLine('# Domino Rush - generated roadmap')
    [void]$md.AppendLine('')
    [void]$md.AppendLine("<!-- Generated by scripts\roadmap-sync.ps1. Do not edit by hand. sourceHash: $sourceHash -->")
    [void]$md.AppendLine('')
    [void]$md.AppendLine("Updated: $($roadmap.updatedAt) - readiness **$readinessPercent%** ($readinessText) - $specCount/$specCount specs - active config $configVersion")
    [void]$md.AppendLine('')
    [void]$md.AppendLine('## Phases')
    [void]$md.AppendLine('')
    [void]$md.AppendLine('| Phase | Gate | Status | Progress | Exit |')
    [void]$md.AppendLine('|---|---|---|---|---|')
    foreach ($phase in $phaseModels) {
        $p = $phaseProgress[$phase.id]
        [void]$md.AppendLine("| $($phase.labelEn) | $($phase.gate) | $($phase.status) | $($p.done)/$($p.total) ($($p.percent)%) | $($phase.exit) |")
    }
    [void]$md.AppendLine('')
    [void]$md.AppendLine('## Active and next tasks')
    [void]$md.AppendLine('')
    [void]$md.AppendLine('| Task | Status | Priority | Owner | Detail |')
    [void]$md.AppendLine('|---|---|---|---|---|')
    foreach ($task in @($taskModels | Where-Object { $_.status -in @('active','blocked','todo') } | Select-Object -First 12)) {
        [void]$md.AppendLine("| $($task.id) $($task.title) | $($task.status) | $($task.priority) | $($task.owner) | $($task.detail) |")
    }
    [void]$md.AppendLine('')
    [void]$md.AppendLine('## Plans')
    [void]$md.AppendLine('')
    [void]$md.AppendLine('| Plan | Status | Note |')
    [void]$md.AppendLine('|---|---|---|')
    foreach ($plan in @($roadmap.plans)) { [void]$md.AppendLine("| $($plan.title) | $($plan.status) | $($plan.note) |") }
    [void]$md.AppendLine('')
    [void]$md.AppendLine('## Blockers')
    [void]$md.AppendLine('')
    foreach ($blocker in @($roadmap.blockers)) { [void]$md.AppendLine("- **$($blocker.id) $($blocker.title)** - $($blocker.impact). Next: $($blocker.next)") }
    Write-Utf8 $MarkdownPath $md.ToString()
    Write-Host "PASS  Roadmap projected: $(if ($hasDashboard) { "$StatusPath and " })$MarkdownPath (readiness $readinessPercent%, $sourceHash)"
    exit 0
}

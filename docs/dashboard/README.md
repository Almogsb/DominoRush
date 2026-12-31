# Dashboard governance

The management surface for GA readiness. One page shows the roadmap gates and the Project Health
Score; this folder is its durable, versioned source of truth.

## Files

| File | Role |
|---|---|
| `HEALTH_SCORE.md` | The rubric: dimensions, criteria, weights, anchors, bands, caps, calibration. |
| `project-state.json` | The single machine-readable state. Edited only at a review. |
| `project-state.schema.json` | The shape contract (JSON Schema 2020-12). |
| `GATE_TEMPLATE.md` | The evidence bundle every gate must fill, including the preview artifact and the truth step. |
| `../GA_ROADMAP.md` | The historical execution roadmap; the live plan is `../roadmap/roadmap.json`. |
| `../parallel/FINDINGS.md` | The register behind every `topGaps` entry: id, owner, state, target gate, evidence. |
| `../roadmap/roadmap.json` | **Canonical live roadmap** (phases, tasks, findings, plans, decisions, blockers). |

Generated output lives outside git: `C:\DominoRush\progress\status.json`, or the folder in the environment
variable `DOMINORUSH_PROGRESS`; a missing folder is skipped, never created (and the served page on
`http://localhost:5086/`). `scripts/roadmap-sync.ps1` is the only writer of the roadmap/status projection;
`scripts/sync-dashboard.ps1` remains the health-score writer. Never hand-edit the generated blocks, and
never hand-edit the dashboard copy as the source. `docs/ROADMAP.generated.md` is generated too.

## Ownership

| Role | Name | Responsibility |
|---|---|---|
| Owner | Program lead (L0) | Owns the rubric, the state and the review decision. |
| Challenger - product | Product owner | Market Readiness and monetization claims. |
| Challenger - QA | QA lead (L7) | Evidence validity, test depth, gate bundles. |
| Challenger - program | Program/roadmap owner | Gate sequencing, scope cuts, decision register. |
| Challenger - security/SRE | Security and SRE owners | Operational Readiness, incidents, drills, cost. |

The owner records the decision; challengers can force a re-score by producing contradicting evidence.
No one scores their own lane without a challenger's review.

## Review cadence

1. **Baseline** - once, when the framework starts (2026-12-14).
2. **Every gate** (G0-G5) - before the gate can pass, the state and the preview artifact are refreshed.
3. **Material event** - a P0 defect, a provider/host change, a scope cut, a store rejection, a
   security incident or a major release re-scores the affected dimensions.

A review that does not change a number still appends a `history` entry when the evidence changed.
Otherwise, it only updates the affected evidence strings.

## Update protocol

```powershell
# 1. Edit docs\dashboard\project-state.json (evidence + scores + history).
# 2. Validate without writing:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\sync-dashboard.ps1 -ValidateOnly
# 3. Publish to the dashboard (atomic write of progress\status.json):
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\sync-dashboard.ps1
```

Rules:

- Every score change links an evidence string that resolves to a repository path, a spec/check id or
  recorded command output.
- `history` is append-only in spirit: never rewrite an old entry; add a new one. The script drops the
  oldest entry above 24 and rejects a duplicate date+gate+scores entry, so re-running is idempotent.
- Scores are retrospective. A target belongs in the roadmap, not in the score.
- Caps apply (open P0: dimension <= 6.0/overall <= 5.0; missing gate evidence: dimension <= 8.0).
- The dashboard page is Hebrew, right-to-left; English technical terms stay verbatim. Numbers stay
  LTR inside RTL.
- Scores are curated by people, not computed from CI. `-ValidateOnly` runs in
  `.github/workflows/verify.yml` and fails on arithmetic drift, on a `baselineSpecs` that disagrees
  with `../parallel/generated/FACTS.md`, and on a `topGaps` entry that is not an open finding. The
  writing mode stays out of CI because it writes outside the repository.

## What counts as done

A gate passes only on an evidence bundle (`GATE_TEMPLATE.md`) plus a preview artifact:

- a live URL or a dated screenshot set with a manifest, and
- a named reviewer.

Text alone never passes a gate. The dashboard itself is the standing "dashboard or drill" evidence for
velocity and documentation integrity. Gameplay claims need the running game: `start-all.cmd` for
modes, `scripts/preview-shots.ps1` for a repeatable capture set.

## Live environments

The dashboard's **סביבות פיתוח** strip is live, not hand-written. `scripts\dev-servers.ps1` checks
`/api/v1/health` on 5080 (Main), 5081 (DEVELOP) and 5082 (User Testing) and writes `env-status.json` to the dashboard folder
atomically. `watch` repeats that every five seconds and restarts a missing server from the existing build; `ensure`
and `start` do it once; `status` (the default) starts nothing. The page polls that file every 15 seconds.

```powershell
.\dev-servers.cmd          # one status check
.\dev-servers.cmd watch    # keep all three up; auto-restart a stopped one
.\dev-servers.cmd pause    # before a manual rebuild or full verification; resume after
```

The watchdog never rebuilds: a missing build is shown as unavailable, so run `start-all.cmd` after
code changes. `start-local.ps1` and `stop-local.ps1` create and release the pause marker, so a build
or an intentional stop cannot be undone by a restart race. A pause is a 5-minute lease; after that
the watchdog resumes, or run `dev-servers.cmd start` to resume immediately. A server launched from an older build is
still useful for UI feedback; its version and config are visible on the badge.

## Known limitations

- The dashboard folder (`C:\DominoRush\progress`) is outside git. This repository state is the durable
  source; the dashboard is a projection and can be regenerated at any time.
- Screenshots and preview captures are internal developer artifacts. They are served on localhost only,
  are never committed and never ship with the game.
- Emulated widths are a proxy for feel. Real-hardware review (touch, haptics, 60 fps) starts at G1.

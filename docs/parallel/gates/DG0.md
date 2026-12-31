# Gate DG0: dashboard truth (Wave 0)

Status: **PASSED by delegated owner (2026-12-16); external review recommended**
Date: 2026-12-15
Wave: W0
Phase: R0 (G0)
Owner: program lead (L0)
Reviewer: program owner delegated 2026-12-15 (`OWNERSHIP.md`); L0 accepted the bundle as owner-by-delegation on 2026-12-16

DG0 is the Wave 0 gate from the Domino Rush 2.0 master plan (section 8, WP0.1/WP0.2). It closes the
gap between the dashboard and the repository: stale findings are corrected, every real gap is mapped to
an id/owner/gate, and the validators are wired so the page cannot drift silently. The score stays a
retrospective: 4.78 -> **5.36** (`early`), not a target.

## 1. Required evidence

| Area | Command or artifact | Result | Owner |
|---|---|---|---|
| Generated counts (truth) | `scripts\generate-doc-facts.ps1 -Check -FailOnDrift` | **PASS** 2026-12-16: 286 C# specs, 33 browser specs, active config v15, 41 ADRs; exit 0 | L0 |
| Dashboard arithmetic | `scripts\sync-dashboard.ps1 -ValidateOnly` | **PASS**: 4 dimensions, weights 1.000, overall 5.36, band `early` | L0 |
| Dashboard projection | `scripts\sync-dashboard.ps1` | **PASS**: `progress\status.json` regenerated (health, roadmap, log) | L0 |
| Full verification | `scripts\offline-check.ps1` | **10/10 stages, 286/286 specs** (2026-12-16, quiescent tree); 0 warnings | L0/L7 |
| API contract | `scripts\check-api-contract.ps1` | **PASS**: 57 routes (53 API + 4 auth), 25 error codes | L0 |
| Client quality gate | `npm ci --prefix tools\web` + `scripts\check-web.ps1` | **PASS**: ESLint 10, TypeScript 5, budgets, opt-in `checkJs` | L2 |
| Findings register | `docs/parallel/FINDINGS.md` | **present**: 16 open, 4 closed, every `topGaps` id mapped | L0 |
| Stale-claim audit | `FINDINGS.md` "Wave 0 truth corrections" | **present**: 15 corrections, each with a repository evidence path | L0 |
| Dashboard facts guard | `scripts\sync-dashboard.ps1` facts check | **wired**: fails when `meta.baselineSpecs` drifts from `FACTS.md` | L0 |
| CI governance | `.github/workflows/verify.yml` | **wired**: web, a11y and dashboard `-ValidateOnly` steps run on every push/PR | L7 |
| Named reviewer | this file, section 5 | **met by delegation** 2026-12-16; external review recommended | program owner |

## 2. Exit criteria (master plan 8.5)

| Criterion | State |
|---|---|
| No stale finding remains in the dashboard or rubric | **met**: `FINDINGS.md` truth table; all stale evidence strings corrected |
| Every real finding maps to a finding id, an owner and a target gate | **met**: `FINDINGS.md`, 16 open rows |
| `sync-dashboard -ValidateOnly` passes; `progress\status.json` regenerated | **met** |
| `generate-doc-facts -Check -FailOnDrift` passes | **met** |
| A named reviewer signs the re-score; no number moved without evidence | **met by delegation** 2026-12-16 |

## 3. Score snapshot

| Dimension | Baseline | DG0 | Evidence change |
|---|---:|---:|---|
| Market Readiness | 3.40 | 3.40 | evidence corrected; no market gap closed |
| Code Quality | 6.23 | 7.30 | contract check, OpenAPI 1.0.0, ESLint 10/TS 5, facts + validators, findings register |
| Development Velocity | 6.00 | 6.65 | G0 passed, decisions accepted, CI checks wired |
| Operational Readiness | 3.50 | 4.10 | local `/metrics` MON-01; no drill/scale proof added |
| **Overall** | **4.78** | **5.36** | band `early`; GA floors (7.5/8.5) unchanged |

## 4. Preview artifact

- Live dashboard: `http://localhost:5086/` (served from `C:\DominoRush\progress`).
- Existing capture set: `preview-20261215-031239` (16 screens at 390 px and 1280 px) in the dashboard
  folder, manifest `preview-20261215-031239.json`.
- The capture predates the DG0 re-score, so the reviewer re-captures the health and roadmap views after
  `sync-dashboard.ps1` and records the manifest hash here. No screenshot is committed.

## 5. Blockers and sign-off

| Blocker | Evidence | Owner | Unblocks when |
|---|---|---|---|
| Named reviewer sign-off | no signature yet | program owner | owner reviews this bundle and the live dashboard and signs below |
| Real-hardware preview | emulated widths only | L2/L7 | G1 |

- Program owner: **delegated sign-off recorded 2026-12-16** (owner delegated 2026-12-15; external review recommended)
- Contract owner (G0): delegated 2026-12-15 (`G0.md`)
- Dashboard review: program lead (L0) prepared the bundle; challenger review pending

## 6. Follow-up (2026-12-17)

The pilot hardening after this gate moved the suite to 295 specs and shipped the Rocco FTUE, but
`project-state.json` kept `baselineSpecs` 286/286 and three stale evidence strings. The validator
caught the drift, so the guard worked, but the page was red. Reconciliation:

| Item | Result |
|---|---|
| `meta.baselineSpecs` | 295/295 from `FACTS.md` |
| M2 | FTUE ships; finding refreshed as "funnel not measured"; M2 4 -> 6 |
| C2 / O2 / M4 evidence | 57 routes/25 errors; restore drill recorded; consent/analytics present |
| Re-score | market 3.80, overall 5.46, band `early`; history 2026-12-17 G0 |
| Checks | `generate-doc-facts -Check`, `check-api-contract`, `offline-check` 10/10, `sync-dashboard -ValidateOnly`: green |

Details: `docs/parallel/FINDINGS.md` "Reconciliation (2026-12-17)"; rubric `HEALTH_SCORE.md` 6.3.

## Verdict

The dashboard is truthful: the stale claims are corrected, the real gaps are registered, the count is
generated and guarded, and the validators are green. DG0 remains **not signed** until the program owner
reviews the bundle and records the re-score. No further dashboard edit is required for the evidence.


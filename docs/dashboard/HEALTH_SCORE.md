# Project Health Score (0-10)

The Project Health Score is the single management number for how close Domino Rush is to General
Availability. It is curated at reviews, not computed from CI. Every number in
`project-state.json` must carry a written evidence string; a score change without evidence is rejected
by `scripts/sync-dashboard.ps1`.

- Runtime state: `docs/dashboard/project-state.json`
- Shape contract: `docs/dashboard/project-state.schema.json`
- Governance and review cadence: `docs/dashboard/README.md`
- Gate evidence template: `docs/dashboard/GATE_TEMPLATE.md`
- Roadmap the score gates: `docs/GA_ROADMAP.md`

## 1. What a 10 means

A category is 10/10 only when all four exist:

1. **A written standard** - the rule is documented.
2. **An automated CI check** - a machine fails when the rule is broken.
3. **A dashboard or drill that proves it in production-like conditions** - not a local happy path.
4. **A named owner** - one accountable person, not a team.

A plan without a guard is not a 10. Code without a drill is not a 10. Independent or external proof
(a penetration test, store approval, a measured 10k-CCU run, a blind craft panel) is what separates
9 from 10.

## 2. Anchor scale

Every criterion uses the same 0-10 anchors:

| Score | Meaning |
|---:|---|
| 0 | Absent: nothing exists. |
| 3 | Ad hoc or undocumented: something works for the author only. |
| 5 | Partial standard, no enforcement: a document or a script, but drift is possible. |
| 7 | Written standard + CI check: drift fails the build. |
| 9 | Standard + check + dashboard/drill + named owner: proven in production-like conditions. |
| 10 | All four plus independent/external proof. |

Scores between anchors are allowed (for example 6.5) but must be explainable by the evidence string.
The sync script only validates ranges and arithmetic; the reviewer owns the judgment.

## 3. Dimensions and weights

Four dimensions, each weight **0.25**. Five criteria per dimension; each dimension's criteria weights
sum to 1.00. All weights are declared in `project-state.json`, so arithmetic is checkable.

### 3.1 Market Readiness (המוכנות לשוק)

Can a player in a chosen launch market discover, install, understand, trust and fairly play/pay?

| ID | Criterion | W | Score | Evidence / gap |
|---|---|---:|---:|---|
| M1 | Store and compliance artifacts (IARC, data safety, privacy manifest, ATT, age gate, deletion/export, legal copy) | 0.25 | 3 | `docs/public-production.md` runbooks only; no store listing, age gate or DSAR job (`FINDINGS.md` M1) |
| M2 | FTUE and first-session conversion (<= 20 s to first topple, skip/replay) | 0.20 | 6 | Four-card Rocco FTUE with first-run gate, skip and Help reopen (`LIN-14`); axe 0 serious/critical at 390x844 and 360x780; no <=20 s funnel or skip/replay telemetry yet (`FINDINGS.md` M2) |
| M3 | Monetization and fairness shell (shop, pass, IAP/receipts, ads SSV, spend limits, disclosed odds) | 0.20 | 2 | In-game Gem packs only; no purchase route in `contracts/http-api.md`; no real money (`FINDINGS.md` M3) |
| M4 | Analytics, consent, experimentation and market measurement (taxonomy, retention/LTV, ASO) | 0.20 | 2 | Consent panel, numeric allow-listed intake and pseudonymized sink ship (ANA-01); no vendor, attribution or ASO; DEC-08 vendors at G3 (`FINDINGS.md` M4) |
| M5 | Craft, accessibility and localization vs genre standard | 0.15 | 7 | `docs/UI_STYLE_GUIDE.md`, axe gate `check-a11y.ps1`, i18n foundation (I18N-01, 33 browser specs); full conversion and blind panel pending (`FINDINGS.md` M5) |

Weighted: 0.75 + 1.20 + 0.40 + 0.40 + 1.05 = **3.80**.

> Arithmetic note: the planning draft printed 3.60 from the sum `0.75+1.00+0.40+0.40+1.05`, which
> implies M2 = 5. The 2026-12-17 reconciliation scores M2 = 6 (the FTUE ships without funnel
> measurement), so the weighted mean is 3.80. The rubric's arithmetic rule (section 4) wins over the
> draft's total.

### 3.2 Code Quality (איכות קוד)

Technical excellence, maintainability, architectural integrity.

| ID | Criterion | W | Score | Evidence / gap |
|---|---|---:|---:|---|
| C1 | Build/CI determinism and supply hygiene (pinned SDK, 0 warnings, every-push verify, SCA/secret/URL scans) | 0.20 | 9 | `STATUS.md`; `offline-check` 10/10; CycloneDX 1.5 SBOM from the restored packages, generated and CI-checked; signed release still needs the external certificate (`FINDINGS.md` C1) |
| C2 | Test depth and domain invariants (determinism, idempotency, audit, recovery) | 0.20 | 7.5 | 295/295 specs and 33 browser specs verified 2026-12-17; contract check 57 routes/25 errors; generated client, manifest and `CTR-10` in CI; Unity parity fixtures remain (`FINDINGS.md` C2) |
| C3 | Architecture and seams (deterministic domain, adapters, module boundaries, contract-first) | 0.25 | 7 | `contracts/api.openapi.yaml` 1.0.0 frozen; contract and architecture fitness checks in CI; PX-02 seams extracted; generated client and manifest with `CTR-10` landed; some multi-purpose server files remain (`FINDINGS.md` C3) |
| C4 | Static analysis, typing, complexity budgets | 0.15 | 7 | ESLint 10 + TypeScript 5 with opt-in `checkJs` and size/complexity budgets; `scripts/check-web.ps1` runs in verify and release CI (PX-13; `FINDINGS.md` C4) |
| C5 | Docs/source-of-truth integrity (generated counts, no contradiction) | 0.20 | 6 | `generate-doc-facts -FailOnDrift`, contract and dashboard validators in CI; X-07 resolved; `docs/parallel/FINDINGS.md` register added; no automated contradiction check yet (`FINDINGS.md` C5) |

Weighted: 1.80 + 1.50 + 1.75 + 1.05 + 1.20 = **7.30**.

### 3.3 Development Velocity (קצב פיתוח)

Progress against milestones and roadmap gates (trajectory, not completeness).

| ID | Criterion | W | Score | Evidence / gap |
|---|---|---:|---:|---|
| V1 | Gate/milestone burn-down against the roadmap | 0.25 | 7 | G0 passed 2026-12-15 (`docs/parallel/gates/G0.md`); R0 done, R1 active |
| V2 | Delivery throughput and release cadence | 0.20 | 8 | v1.2.0 shipped; 295/295 specs; W0 enablers landed |
| V3 | Decision latency and scope discipline | 0.20 | 6.5 | DEC-01/02/04/05/06/07 accepted or closed, DEC-02 implemented; DEC-03 catalog and DEC-08 vendors wait for G3; the working set is uncommitted (`FINDINGS.md` V3) |
| V4 | Verification/evidence culture | 0.15 | 8 | `offline-check` 10/10, facts `-FailOnDrift`, contract, web, a11y and dashboard `-ValidateOnly` in CI; gate bundle defined (`docs/parallel/gates/`) |
| V5 | External blocker exposure (tenant, DNS/TLS, host, signing cert) | 0.20 | 4 | None provisioned; blocks R1 and later (`FINDINGS.md` V5) |

Weighted: 1.75 + 1.60 + 1.30 + 1.20 + 0.80 = **6.65**.

### 3.4 Operational Readiness (מוכנות תפעולית)

Stability and preparedness for full-scale release.

| ID | Criterion | W | Score | Evidence / gap |
|---|---|---:|---:|---|
| O1 | Observability and SLOs (metrics, tracing, meaningful health, alerting) | 0.20 | 5 | Local `/metrics` (MON-01), deep `/api/v1/health/ready` (OPS-01), bounded trace correlation (OPS-02) and SLO alerts, dashboard and runbook (OPS-03); no production scrape or alert drill yet (`FINDINGS.md` O1) |
| O2 | Resilience and DR proof (backups, restore, failover, audit integrity) | 0.20 | 5 | Backup/restore scripts and a chained audit; `drill-restore.ps1` passed 2026-12-16 (202 files, 432 MB, RTO 20.7 s, restored server ready); no off-host failover (`FINDINGS.md` O2) |
| O3 | Scale and capacity proof (10k CCU, write amplification, shared state) | 0.25 | 2 | `LOAD-01` is a 50-user local run; whole-document JSONB writes; file audit and identities (`FINDINGS.md` O3) |
| O4 | Security operations (ASVS/DAST, pen test, SBOM, IR, key rotation) | 0.20 | 5 | CSP, headers, audit, signing, CycloneDX SBOM, an 11-check local DAST smoke and IR/key-rotation runbooks; no independent pen test or signed attestation (`FINDINGS.md` O4) |
| O5 | Release/incident/support/cost operations (canary, rollback, on-call, support SLA, FinOps) | 0.15 | 4 | Docker/Caddy/rollback scripts plus incident, key-rotation, canary, support-SLA and cost runbooks; no executed drill, on-call rotation or real invoice (`FINDINGS.md` O5) |

Weighted: 1.00 + 1.00 + 0.50 + 1.00 + 0.60 = **4.10**.

## 4. Arithmetic rules (machine-checked)

`scripts/sync-dashboard.ps1` fails when any of these is false:

1. Exactly the four dimensions `market|code|velocity|ops`; dimension weights sum to 1.0 +/- 0.001.
2. Each dimension has five criteria; criterion weights sum to 1.0 +/- 0.001.
3. A dimension's `score` equals its weighted criteria mean +/- 0.05.
4. `overall` equals the weighted dimension mean +/- 0.05.
5. `band` matches the thresholds in section 5; every score is in [0, 10].
6. Every criterion carries a non-empty `evidence`; ids are unique; `history` holds at most 24 entries.
7. `roadmap.phases` is exactly R0..R5 in order with gates G0..G5.

## 5. Bands and GA thresholds

| Band id | Range | Label (Hebrew) | Meaning |
|---|---|---|---|
| `not-ready` | < 4.5 | לא מוכן | Not ready: foundational work missing. |
| `early` | 4.5 - 5.9 | מוקדם - פערים מהותיים | Early: material gaps. |
| `on-track` | 6.0 - 7.4 | בכיוון - עם פערים | On track, gaps remain. |
| `launch-capable` | 7.5 - 8.9 | כשיר להשקה | Launch-capable. |
| `exemplary` | 9.0 - 10 | מופתי | Exemplary. |

**GA threshold: every dimension >= 7.5 and overall >= 8.5**, plus gate G5 evidence. There is no
compensating average: one dimension below 7.5 blocks GA even when the overall is high.

## 6. Baseline (2026-12-14)

| Dimension | Score | Confidence |
|---|---:|---|
| Market Readiness | 3.40 | medium |
| Code Quality | 6.23 | high |
| Development Velocity | 6.00 | medium |
| Operational Readiness | 3.50 | medium |
| **Project Health (weighted)** | **4.78 -> displayed 4.8** | medium |
| Band | `early` | - |

Baseline evidence date: 2026-12-14. The planning draft used a 229/229 spec count; parallel W0 moved
the suite 238 -> 240 -> 286. The full offline wrapper passes **10 of 10 stages with 286 of 286 specs
and 33 browser specs on 2026-12-15**. Count generation belongs to `scripts\generate-doc-facts.ps1` and
G0 (X-01); `scripts\sync-dashboard.ps1` now fails when `meta.baselineSpecs` drifts from
`docs\parallel\generated\FACTS.md`, so no one hand-edits the number.

### 6.1 Wave 0 re-score (G0, 2026-12-15)

The baseline was scored against stale evidence: several gaps on the page had already been fixed in the
repository. This review corrects the evidence and re-scores only where the verification changed. No
finding was deleted; each open gap is recorded in `docs/parallel/FINDINGS.md`.

| Dimension | Baseline | G0 re-score | What changed |
|---|---:|---:|---|
| Market Readiness | 3.40 | 3.40 | Evidence corrected (i18n foundation, axe gate); no market gap closed |
| Code Quality | 6.23 | 7.30 | C2 7 -> 7.5 (contract check in CI), C3 6.5 -> 7 (OpenAPI 1.0.0 frozen), C4 4 -> 7 (ESLint 10 + TS 5 + `checkJs`), C5 4 -> 6 (facts, validators, findings register) |
| Development Velocity | 6.00 | 6.65 | V1 5.5 -> 7 (G0 passed), V3 5.5 -> 6.5 (decisions accepted), V4 7.5 -> 8 (CI checks wired) |
| Operational Readiness | 3.50 | 4.10 | O1 2 -> 5 (local `/metrics`, MON-01); no drill or scale proof added |
| **Project Health (weighted)** | **4.78** | **5.36 -> displayed 5.4** | still `early`; GA floors unchanged |
| Band | `early` | `early` | - |

Checks behind the re-score, all green on 2026-12-15: `generate-doc-facts.ps1 -Check -FailOnDrift`
(286/33, config v15), `check-api-contract.ps1` (43 routes, 23 errors), `check-web.ps1` (ESLint 10,
TS 5), `sync-dashboard.ps1 -ValidateOnly` (4 dimensions, weights 1.000, overall 5.36, band `early`),
`offline-check.ps1` (10/10). The re-score is recorded in `history` with gate `G0`; the gate evidence
bundle is `docs/parallel/gates/DG0.md`.

### 6.2 Calibration against the blueprint's 6.5

The parallel R&D strategy reports an overall **6.5/10** as the unweighted mean of 16 category
confidences, including strong domain-layer scores (architecture 7.5, code quality 6.0, performance
7.5, accessibility 7.5, cost 3.0, DX 4.0). This dashboard measures **GA readiness** with four weighted
launch dimensions and ship-gating floors, so 4.8 at the baseline (5.4 after the G0 re-score) is
consistent with 6.5, not contradictory. The same
evidence anchors are reused; the difference is the weighting and the launch floor.

### 6.3 Truth reconciliation (2026-12-17)

The post-G0 pilot hardening left `project-state.json` behind the repository: `meta.baselineSpecs` was
still 286/286 while `FACTS.md` reported 295, the FTUE and restore-drill evidence were stale, and the
contract row still said 43 routes. This is a DG0 follow-up, not a new gate; no finding was deleted.

| Dimension | G0 | 2026-12-17 | What changed |
|---|---:|---:|---|
| Market Readiness | 3.40 | 3.80 | M2 4 -> 6: the four-card Rocco FTUE ships with a first-run gate, skip and a11y checks; no <=20 s funnel measurement |
| Code Quality | 7.30 | 7.30 | Evidence only: 295/295 specs, 57 routes/25 errors |
| Development Velocity | 6.65 | 6.65 | Evidence only: 295/295 specs |
| Operational Readiness | 4.10 | 4.10 | Evidence only: restore drill recorded, no off-host failover |
| **Project Health (weighted)** | **5.36** | **5.46 -> displayed 5.5** | still `early` |
| Band | `early` | `early` | - |

Checks behind the reconciliation, 2026-12-17: `generate-doc-facts.ps1 -Check -FailOnDrift` (295/33,
config v15), `check-api-contract.ps1` (57 routes, 25 errors), `offline-check.ps1` (10/10, 295/295),
`sync-dashboard.ps1 -ValidateOnly` (4 dimensions, weights 1.000, overall 5.46, band `early`). The
corrections are listed in `docs/parallel/FINDINGS.md` "Reconciliation (2026-12-17)".

## 7. Score caps (anti-inflation)

Caps are applied by the reviewer at a review, then written into the state; the script enforces ranges
and arithmetic, not judgment.

| Condition | Cap |
|---|---|
| Any open P0 defect | Affected dimension <= 6.0 and overall <= 5.0 |
| A gate evidence column missing or empty | Affected dimension <= 8.0 |
| A score change with no linked evidence string | Rejected by the sync script |
| A criterion with no dashboard/drill | <= 7 regardless of documents |
| A dimension below 7.5 | GA blocked (no compensating average) |

A cap is recorded in the affected dimension's `summary` or `topGaps` so the reader sees why the number
is low.

## 8. Evidence format

Use one of:

- `path:line` or `path` for a repository document (`docs/global-launch.md:54-57`).
- A spec or check id plus its observed result (`SEC-08`, `offline-check 7/7`).
- Recorded command output with a date (`2026-12-15: dotnet ... 286 specs`).
- A URL only for a local, non-secret dashboard (`http://localhost:5086/`).

Never cite a private plan file, a chat message or a memory. Never cite a number that no script
generates. If the evidence is a screenshot set, cite its manifest and the reviewer.

## 9. Update protocol

1. Edit only `docs/dashboard/project-state.json` (never the generated blocks in `status.json`).
2. Add a `history` entry for every review (date, gate, overall, four dimension scores). The script
   drops the oldest entry above 24 and refuses duplicate date+gate+scores.
3. Run `powershell -ExecutionPolicy Bypass -File scripts\sync-dashboard.ps1 -ValidateOnly`, then the
   writing mode.
4. Attach the review to the gate note (`GATE_TEMPLATE.md`) with the reviewer's name and the preview
   artifact.
5. A retrospective score, never a target. Do not move a number to make a gate look closer.


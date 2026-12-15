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
| M1 | Store and compliance artifacts (IARC, data safety, privacy manifest, ATT, age gate, deletion/export, legal copy) | 0.25 | 3 | `docs/public-production.md` runbooks only; no store listing, age gate or DSAR job |
| M2 | FTUE and first-session conversion (<= 20 s to first topple, skip/replay) | 0.20 | 4 | Deep core loop (256-spec suite); no first-run tutorial (`docs/parallel/README.md`, L3) |
| M3 | Monetization and fairness shell (shop, pass, IAP/receipts, ads SSV, spend limits, disclosed odds) | 0.20 | 2 | In-game Gem packs only; no purchase route in `contracts/http-api.md`; no real money |
| M4 | Analytics, consent, experimentation and market measurement (taxonomy, retention/LTV, ASO) | 0.20 | 2 | No telemetry code; vendors are named only; DEC-08 open |
| M5 | Craft, accessibility and localization vs genre standard | 0.15 | 7 | `docs/UI_STYLE_GUIDE.md`, A11Y-05/06; no i18n, no blind panel |

Weighted: 0.75 + 0.80 + 0.40 + 0.40 + 1.05 = **3.40**.

> Arithmetic note: the planning draft printed 3.60 from the sum `0.75+1.00+0.40+0.40+1.05`, which
> implies M2 = 5. M2 is scored 4 (no FTUE exists), so the weighted mean is 3.40. The rubric's
> arithmetic rule (section 4) wins over the draft's total.

### 3.2 Code Quality (איכות קוד)

Technical excellence, maintainability, architectural integrity.

| ID | Criterion | W | Score | Evidence / gap |
|---|---|---:|---:|---|
| C1 | Build/CI determinism and supply hygiene (pinned SDK, 0 warnings, every-push verify, SCA/secret/URL scans) | 0.20 | 9 | `STATUS.md`; `scripts/offline-check.ps1` 7/7; CI green; no SBOM or signed-release verification |
| C2 | Test depth and domain invariants (determinism, idempotency, audit, recovery) | 0.20 | 7 | 256/256 specs verified 2026-12-15 (offline wrapper 10/10), 31 browser cases; no contract tests (CTR-01) |
| C3 | Architecture and seams (deterministic domain, adapters, module boundaries, contract-first) | 0.25 | 6.5 | Strong domain; `contracts/api.openapi.yaml` 0.1 draft, generated client pending PX-03; multi-purpose server files |
| C4 | Static analysis, typing, complexity budgets | 0.15 | 4 | No JS lint or `checkJs` (DEC-02 open); the client entry points are still very large |
| C5 | Docs/source-of-truth integrity (generated counts, no contradiction) | 0.20 | 4 | X-01 closed for current claims by `generate-doc-facts.ps1`; X-07 inline-auth claim open; style guide cross-links stale |

Weighted: 1.80 + 1.40 + 1.625 + 0.60 + 0.80 = **6.23**.

### 3.3 Development Velocity (קצב פיתוח)

Progress against milestones and roadmap gates (trajectory, not completeness).

| ID | Criterion | W | Score | Evidence / gap |
|---|---|---:|---:|---|
| V1 | Gate/milestone burn-down against the roadmap | 0.25 | 5.5 | M1 done; W0 in progress; G0 not passed (`docs/parallel/gates/G0.md`) |
| V2 | Delivery throughput and release cadence | 0.20 | 8 | v1.2.0 shipped; 258-spec suite; parallel W0 enablers landed |
| V3 | Decision latency and scope discipline | 0.20 | 5.5 | DEC-01/02/03/08 open; a large uncommitted W0 working set |
| V4 | Verification/evidence culture | 0.15 | 7.5 | CI + `offline-check` enforced; gate evidence bundle now defined (`docs/parallel/gates/`) |
| V5 | External blocker exposure (tenant, DNS/TLS, host, signing cert) | 0.20 | 4 | None provisioned; blocks R1 and later |

Weighted: 1.375 + 1.60 + 1.10 + 1.125 + 0.80 = **6.00**.

### 3.4 Operational Readiness (מוכנות תפעולית)

Stability and preparedness for full-scale release.

| ID | Criterion | W | Score | Evidence / gap |
|---|---|---:|---:|---|
| O1 | Observability and SLOs (metrics, tracing, meaningful health, alerting) | 0.20 | 2 | No OTEL or metrics; `/health` never probes database or disk |
| O2 | Resilience and DR proof (backups, restore, failover, audit integrity) | 0.20 | 5 | Backup/restore scripts and a chained audit exist; no drill evidence |
| O3 | Scale and capacity proof (10k CCU, write amplification, shared state) | 0.25 | 2 | `LOAD-01` is a 50-user local run; whole-document JSONB writes; file audit and identities |
| O4 | Security operations (ASVS/DAST, pen test, SBOM, IR, key rotation) | 0.20 | 5 | CSP, headers, audit and signing; no DAST, pen test, SBOM or IR runbook |
| O5 | Release/incident/support/cost operations (canary, rollback, on-call, support SLA, FinOps) | 0.15 | 4 | Docker/Caddy/compose/rollback scripts; no canary drill, on-call, support SLA or cost model |

Weighted: 0.40 + 1.00 + 0.50 + 1.00 + 0.60 = **3.50**.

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
the suite 238 -> 240 -> **256** while this pack was built. The full offline wrapper passed **10 of 10
stages with 256 of 256 specs on 2026-12-15**, so the dashboard's 256/256 snapshot is verified. Count
generation still belongs to `scripts\generate-doc-facts.ps1` and G0 (X-01); no one hand-edits the
number. Scores stay at the reviewed baseline; the next review at G0 re-scores with the W0 enablers
(contract pack, generated facts, PWA hardening) included.

### 6.1 Calibration against the blueprint's 6.5

The parallel R&D strategy reports an overall **6.5/10** as the unweighted mean of 16 category
confidences, including strong domain-layer scores (architecture 7.5, code quality 6.0, performance
7.5, accessibility 7.5, cost 3.0, DX 4.0). This dashboard measures **GA readiness** with four weighted
launch dimensions and ship-gating floors, so 4.8 is consistent with 6.5, not contradictory. The same
evidence anchors are reused; the difference is the weighting and the launch floor.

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
- Recorded command output with a date (`2026-12-15: dotnet ... 256 specs`).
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


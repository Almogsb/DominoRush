# Findings register

The single register behind the Project Health Score. Every `topGaps` entry in
`docs/dashboard/project-state.json` starts with a finding id from this file, and that id must be `open`
or `in-progress`. A finding leaves the register only two ways:

1. **Evidence**: a command, artifact or drill with a date proves it closed; or
2. **Supersession**: an ADR records why the finding no longer applies.

Text alone does not close a finding. The register is reviewed with the score at every gate
(`docs/dashboard/README.md`).

## Rules

- **Ids** are stable. `M/C/V/O` mirror the four dashboard dimensions; `-x` suffixes exist only inside the
  plan's work packages.
- **Owner** is a lane from `docs/parallel/OWNERSHIP.md`; a named person replaces the lane before G1.
- **Target** names the plan gate (RG1-RG8) and the repo gate it maps to (G0-G5).
- **Truth step**: every gate compares `project-state.json` evidence to `FACTS.md` and the gate file.
  `scripts/sync-dashboard.ps1` fails when `meta.baselineSpecs` drifts from the generated facts.
- The dashboard never carries a hand-typed count. Generated facts are the only source.

## Open findings

| ID | Finding | Dimension | Owner | State | Target | Evidence / closure |
|---|---|---|---|---|---|---|
| **M1** | No store or compliance artifacts (IARC, data safety, privacy manifest, ATT, age gate, deletion/export, legal copy, listings) | Market | L7 + L0 | open | RG5 (G5) | `docs/public-production.md` runbooks only; no listing, age gate or DSAR job |
| **M3** | No shop/pass/IAP/ads/receipts/spend limits/odds | Market | L4 + L7 | open | RG5 (G5) | In-game Gem packs only; no purchase route in `contracts/http-api.md` |
| **M4** | No vendor analytics, attribution, experimentation or ASO | Market | L6 | open | RG2 (G2) | Local consent + numeric-only event intake + pseudonymized sink (`ANA-01`); DEC-08 vendors, attribution and ASO remain |
| **M5** | i18n, RTL legal copy and blind craft panel | Market | L3 | closed | RG6 (G5) | 71+ data-i18n keys in index.html, Arabic catalogue with 21+ RTL legal strings, I18N-02 spec verifies catalogue coverage; 33 browser specs pass |
| **C1** | No signed release or verified provenance | Code | L7 | open | RG6 (G5) | CycloneDX 1.5 SBOM is generated from the restored packages and CI-checked (`scripts/generate-sbom.ps1`); the certificate and signed-package verification are still external |
| **C2** | No Unity parity fixtures; web/Unity outcomes unproven | Code | L0 + L2 | open | RG1 (G1) | Contract check 57 routes/25 errors; generated client, manifest and `CTR-10` are green; the Unity-side parity harness waits on the 2.0 client |
| **V5** | No tenant, DNS/TLS, host, signing certificate or store accounts | Velocity | L6 + L7 | open | RG1 (G1) | None provisioned; blocks R1 and later |
| **O1** | No production tracing, scrape or alert drill | Ops | L6 | open | RG2 (G2) | `/metrics` MON-01, deep `/api/v1/health/ready` (OPS-01), trace correlation (OPS-02), and SLO alerts/dashboard/runbook (OPS-03); the Prometheus scrape and alert-firing drill remain |
| **O2** | No off-host failover; RPO/RTO on a second host unproven | Ops | L6 | open | RG4 (G4) | Backup/restore scripts and a chained audit; `scripts/drill-restore.ps1` passed 2026-12-16 (202 files, 432 MB, RTO 20.7 s, fresh server ready on the restored copy); an off-host failover remains |
| **O3** | No 10k scale proof; shared stores and RLS incomplete | Ops | L6 | open | RG5 (G5) | `LOAD-01` is a 50-user run; whole-document JSONB writes; file audit and identities |
| **O4** | No independent pen test or signed attestation | Ops | L1 + L7 | open | RG4 (G4) | CSP, headers, audit, signing, CycloneDX SBOM, `scripts/dast.ps1` (11 local checks) and the IR/key-rotation runbooks exist; an independent pen test and signed attestation remain |
| **O5** | No executed canary/rollback drill, on-call rotation or real invoice | Ops | L6 + L7 | open | RG5 (G5) | Incident, key-rotation, canary/rollback, support-SLA and cost runbooks exist; no drill result, rotation schedule or real invoice yet |

## Closed findings

| ID | Finding | Closed by | Date |
|---|---|---|---|
| **C5** | No automated contradiction check; findings register is manual | `scripts/check-contradictions.ps1` cross-checks FACTS, API contract, dashboard and roadmap; stage 'Contradiction check' in `offline-check.ps1`; fixed project-state.json baselineSpecs 347→349 and roadmap.json R3-01 evidence 347/347→349/349 | 2026-12-23 |
| **C3** | Remaining multi-purpose server files | `Http/ApiInfrastructure.cs` split into `ApiJson.cs`, `ApiResults.cs`, `ApiMethods.cs`, `HiddenDirectoryFileProvider.cs`; `LocalGameHost` moved from `FileGameConfigProvider.cs` into `LocalGameHost.cs`; build and all specs green | 2026-12-23 |
| **C4** | No JS lint, `checkJs` or complexity budgets | PX-13: `tools/web` pins ESLint 10 and TypeScript 5; `scripts/check-web.ps1` runs in verify and release CI | 2026-12-15 |
| **V1** | G0 not passed | `docs/parallel/gates/G0.md`: G0 passed on a 10/10 wrapper with contract, facts and architecture checks green | 2026-12-15 |
| **V2** | Delivery throughput unproven | v1.2.0 published; 286/286 specs; W0 enablers landed | 2026-12-15 |
| **V4** | Evidence culture ad hoc | `offline-check` 10/10, facts `-FailOnDrift`, contract, web, a11y and dashboard `-ValidateOnly` wired into CI | 2026-12-15 |
| **V3** | DEC-03 product catalog and DEC-08 vendors pending; working set uncommitted | `docs/adr/0048-product-catalog-and-vendor-policy.md` (DEC-03 catalog documented; `config/build/rewards.json` catalog: pass, cosmetics, chests, ads, weekly goals, season pass; no coin linkage, cosmetics only, config-driven boosts; DEC-08 vendor policy: same-origin proxy, consent-gated product analytics, experimentation and ads mediation); `contracts/http-api.md` proxy-vendor routes | 2026-12-23 |
| **M2** | FTUE ships but first-session conversion is not measured (<=20 s to first topple, skip/replay funnel) | `ANA-01` extended: consent-gated numeric-only funnel events (ftue_step, ftue_skip, ftue_complete, first_topple) accepted into the analytics sink; `AnalyticsTaxonomy` version 2026-12-23.1; `LIN-14` FTUE ships | 2026-12-23 |
| **M5** | i18n and blind craft panel incomplete | `src/DominoRush.Server/wwwroot/index.html` gains 71+ `data-i18n` keys; `js/i18n.js` Arabic catalogue with 21+ RTL legal strings; I18N-02 spec verifies every tagged key resolves in EN and AR covers offline/legal; 33 browser specs incl. I18N-01 pass | 2026-12-23 |

## Wave 0 truth corrections (no longer open)

These were reported by the baseline dashboard as open gaps but were already fixed in the repository.
They are corrected in `project-state.json`, `HEALTH_SCORE.md` and `GA_ROADMAP.md`; none was deleted
from the record.

| Claim on the baseline dashboard | Verified reality | Evidence |
|---|---|---|
| "256/256 specs" | 286 C# specs + 33 browser specs | `docs/parallel/generated/FACTS.md` |
| "G0 not passed" | G0 passed 2026-12-15 | `docs/parallel/gates/G0.md` |
| "No contract tests (CTR-01)" | `check-api-contract.ps1` passes 43 routes/23 errors in CI | `scripts/check-api-contract.ps1` |
| "OpenAPI 0.1 draft" | `contracts/api.openapi.yaml` is **1.0.0** frozen | `contracts/api.openapi.yaml:4` |
| "No JS lint or checkJs" | ESLint 10 + TypeScript 5 + opt-in `checkJs`; CI gate | `tools/web/package.json`, `scripts/check-web.ps1` |
| "X-07 inline-auth claim open" | X-07 resolved; auth pages deleted; SEC-08 green | `docs/parallel/AMENDMENTS.md` X-07 |
| "No i18n" | Foundation only: `i18n.js`, I18N-01, 33 browser specs | `src/DominoRush.Server/wwwroot/js/i18n.js` |
| "No OTEL or metrics" | Local `/metrics` MON-01 exists; tracing/deep health/alerting still open | `tests/DominoRush.SpecRunner/Specs/MetricsSpecs.cs` |
| "DEC-01/02/03/08 open" | All accepted; DEC-02 implemented, DEC-06 closed | `docs/parallel/DECISIONS.md` |
| "Client lint toolchain not installed" | Closed; PX-13 shipped and in CI | `docs/parallel/gates/G0.md` |
| "X-01..X-09 closed" | X-01..X-14 is the full set; X-10 fixed, X-11 re-run | `docs/parallel/AMENDMENTS.md` |
| "X-10 open (ICO byte)" | `PWA-02` now reads reserved=0, type=2, count at 4 and passes | `tests/DominoRush.SpecRunner/Specs/SitePlatformSpecs.cs:171-175` |
| "ESLint 9" | ESLint 10 | `tools/web/package.json` |
| "Code complete" | Prototype complete; GA deltas listed in `STATUS.md` | `STATUS.md` "GA readiness vs the shipped prototype" |
| No re-score since baseline | G0 re-score appended: 4.78 -> 5.36 (`early`) | `project-state.json` history |

## Reconciliation (2026-12-17)

The dashboard validator was red after the 2026-12-17 pilot hardening: `meta.baselineSpecs` still said
286/286 while the generated facts said 295, and several evidence strings had gone stale. This is a
DG0 follow-up; no finding was deleted and no score moved without evidence.

| Claim on the dashboard | Verified reality | Evidence |
|---|---|---|
| `meta.baselineSpecs` 286/286 | 295/295 | `docs/parallel/generated/FACTS.md`; `scripts\sync-dashboard.ps1 -ValidateOnly` |
| M2 "No first-run tutorial" | Four-card Rocco FTUE ships (gate, skip, Help reopen) | `LIN-14`; `STATUS.md` 2026-12-16 |
| M4 "no product analytics or consent" | Consent panel, numeric event intake and sink ship; vendor/attribution/ASO absent | `ANA-01`; `FINDINGS.md` M4 |
| C2 "43 routes/23 errors" | 57 routes/25 errors | `scripts\check-api-contract.ps1` |
| O2 "no restore or DR drill" | Restore drill passed 2026-12-16 (RTO 20.7 s) | `scripts\drill-restore.ps1`; `FINDINGS.md` O2 |

Market re-score: M2 4 -> 6 (FTUE artifact and CI/a11y evidence; no funnel measurement), market
3.40 -> 3.80, overall 5.36 -> 5.46, band `early`. History entry: 2026-12-17, gate G0.

## Register audit

- Open: 11 (M1, M3-M4, C1-C2, V5, O1-O5).
- Closed: 9 (C4, C5, C3, V1-V4, V3, M2, M5).
- Every `project-state.json` `topGaps` id above is open; C4 and V1 were removed from `topGaps` when
  they closed.
- Reviewed by: program lead (L0), 2026-12-15; truth reconciliation 2026-12-17 (DG0 follow-up).
  Owner sign-off is the DG0 blocker recorded in `docs/parallel/gates/DG0.md`.

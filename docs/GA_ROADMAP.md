# GA roadmap: from v1.1 to a world-class launch

Status: execution roadmap, baseline 2026-12-14, last re-score 2026-12-15 (G0, overall 5.36). Managed on
the progress dashboard (`http://localhost:5086/`) and scored by `docs/dashboard/HEALTH_SCORE.md`.

This is the path from the current v1.2.0 build to General Availability. The prototype milestones and
GitHub issues #2-#23 remain in `docs/ROADMAP.md`; the product tracks deliberately deferred after v1
remain in ADR-0029. This document adds the launch gates, the work packages, the exit criteria and the
score thresholds. The dashboard reads the same phases from `docs/dashboard/project-state.json`.

## 1. How to read this roadmap

- **Phase** R0-R5. Each phase ends at a **gate** G0-G5. A gate is an evidence bundle
  (`docs/dashboard/GATE_TEMPLATE.md`), not a meeting.
- **Status vocabulary** is the same four states as the dashboard: `done`, `active`, `todo`, `blocked`.
- **No gate passes on text alone.** Every gate needs four things for its claim: a written standard, an
  automated check, a dashboard or drill that proves it in production-like conditions, and a named
  owner. That is the definition of a 10 in the health rubric.
- **Preview-first.** Every gate also needs a preview artifact: a live URL or a dated screenshot set
  from `scripts/preview-shots.ps1` with its manifest, reviewed by a named person. The dashboard's
  "preview" block shows the newest set; the gallery keeps only files that still exist.
- **Scope cuts**, if capacity is lower than assumed, follow DEC-07: cut a wave-3 social or monetization
  item first; never cut L0, L1, L7 or the quality guilds (ADR-0033).

## 2. Phases, gates and exit criteria

| Phase | Focus | Gate | Exit criterion (one line) |
|---|---|---|---|
| **R0** | Truth and contracts | G0 | Counts generated; X-01..X-14 closed; OpenAPI v1 frozen; CODEOWNERS; dashboard truthful |
| **R1** | Trust and shell | G1 | AUTH-09..14 green; installable PWA under real CSP; contract CI; budgeted asset pipeline; staging up |
| **R2** | Playable commercial slice | G2 | Guest to account to FTUE to purchase to social E2E; receipt idempotency; a11y/visual baselines; p95 evidence |
| **R3** | Commercial loop | G3 | Economy simulation; sandbox purchases; red-team pass; store dry run; budgets met |
| **R4** | Store and scale | G4 | Play staged rollout; TestFlight approval; 10k-CCU ladder; restore/DR drill; cost dashboard |
| **R5** | GA launch and live operations | G5 | Blueprint metric bands; zero P0/P1; on-call/rollback proven; health score at GA thresholds |

GA requires **every health dimension >= 7.5 and overall >= 8.5**, in addition to G5. There is no
compensating average.

## 3. Critical path

```text
R0 truth + contracts
  -> R1 identity/session + PWA shell + staging
    -> R2 account link + FTUE + one sandbox purchase + one social action
      -> R3 full commercial loop + live ops + i18n
        -> R4 Android/iOS packaging + 10k CCU + DR
          -> R5 GA launch + live operations
```

The external inputs that block R1 and later are owner actions, not coding: an OIDC tenant, a domain,
a host, DNS/TLS, a signing certificate and store accounts. They are the top external blocker in the
health score (V5).

## 4. Phase detail

### R0 - Truth and contracts (G0, done 2026-12-15)

Goal: one source of truth, a frozen API contract, a verifiable ownership map and a management surface.

Work packages:

1. **Counts and contradictions.** Generate spec, browser-case, config and ADR counts from source;
   fail on drift; resolve X-01..X-14 in `docs/parallel/AMENDMENTS.md`. Evidence:
   `scripts/generate-doc-facts.ps1 -Check -FailOnDrift`, `docs/parallel/generated/FACTS.md`.
2. **Contract pack.** `contracts/http-api.md`, `contracts/api.openapi.yaml`,
   `contracts/error-codes.md`, `contracts/api-routes.txt`; `scripts/check-api-contract.ps1` fails on
   drift. OpenAPI **1.0.0** is frozen; deep response models are still needed before the generated
   client lands (PX-03, WP1.2).
3. **Ownership and freeze.** `docs/parallel/OWNERSHIP.md`: lane paths, collision hotspots, freeze
   register and ADR number claims (ADR-0033..0040 used; next free is 0041).
4. **Dashboard and roadmap.** This file, the rubric, the state, the schema, the gate template, the
   sync script and the preview harness. The dashboard must render the real state, not a mock.
5. **Config and economy groundwork.** v10 is frozen; v11 is the Merge Island release (ADR-0038); v12 froze the Stoke/Blueprint
   base; v13 froze the spark wallet fields; v14 is active with the Merge Island tuning; the next commercial schema number is **v15** (do not reuse v12-v14). The economy model and event taxonomy are
   drafts with decisions recorded (DEC-03, DEC-06).
6. **CI skeleton.** `offline-check.ps1` stays the single stage wrapper; add the contract and doc-facts
   checks without adding inline script/style to the product (CSP `default-src 'self'`).

Exit: G0 evidence bundle green, including the dashboard live with the baseline score and roadmap and
a reviewed preview artifact.

Preview checkpoint: dashboard on :5086 at both widths; baseline score and R0-R5 visible; current game
modes captured by `preview-shots.ps1` (home, feature sheets, lab presets).

### R1 - Trust and shell (G1, active)

Goal: a trusted account, an installable shell that survives the real CSP, and a staging environment.

Work packages:

1. **BFF session and CSRF.** Replace browser token storage and inline auth pages with server
   endpoints; AUTH-09..14 green; revocation and rotation tested (ADR-0035, PX-06/PX-07).
2. **OIDC provider.** Standard OIDC at a chosen tenant (DEC-01); JWKS read locally; redirect URI
   pinned; no client rewrite.
3. **PWA shell.** Installable from the home screen with the shipped CSP; missing `worker-src` and
   `manifest-src` added to the allowlist; update prompt; offline fallback. Audit and harden, never
   rebuild (X-09).
4. **Asset pipeline.** Fingerprinting, compression and budgets; no new runtime dependency; font
   strategy decided under `font-src 'none'` (X-06, DEC-08).
5. **Staging.** One Linux VPS + Caddy + managed Postgres, or a comparable staging host; health,
   logs and rollback proven (DEC-04).

Exit: auth, installability and staging evidence green; risk register updated.

Preview checkpoint: installable PWA opened from the home screen on a real Android device; auth flow
recorded under the shipped CSP; staging URL captured.

### R2 - Playable commercial slice (G2, todo)

Goal: one complete player journey, from first open to a supported purchase and one social action.

Work packages:

1. **Guest to account link.** Guest progress survives sign-in; merge rules tested; no duplicate
   wallet.
2. **FTUE.** First run to first TOPPLE in <= 20 s, skippable and replayable; retention events.
3. **One sandbox purchase.** Config v16 schema, shop endpoint, receipt validation, idempotency and
   refund path for one product.
4. **One social action.** A minimal friend/gift action, moderation and privacy boundaries included
   (ADR-0029 scope).
5. **Quality baselines.** Accessibility and visual baselines; p95 latency evidence; error, offline
   and update states.

Exit: an automated end-to-end path from guest to purchase to social action, with receipts and
idempotency proven.

Preview checkpoint: FTUE played end-to-end by a new player; one sandbox purchase; guest-to-account
flow; all captured as a dated set.

### R3 - Commercial loop (G3, todo)

Goal: the full loop is coherent, fair and operable.

Work packages:

1. **Shop, pass, ads.** Deterministic boosts and explicit time-savers; no turn bundles that buy Coins
   (DEC-03); disclosed odds; spend limits.
2. **Receipts and refunds.** Server-side verification, replay protection, refund revocation.
3. **Social and live ops.** Teams, gifting, leaderboards, moderation tools and a read-only CMS; one
   experimentation vendor through a same-origin proxy with consent (DEC-08).
4. **Localization and performance.** i18n foundation, RTL/LTR numbers, budgeted payloads.
5. **Security.** Threat-model delta, red-team exercise and CSP review.

Exit: economy simulation, sandbox purchase matrix, red-team pass, store dry run and budgets met.

Preview checkpoint: full shop/pass/social/settings screens; motion/audio reel; error/offline/update
states; store dry-run screenshots.

### R4 - Store and scale (G4, todo)

Goal: shippable packages and proven capacity.

Work packages:

1. **Packaging.** Android store package and iOS TestFlight; compliance artifacts, privacy manifest,
   age gate and data deletion (ADR-0036/0037).
2. **Scale.** The 10k-concurrent ladder: requests per second, database writes per second and audit
   throughput; horizontal app tier after the audit move off local files.
3. **Resilience.** Restore and DR drill; backup verification; audit-chain integrity.
4. **Operations.** Canary, rollback, on-call and support SLA; cost per DAU/CCU.

Exit: staged rollout, TestFlight approval, load ladder, restore/DR drill and cost dashboard.

Preview checkpoint: store listing previews, TestFlight build, staged-rollout dashboard, 10k-CCU graph,
restore/DR drill screenshots.

### R5 - GA launch and live operations (G5, todo)

Goal: launch, then keep the SLOs and the metric bands.

Work packages:

1. **Launch.** Store submission, staged rollout, support and refund runbooks.
2. **Live operations.** Season/event cadence, CMS, experiments, moderation rota.
3. **SLO and error budgets.** Alerting, dashboards, incident reviews and cost review.
4. **Health score at GA.** Every dimension >= 7.5, overall >= 8.5, no open P0/P1.

Exit: G5 evidence, GA metric bands met, on-call and rollback proven.

Preview checkpoint: live GA build, live-ops drill recording, support/refund run-through, first-week
SLO dashboard.

## 5. Current gate status

| Gate | Status | What is missing |
|---|---|---|
| G0 | **passed 2026-12-15** | Evidence: `docs/parallel/gates/G0.md`. Remaining R1 work: generated client (PX-03), Unity parity fixtures. Dashboard re-score is `docs/parallel/gates/DG0.md` |
| G1 | **active** | OIDC tenant, BFF cutover, CSP-safe install, staging, asset budgets |
| G2 | not started | Guest link, FTUE, one sandbox purchase, one social action, baselines |
| G3 | not started | Shop/pass/ads, receipts/refunds, social/live ops, i18n, security |
| G4 | not started | Store packages, 10k ladder, DR drill, cost dashboard |
| G5 | not started | GA launch, SLOs, live operations |

Evidence bundles live in `docs/parallel/gates/`. The dashboard gate template is the required shape:
standard, automated check, dashboard/drill, named owner, health snapshot, preview artifact, blockers,
sign-off.

## 6. Metrics that decide "world class"

The blueprint's launch bands remain the target; the health score is the management proxy. At GA:

- D1 retention >= 40 %, D7 >= 15 %, D30 >= 6 %.
- Crash-free sessions >= 99.5 %; p95 commit < 500 ms; p95 bootstrap < 1.5 s.
- Store rating >= 4.4; install-to-first-topple >= 80 % in <= 20 s.
- 10,000 concurrent players with the database and audit within limits.
- Cost per DAU and per CCU inside the approved budget (USD 35-70/month infrastructure baseline).
- Zero open P0/P1; on-call, rollback and restore drills proven.

## 7. Out of scope for GA

- The Splitter full branching tree beyond the MVP, and new product tracks deferred by ADR-0029.
- A Kubernetes platform, a custom analytics stack or an in-house ad network.
- TypeScript migration without a committed build step (DEC-02).
- Supabase Auth unless a tested standard-OIDC adapter exists (DEC-01).

## 8. Baseline note

The planning draft for this roadmap used a 229/229 spec count. Parallel W0 moved the suite
238 -> 240 -> **286**; the full offline wrapper passes **10 of 10 stages with 286 of 286 specs and 32
browser specs on 2026-12-15**. The dashboard cites the generated count from
`scripts\generate-doc-facts.ps1` (X-01) and `sync-dashboard.ps1` fails on drift. The health score was
re-scored at G0 on 2026-12-15 from 4.78 to **5.36** (`early`); the next re-score is the 2.0 re-baseline
at RG1.


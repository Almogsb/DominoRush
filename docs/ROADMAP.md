# Domino Rush roadmap

This is the staged plan for continued development. `TASKS.md` is the historical, phase-by-phase
execution record; this file is the forward-looking plan and the map to GitHub milestones and issues.
The repository is the source of truth: `github.com/Almogsb/DominoRush` (private).

GA execution and release gates live in `docs/GA_ROADMAP.md` (phases R0-R5, gates G0-G5, health score);
the live management surface is the dashboard in `docs/dashboard/README.md` (`http://localhost:5086/`).

**Live source of truth (2026-12-18):** `docs/roadmap/roadmap.json`; the site at `http://localhost:5086/` and
`docs/ROADMAP.generated.md` are generated from it by `scripts/roadmap-sync.ps1`. This document is the historical
narrative and reference; do not treat its counts or phase status as current.

## 2.0 re-baseline (2026-12-17)

The 10/10 master roadmap supersedes the line-first plan: the product core is **build a guided 3D domino run, then
topple it**, resolved by the server (D6, D7). The web line becomes a hidden, feature-frozen legacy mode (D13, D22) and
Unity 6 is the product client. The core design is `docs/2.0-core-design.md`, the art scope is
`docs/2.0-art-bible.md`, and the authority decision is ADR-0043. Everything below remains the historical line/GA
record and the legacy contract; it is not the forward product plan.

## Where the project stands (2026-12-09)

- The playable prototype and every non-infrastructure task in `TASKS.md` are implemented: Phases 1-5,
  the visual/animation system, the dev sandbox, endless progression, Legacy cards, the portrait
  phone layout, daily gifts, notifications, Machine/Empire, seasons, async battles and the timing
  game.
- The internal approval gate was withdrawn by the product owner on 2026-12-09. Development is
  open-world: public packages, services and tools are allowed under their own licenses.
- The pinned .NET SDK 10.0.403 is installed and the full suite passes on it: **352/352 specs**
  (Release build, 0 warnings, 0 errors).
- `scripts\approval-inventory.ps1` is now a dependency/hygiene inventory: 4/4 static checks and 5/5
  after a build (no packages, no secrets, runtime data ignored).
- The file store is still the default; `--store sqlite` adds a single-host transactional store with
  the same contract (`REPO-10`, `DBR-02`) and keeps the audit ledger beside the data root (ADR-0022).
- PostgreSQL is implemented for the shared pilot: `--store postgres`, `REPO-11`/`DBR-03`, a one-way
  file migration and pg_dump/pg_restore scripts (ADR-0023). The managed service remains an external step.
- Config **v7** makes turn capacity unbounded and raises the per-run technical sequence cap to 2,000
  (ADR-0020). The economy now has no turn ceiling: capacity upgrades continue without end.
- Config **v10** raises that per-run safety bound to 10,000 stones, the engine maximum, with matching
  ability and reward caps (ADR-0032). A TOPPLE therefore has no practical turn limit.
- Config **v11** adds the first temporary side game, Merge Island (ADR-0038): a qualifying TOPPLE feeds
  the side-turn wallet, the 5x5 merge board pays Domino turns, and the event window is two months.
- Config **v14** makes each merge spark produce one item, so the board and the economy stay readable;
  the Merge Island screen adds Coin Master-style art, collection strip, producer, drag-to-merge, motion
  and a non-blocking toast policy.
- Config **v15** reworks the core into the one-button endless line (ADR-0041): nine stones in four
  families, three pips, a seeded stream with FIRE/CHAIN reactions, Value Runs and Reaction Duo,
  delayed Mysteries, tokens and shields, the sub-linear streak multiplier, the five-zone tower and the
  rated attack side game. The v14 sequence core is frozen and keeps resolving existing runs.
- The 2.0 art layer is **Coin-Master-bright and portrait-first**: `css/theme-2.0.css` tokens, Rocco the Raccoon with quest outfits, ability-emblem stones instead of domino faces, and a four-card FTUE; see `docs/2.0-art-direction.md`.
- The **web line is the first pilot**; Unity 6 parity is deferred by ADR-0042 until line retention and a funded toolchain, with PAR-01 fixing the seed/position vectors. docs/2.0-pilot-readiness.md separates code-ready from external blockers.
- The player-facing Replay control was removed. Saved runs still replay through the API for
  determinism and audit. The placed-stones strip stays compact and never opens on hover; the
  explicit **All stones** button opens the full grid and the strip scrolls sideways.
- `scripts\scan-urls.ps1` passes: 422 text files scanned, 0 violations.
- **v1.2.0** is published with signed-capable packages and a green CI.
- CI (`.github/workflows/verify.yml`) installs the pinned SDK and runs the same verification on every
  push and pull request. A `v*` tag builds and publishes a GitHub release with the zip and manifest
  (`release` workflow); **v1.2.0** is published.
- The old `PENDING` rows are implementation/deployment work, not blockers. The remaining work is
  deployment infrastructure (database, identity, DNS/TLS, host), open balance decisions and the
  optional content backlog.

## World-class program (2026-12-14)

The product blueprint in the plan file is executed as ordered work packages. A package starts only
when the previous gate is green; every package adds specs, docs and a rollback note in the same
change.

| WP | Scope | Exit gate | Status |
|---|---|---|---|
| WP0 | Defects D-01..D-12: production branding, PWA, offline, caching, compression, theme, forced colours, a11y, docs | Every defect closed with a regression spec | Done - D-01..D-12 closed (D-01..D-05 by the WP2 BFF); Lighthouse installability and iOS splash art are external/manual |
| WP1 | Governance: ADRs, architecture, threat model, doc regeneration | Decisions recorded and CI green | Done for ADR-0035..0037; rest with the packages |
| WP2 | Vertical slice: server-side OIDC BFF, HttpOnly session, CSRF, Redis-ready store, bootstrap/session contract | AUTH-09..AUTH-16 and SEC-07/08 green; no token in JS | Done for the in-process store and stub provider; Redis adapter and the real tenant are external |
| WP3 | Core game polish and retention | Board, economy and progression evidence | Planned |
| WP4 | Cloud platform: Postgres, Redis, edge, observability, DR | Load and failover evidence | Planned (adapter done, managed services external) |
| WP5 | Login, rate limits and abuse defence | Identity gate green | Planned |
| WP6 | Mobile foundation: Capacitor, adapters, offline sync | Android pilot build | Planned (ADR-0036) |
| WP7 | Store launch and publishing | Store review package | Planned (ADR-0037) |
| WP8 | Live operations: events, telemetry, experimentation, support | Operations runbooks | Planned |
| WP9 | Monetisation: store, IAP validation, economy safety | Receipt and refund evidence | Planned |
| WP10 | Competitive and social systems | Post-launch track | Planned |

Gates: **G1** vertical slice green and no P0 defect; **G2** 10,000 concurrent LOAD-01 on the managed
stack; **G3** Android plus PWA pilot with retention data; **G4** store launch with IAP/refunds and
support; **G5** live-operations season with an incident drill.

## Stages

Each stage has an objective and exit criteria. Work items link to GitHub issues; the issue is the
unit of record and this document only keeps the plan.

### M1 - Baseline and verification (complete)

Objective: make GitHub the source of truth and keep every push verified on the pinned toolchain.

| Issue | Work item |
|---|---|
| #2 | Automated verification on every push (done: `verify` is green) |
| #3 | Optional network-disconnected run (closed; the black-holed offline run is proven) |
| - | SDK 10.0.403 installed locally and 352/352 specs green |

Exit criteria:
- Every push to `main` runs build, specs, dependency inventory and URL scan. (done)
- No environment drift between the local machine and CI. (done on windows-latest)

### M2 - Hardening and release candidate

Objective: close the remaining Phase 5 evidence gaps and freeze a prototype release candidate.

| Issue | Work item |
|---|---|
| #6 | Protection at rest for `data\secrets\rng.key` and backups |
| #7 | SAST/SCA baseline: `security-scan.ps1`, no vulnerable packages; keep in CI |

Exit criteria:
- The gate log has no open hardening questions.
- A release candidate is packaged with `scripts\package-release.ps1` and its manifest SHA-256 recorded.

### M3 - Shared pilot enablement

Objective: turn the loopback pilot into a shared deployment. These are now implementation and
operations tasks; the internal approval gate no longer applies. The storage work starts with
`docs/STORAGE_ADAPTER_PLAN.md` and #21-#23. The public-launch shape (host, Supabase, domain and the
10,000-concurrent sizing) is `docs/global-launch.md`.

| Issue | Work item |
|---|---|
| #8 | Database adapter (PostgreSQL/Supabase) and one-time data export |
| #9 | Identity provider integration (browser OIDC built; tenant external) |
| #21 | Storage step 1: decouple the audit ledger from the file repository (done) |
| #22 | Storage step 2: SQLite adapter + REPO-10/DBR-02 (done) |
| #23 | Storage steps 3-4: PostgreSQL adapter, migration and shared pilot (adapter/migration done; managed service external) |
| #10 | DNS name and TLS certificate (cert options/scripts done; real CA/DNS external) |
| #11 | Network host, service account and firewall opening (runbook done; host external) |
| #12 | Unattended start (per-user Startup shortcut done; service/admin task optional) |
| #13 | Code-signing certificate and signed release packages (sign and install-time publisher verification done; real certificate external) |

Exit criteria:
- `InternalShared` runs on the chosen host with the chosen identity provider, TLS and database.
- `LOAD-01` is repeated against the real host.
- Packages can be signed and verified before install (`-SignThumbprint`, `-ExpectedPublisherThumbprint`; DEP-07); a real code-signing certificate is external.

### M4 - Gameplay and content

Objective: decide the open balance questions and build the next product features.

| Issue | Work item |
|---|---|
| #14 | B-13: lock Machine/Empire bonuses at the first PLACE? (decided live, 2026-12-10) |
| #15 | Balance pass B-01..B-12 (defaults accepted, 2026-12-10) |
| #16 | Groups and social systems (post-v1 product track, ADR-0029) |
| #17 | Splitter forward-split MVP done (ADR-0031); full branching is a post-v1 product track |
| #18 | Live events (v8 window/theme/banner MVP; economy modifiers future) |
| #20 | Engine-only rendering features (real 3D, PBR, shadows, GPU particles, native mobile) |

Exit criteria:
- Every balance question is decided or explicitly kept as a prototype default.
- Any value change ships as a new config version with an updated economy report.
- A new feature has a written spec, acceptance tests and a threat-model update before code.

### M5 - Public production readiness

Objective: the legal, privacy, security and hosting work that a public deployment needs.

| Issue | Work item |
|---|---|
| #19 | Public production artifacts (Docker/compose/runbooks done; purchases external) |

Exit criteria:
- Approved plan with owners, budget and a production threat model.
- A public deployment is only considered after M1-M3 are complete.

## Rules that do not change

- Review the license of every new dependency and keep `THIRD_PARTY_NOTICES.md` current.
- Released config versions are frozen; balance changes ship as a new `game-config.vN.json`.
- Every committed mutation stays idempotent, deterministic and audited.
- The server remains authoritative; animation and UI never change an outcome.
- Never commit secrets, player data, backups or `.env` files.











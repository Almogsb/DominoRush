# Domino Rush roadmap

This is the staged plan for continued development. `TASKS.md` is the historical, phase-by-phase
execution record; this file is the forward-looking plan and the map to GitHub milestones and issues.
The repository is the source of truth: `github.com/Almogsb/DominoRush` (private).

## Where the project stands (2026-12-09)

- The playable prototype and every non-infrastructure task in `TASKS.md` are implemented: Phases 1-5,
  the visual/animation system, the dev sandbox, endless progression, Legacy cards, the portrait
  phone layout, daily gifts, notifications, Machine/Empire, seasons, async battles and the timing
  game.
- The internal approval gate was withdrawn by the product owner on 2026-12-09. Development is
  open-world: public packages, services and tools are allowed under their own licenses.
- The pinned .NET SDK 10.0.403 is installed and the full suite passes on it: **222/222**
  (Release build, 0 warnings, 0 errors).
- `scripts\approval-inventory.ps1` is now a dependency/hygiene inventory: 4/4 static checks and 5/5
  after a build (no packages, no secrets, runtime data ignored).
- The file store is still the default; `--store sqlite` adds a single-host transactional store with the
- PostgreSQL is implemented for the shared pilot: `--store postgres`, `REPO-11`/`DBR-03`, a one-way
  file migration and pg_dump/pg_restore scripts (ADR-0023). The managed service remains an external step.
  same contract (`REPO-10`, `DBR-02`) and keeps the audit ledger beside the data root (ADR-0022).
- Config **v7** makes turn capacity unbounded and raises the per-run technical sequence cap to 2,000
  (ADR-0020). The economy now has no turn ceiling: capacity upgrades continue without end.
- The player-facing Replay control was removed. Saved runs still replay through the API for
  determinism and audit. The placed-stones strip stays compact and never opens on hover; the
  explicit **All stones** button opens the full grid and the strip scrolls sideways.
- `scripts\scan-urls.ps1` passes: 288 text files scanned, 0 violations.
- **v1.1.0** is published with signed-capable packages, 228/228 specs and a green CI.
- CI (`.github/workflows/verify.yml`) installs the pinned SDK and runs the same verification on every
  push and pull request. A `v*` tag builds and publishes a GitHub release with the zip and manifest
  (`release` workflow); **v1.1.0** is published.
- The old `PENDING` rows are implementation/deployment work, not blockers. The remaining work is
  deployment infrastructure (database, identity, DNS/TLS, host), open balance decisions and the
  optional content backlog.

## Stages

Each stage has an objective and exit criteria. Work items link to GitHub issues; the issue is the
unit of record and this document only keeps the plan.

### M1 - Baseline and verification (complete)

Objective: make GitHub the source of truth and keep every push verified on the pinned toolchain.

| Issue | Work item |
|---|---|
| #2 | Automated verification on every push (done: `verify` is green) |
| #3 | Optional network-disconnected run (closed; the black-holed offline run is proven) |
| - | SDK 10.0.403 installed locally and 222/222 specs green |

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
`docs/STORAGE_ADAPTER_PLAN.md` and #21-#23.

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

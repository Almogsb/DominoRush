# Domino Rush roadmap

This is the staged plan for continued development. `TASKS.md` is the historical, phase-by-phase
execution record; this file is the forward-looking plan and the map to GitHub milestones and issues.
The repository is the source of truth: `github.com/Almogsb/DominoRush` (private).

## Where the project stands (2026-12-09)

- The playable prototype and every non-approval task in `TASKS.md` are implemented: Phases 1-5,
  the visual/animation system, the dev sandbox, endless progression, Legacy cards, the portrait
  phone layout, daily gifts, notifications, Machine/Empire, seasons, async battles and the timing
  game.
- The full spec suite passes: **214/214** (Release build, run in a throwaway copy because the
  approved SDK pin is unavailable on this machine; see issue #1).
- `scripts\scan-urls.ps1` passes: 277 text files scanned, 0 violations.
- `scripts\approval-inventory.ps1` reports 3 passed / 2 failed because the machine has .NET SDK
  10.0.115 instead of the approved 10.0.403 and a different Windows PowerShell build.
- Remaining work is either approval-gated (Phase 6) or explicitly out of scope by the product
  owner. Nothing else is blocked by code.

## Stages

Each stage has an objective and exit criteria. Work items link to GitHub issues; the issue is the
unit of record and this document only keeps the plan.

### M1 - Baseline and verification

Objective: make GitHub the source of truth and prove the suite in the approved environment.

| Issue | Work item |
|---|---|
| #1 | Restore the approved build environment (SDK 10.0.403, PowerShell 5.1.26100.9711) |
| #2 | Add automated verification on an approved self-hosted runner |
| #3 | Run the Phase 0 build with the network adapter physically disconnected |
| #4 | Attach formal approval evidence references for SDK, Edge and PowerShell |

Exit criteria:
- `scripts\approval-inventory.ps1` passes all checks on the build machine.
- `scripts\offline-check.ps1` passes end to end on the approved SDK.
- Every push to `main` runs the same checks.

### M2 - Hardening and release candidate

Objective: close the remaining Phase 5 evidence gaps and freeze a prototype release candidate.

| Issue | Work item |
|---|---|
| #5 | Confirm the Edge enterprise-policy proxy finding used by VIS-03 |
| #6 | Protection at rest for `data\secrets\rng.key` and backups |
| #7 | Use organisation-approved SAST/SCA tools |

Exit criteria:
- The gate log has no open hardening questions.
- A release candidate is packaged with `scripts\package-release.ps1` and its manifest SHA-256 recorded.

### M3 - Shared pilot enablement (approval-gated)

Objective: turn the loopback pilot into the internal shared pilot. Every item is `PENDING` in
`LICENSE_AND_APPROVALS.md`; code is ready or designed and must not precede approval.

| Issue | Work item |
|---|---|
| #8 | Approved database adapter (PostgreSQL/Supabase) and one-time data export |
| #9 | Approved identity provider integration |
| #10 | Internal DNS name and internal-CA TLS certificate |
| #11 | Internal network host, service account and firewall opening |
| #12 | Unattended Windows service or scheduled start |
| #13 | Code-signing certificate and signed release packages |

Exit criteria:
- `InternalShared` runs on the approved host with the approved identity provider, TLS and database.
- `LOAD-01` is repeated against the real host.
- Packages are signed and verified before install.

### M4 - Gameplay and content

Objective: decide the open balance questions and approve (or keep deferring) the content backlog.

| Issue | Work item |
|---|---|
| #14 | B-13: lock Machine/Empire bonuses at the first PLACE? |
| #15 | Full balance pass on B-01 to B-12 |
| #16 | Groups and social systems (out of scope until approved) |
| #17 | Splitter stone and branching tracks (out of scope until approved) |
| #18 | Live events (out of scope until approved) |
| #20 | Engine-only rendering features (blocked until an engine is approved) |

Exit criteria:
- Every balance question is decided or explicitly kept as a prototype default.
- Any value change ships as a new config version with an updated economy report.
- No out-of-scope feature starts without a spec, threat-model rows and an approval.

### M5 - Public production readiness

Objective: the legal, privacy, security and hosting work that a public deployment needs.

| Issue | Work item |
|---|---|
| #19 | Public production, legal, privacy and hosting plan |

Exit criteria:
- Approved plan with owners, budget and a production threat model.
- A public deployment is only considered after M1-M3 are complete.

## Rules that do not change

- No new package, CDN, font, image, audio asset or external service before an `APPROVED` row exists.
- Released config versions are frozen; balance changes ship as a new `game-config.vN.json`.
- Every committed mutation stays idempotent, deterministic and audited.
- The server remains authoritative; animation and UI never change an outcome.

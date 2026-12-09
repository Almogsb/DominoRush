# Domino Rush — execution backlog

Complete tasks in order. Do not start a phase while its exit criteria fail.

> Open work is now tracked as GitHub issues. See `docs/ROADMAP.md` for the staged plan and `STATUS.md` for the current snapshot; this file remains the historical execution record.
> 2026-12-09: the product owner withdrew the internal approval gate. Development is open-world; the `PENDING` items below are implementation tasks, not blockers.

## Phase 0 — guardrails and skeleton

- [x] Confirm the installed company-approved SDK and record it in `LICENSE_AND_APPROVALS.md`. (.NET SDK 10.0.403, attested 2026-12-07; formal evidence reference still to attach)
- [x] Create the repository/project structure from the master spec.
- [x] Configure all package sources to approved internal locations only; if no package manager is needed, keep it disabled. (`NuGet.config` clears every source; no package manager used)
- [x] Add offline build/test scripts. (`scripts/offline-check.ps1`, `scripts/offline-env.ps1`)
- [x] Add runtime URL/CDN/font scan. (`scripts/scan-urls.ps1`)
- [x] Create `game-config.v1.json` and schema/validator.
- [x] Create Domain primitives, `IClock`, repository and random-stream interfaces.
- [x] Create a dependency-free spec runner if no approved test framework is available.
- [ ] Prove build and tests run with the network disconnected. (Verified with zero package sources, zero resolved packages, telemetry/update checks off and HTTP(S) black-holed; a run with the network adapter physically disconnected is still pending)

Exit: zero unapproved dependencies and a repeatable offline build.

## Phase 1 — smallest vertical slice

- [x] Turn regeneration and capacity.
- [x] Player state and active sequence.
- [x] Gold, Gem and positive-only Mystery definitions.
- [x] Deterministic weighted draw.
- [x] Idempotent `PLACE`.
- [x] Deterministic `TOPPLE` with reward ledger and saved replay.
- [x] Atomic file repository and recovery test.
- [x] `/api/v1/bootstrap`, `/place`, `/topple`, `/topples/{runId}`.
- [x] Static single-screen UI with PLACE, TOPPLE, Normal and Skip.
- [x] Restart/persistence, double-click and retry scenarios.

Exit: build sequence, restart, continue, topple, grant once, reset and replay. (SCN-01, SCN-02)

## Phase 2 — combinations

- [x] Collection rules. (`combos[]` in versioned config, highest tier per TOPPLE; CMB-01, CFG-09)
- [x] Streak rules. (every maximal run pays its own tier; CMB-01)
- [x] Interaction rules. (ordered or any order, overlapping windows; CMB-01)
- [x] Wild maximization and deterministic tie-break. (exact linear dynamic program, earliest Wild first; ADR-0005, WILD-01)
- [x] Guaranteed versus possible preview. (Guaranteed = base + achieved combos, exact; Possible = Mystery ranges + next tiers; PRV-01)
- [x] Versioned config snapshots. (fingerprint stamp, write-once snapshots, immutable released versions, schema 1 migration; ADR-0006, SNAP-01..03)

Exit: full deterministic scenario matrix. (`tests/scenarios/phase2-combo-matrix.json`, CMB-01, CMB-02, WILD-01, PERF-04)

## Phase 3 — reaction engine and animation

- [x] Fire and Lightning. (`abilities[].reaction` in `game-config.v3.json`: Fire burns its neighbours for a strength drawn at TOPPLE, Lightning strikes the nearest eligible stones; ADR-0007, RCT-01, RCT-02, CFG-10)
- [x] Chain FIFO event queue. (one engine for TOPPLE and the preview: own activations, combos, then the FIFO effect queue; a replayed reaction stone fires one level deeper; RCT-03, RCT-06, PRV-02)
- [x] Depth/execution/reward caps. (depth 20, 1,000 executions, 4,000 reward events; no failure, no lost grant, `safetyLimitReached`; RCT-04, RCT-05, RCT-07, RCT-08, PERF-06)
- [x] Canvas 2D timeline renderer. (2.5D adapter behind `render/contract.js`; see `docs/VISUAL_ARCHITECTURE.md`)
- [x] Fast mode and reduced motion. (UI offers Normal/Fast/Skip; reduced motion defaults to Skip and disables shake, focus, slow motion and flashes)
- [x] Virtualization/object pooling for 500 stones. (camera culling, fixed particle and effect pools, per-tier budgets; JS-DIR-04)

Exit: no infinite loops, freezes, duplicate rewards or mode-dependent outcomes.

## Visual and animation system (`docs/VISUAL_ANIMATION_REQUIREMENTS.md`)

- [x] Analysis of the existing prototype and minimum change set (`docs/VISUAL_ARCHITECTURE.md` section 1).
- [x] Three layers: game logic (server, unchanged), animation presentation (`wwwroot/js/presentation`), rendering adapter (`wwwroot/js/render`). (ADR-0004, VIS-02)
- [x] Animation event system: committed run → frozen cue script; refuses runs whose timeline disagrees with the ledger. (JS-CUE-01..05)
- [x] PLACE entrance: arc, 3D tumble, landing squash, impact, power effect; never blocks the next PLACE. (JS-DIR-07)
- [x] First-person PLACE: one stone straight ahead hides the row; the new stone comes from the player's side into the front slot while the camera steps back one slot; the row grows without limit. (JS-CAM-01/02)
- [x] TOPPLE presentation: camera reveal, push, contact-model falls, per-stone powers, Mystery suspense and positive reveal, finale, summary, reset. (JS-SCENE-01)
- [x] Configurable, reusable effects for Gold, Gem, Lightning, Fire, Freeze, Magnet, Wild, Mystery and Chain; generated fallback for future stone types. (VIS-01, JS-THEME-01/02)
- [x] Camera: follow, framing, zoom, focus on special stones, shake, cinematic roll, orbit between the first-person and side views. (JS-CAM-03)
- [x] Placed-stones panel below the view: closed tiles marked by type, opening on hover, click, tap or keyboard to every stone's face art; follows the TOPPLE; virtualized. (JS-SEQ-01/02)
- [x] Bright, colourful daytime palette for the scene (sky, sun, clouds, hills, meadow) and the page.
- [x] Cartoon UI style for this and later phases (`docs/UI_STYLE_GUIDE.md`): wooden HUD pills with a turns meter, glossy raised buttons, paper panels with ribbon titles, outlined display lettering on the page and the canvas, cartoon stone outlines and a honey-wood track. Wider stones: the face seen in first person is 1:2.
- [x] Displayed wallet interpolates only towards the committed wallet; replays grant nothing. (JS-DIR-01/02, VIS-04)
- [x] Quality tiers with auto degradation, device-pixel-ratio caps, idle throttling. (JS-QUAL-01)
- [x] Generated Web Audio sounds synchronized with cues, off by default.
- [x] Visual lab (`/lab.html`) for presets, effects, Combo/Chain cues and a 500-stone stress run.
- [x] Browser specs executed in the approved Edge, headless and offline. (VIS-03)
- [ ] Engine-only features (real 3D meshes, PBR, shadows, GPU particles, native mobile builds): blocked until an engine is approved; Godot 4 is `NOT_REQUESTED`.
- [x] `ComboBonus` timeline kind from the Domain, presented as one combo banner at a time with exactly the committed grants. (JS-CUE-06)
- [x] `ChainReaction` timeline kind from the Domain (Phase 3): every firing with its targets and depth, `reactionStepMs` after what set it off; each event is matched to exactly one committed firing, and deep chains share the one-banner headline. (RCT-06, JS-CUE-07, JS-DIR-08)

## Developer tooling: dev sandbox (`run-dev-server.cmd`, development only)

- [x] Separate dev config (`config/dev/game-config.dev.json`, version `dev`), data (`data/dev`) and port (5081); never loaded by the normal server. (DEV-01, DEV-04)
- [x] Exact odds of every stone and PLACE result, expectations per PLACE/wallet/hour/day, per-length chances and on-screen TOPPLE length. (DEV-02)
- [x] Parameter editor with live validation; Apply saves the file and restarts the dev player in one locked, revision-checked step. (DEV-05, DEV-06)
- [x] Seeded simulation with the real PLACE draw and TOPPLE resolver. (DEV-03)
- [x] Dev player shortcuts (refill, place N with the real rule, restart) in the panel and as a DEV strip on the game page. (DEV-06)
- [x] Combos in the sandbox: sampled chance of every combo per sequence length, combo/Wild statistics in the simulation, editor for combo tiers, rewards, priority, value weights and combo delay. (DEV-03)
- [x] Reactions in the sandbox: combos-and-reactions outlook per length, per-ability firings, depths, cap hits and reaction rewards in the simulation, editor for Fire/Lightning/Chain rules and the reaction step. (DEV-03)

## Phase 4 — progression

- [x] Topple Charge and simulation. (spec 2.4 formula with every constant in config, level thresholds and unlocks, preview breakdown; incentive simulation of spec 13.6 with `scripts/incentive-simulation.ps1` and `docs/economy-report.md`; ADR-0008; CHG-01/02, LVL-01, INC-01)
- [x] Perfect Topple generation and feasibility validation. (seeded per player and generation, only feasible templates, never expires, claimed once; impossible targets reported by the validator and `/admin/config/validate`; ADR-0009; PFT-01..03)
- [x] Legacy inventory and three-slot loadout. (ranks capped with surplus Charge, `PUT /api/v1/legacy-loadout` only while the sequence is empty, locked by the first PLACE; ADR-0010; LEG-01..03)
- [x] Capacity upgrades. (`POST /api/v1/upgrades/capacity`, settles regeneration at the old capacity, never fills the new room; UPG-01/02)
- [x] Freeze, Magnet and Legacy stones. (capped Freeze bank, Magnet reaction `reaction:pull`, Legacy hybrid stone with a hidden token; FRZ-01, MAG-01, LEG-01)
- [x] Capped Topple Multiplier. (x1.5 cap, Coins only, from the sequence's own grants, +2% per qualifying TOPPLE with a combo; MUL-01)
- [x] Progression in the API, audit and UI. (bootstrap and TOPPLE views, audit balances and verifier rules, HUD Charge, progression panel, stage cues, dev tools; API-09, SEC-05, AUD-08, DEV-07, PRV-03, DET-04, CFG-11, JS-PRG-01/02)

Exit: medium and long sequences have distinct viable benefits; short spam is not optimal. (100,000 cycles per strategy in `docs/economy-report.md`: medium TOPPLEs win Charge and Perfect claims, the single long sequence wins the best run and top-tier combos, spam earns no Charge; INC-01)

## Phase 5 — hardening

- [x] Threat model and data-flow diagram. (`docs/threat-model.md`: diagram, trust boundaries, assets, STRIDE per element with controls and specs, known gaps, how to add rows)
- [x] Security headers and server validation review. (`docs/security-review.md`; headers on every response kind including host-filter rejections, 405 with `Allow`, dev files hidden from a normal server by physical path, pinned request limits, oversized bodies 400; SEC-01..04)
- [x] Audit ledger. (hash-chained `players/{id}/audit.jsonl` per commit, verifier and `GET /api/v1/admin/audit/verify` with dev admin only; AUD-01..07)
- [x] Backup/restore and corrupt-file recovery. (`scripts/backup-data.ps1` in commit-protocol order with a SHA-256 manifest, `scripts/restore-data.ps1` with lock and manifest refusal; lost player pointer recovered; BAK-01..04)
- [x] Accessibility and keyboard/touch checks. (`docs/accessibility.md`; focus ring contrast, 44 px primary targets, outlined HUD labels, combo line contrast, focus after the summary; A11Y-01..04)
- [x] 100-cycle local playtest instrumentation. (`scripts/playtest-report.ps1` -> `data/reports/playtest-{timestamp}.md`; PLAY-01)
- [x] Performance and memory reports. (`docs/performance-report.md`; PERF-01..06)
- [x] Economy (balance) report. (`docs/economy-report.md`: the 100,000-cycle incentive simulation of the Phase 4 progression with the v4 values, reproducible with `scripts/incentive-simulation.ps1`; INC-01)
- [x] Approval/license inventory final review. (register hashes re-verified; URL scan reads every non-binary file, inventory refuses binary content of any type; remaining gates in `LICENSE_AND_APPROVALS.md`)

Exit: prototype release candidate. (Open: the approval gates listed in `LICENSE_AND_APPROVALS.md`.)

## Phase 6 — Internal Shared Pilot (prepared; approval-gated)

- [x] Deployment package. (`scripts/package-release.ps1`: offline `dotnet publish` into `releases/.artifacts`, never `bin\Release` or `bin\Debug`; `releases/DominoRush-<version>/` and `.zip` with `release-manifest.json`: version, UTC time, SDK, runtime frameworks, data formats and the SHA-256 of every file; one product version in `Directory.Build.props`; ADR-0012; DEP-01, DEP-06)
- [x] Health check. (`GET /api/v1/health` in every host mode: status, version, active config version, start time, no player data; API-10)
- [x] Install and upgrade with automatic rollback. (`scripts/install-release.ps1`: verified before anything is written, side-by-side `versions\<version>`, verified stop, quiescent pre-upgrade backup, `current.json` switch, background start with logs, health check; a failed health check rolls back and restores the backup only if the failed version changed the data; `docs/deployment.md`; DEP-01..03, DEP-05)
- [x] Manual rollback, start and stop. (`scripts/rollback-release.ps1 [-RestoreData]` refuses migrated player files and says when `-RestoreData` is required; `start-release.ps1` and `stop-release.ps1` are idempotent and stop only a process verified by start time and command line; DEP-02, DEP-04, DEP-05)
- [ ] Unattended operation (Windows service or scheduled start). (Blocked: `Microsoft.Extensions.Hosting.WindowsServices` is `PENDING`; a Task Scheduler task or an `sc.exe` registration needs approval too; until then the pilot is started and stopped with the scripts)
- [ ] Signed release packages. (Blocked: an approved code-signing certificate is `PENDING`; meanwhile the manifest SHA-256 is recorded with the release and pinned with `-ExpectedManifestSha256`)
- [x] Database-ready persistence. (Every player save is a compare-and-swap on the loaded revision and the use cases retry a lost race from a fresh load; reference model of a shared store; PostgreSQL layout in `docs/db/postgresql-schema.sql`; ADR-0011; REPO-09, DBR-01)
- [ ] Approved database adapter. (Blocked: the database service, with Supabase as the owner's candidate, and the access path, the Npgsql driver or the provider's HTTP interface, are `PENDING`; the adapter must pass REPO-09, and `data\` is then exported into the tables once)
- [x] Identity and authentication modes, built in. (`--auth local|dev-users|jwt`; `dev-users`: the `X-Dev-User` header on loopback for local multi-player pilots and load tests, `run-pilot-server.cmd` on port 5082 with `data\pilot`; `jwt`: built-in validator for RS256 and ES256 public keys from a local JWKS file and HS256 from an environment variable, strict header and claim checks; identities mapped to players by subject hash through `IPlayerDirectory` with create-only bindings; the server resolves the player on every request; tokens in browser memory only; ADR-0013, `docs/internal-shared.md`; AUTH-01..07, SEC-06)
- [x] `InternalShared` host mode. (`--host-mode InternalShared` requires `jwt`, `--listen`, `--allowed-hosts` and exactly one TLS option: a certificate store thumbprint, a PFX with its password from an environment variable, or an approved gateway with `--behind-proxy --trusted-proxy`; TLS 1.2/1.3, HSTS, Host allowlist, forwarded headers only from trusted proxies, no dev or admin endpoints; invalid combinations exit with code 2 before the data directory is touched; `ExternalProduction` is not representable; HOST-01..03)
- [x] Per-identity rate limiting. (built-in ASP.NET Core rate limiting: a token bucket per identity, 10 per second with a burst of 30 by default in `InternalShared`, half the rate per client address without an identity; 429 with `Retry-After` and `RateLimited`; health and static files never limited; the page's Retry resends with the same idempotency key; HOST-04)
- [x] Concurrency and load tests. (LOAD-01: 50 concurrent dev-user players, twice the 25-player pilot, bootstrap, PLACE and TOPPLE over HTTP with no 5xx or lost update, every audit ledger verified, latency percentiles recorded; DBR-01: two server instances on one store; AUTH-07: concurrent first binds converge on one player)
- [ ] Approved identity provider integration. (Blocked: the provider, for example Microsoft Entra ID or Supabase Auth, with its issuer, audience and signing keys, and a browser sign-in client are `PENDING`; until then `jwt` accepts tokens issued elsewhere and the local pilot runs with `dev-users`)
- [ ] DNS name and internal-CA certificate. (Blocked: `PENDING`; once approved they are start options: `--allowed-hosts` and `--tls-cert-thumbprint` or `--tls-pfx`, or the gateway's certificate with `--behind-proxy`)
- [ ] Internal network host. (Blocked: the host, its locked-down service account and the firewall opening for the `InternalShared` port are `PENDING`; until then the pilot runs on loopback with `run-pilot-server.cmd`)

## Owner requests: endless progression and the phone screen (ADR-0015)

- [x] HOLD FOR AUTO PLACE: a 1.5 s hold latches AUTO (STOP to end), one ordinary PLACE every 250 ms, never overlapping; stops on no turns, a full sequence, errors, TOPPLE, a hidden tab, a sheet and a newly met Perfect target. (`js/ui/auto-place.js`; JS-UI-01)
- [x] Endless levels with a rising level curve; the Topple Multiplier cap rises 1% per level; capacity upgrades up to a 1,000-turn technical cap. (config v5; LVL-02, MUL-02)
- [x] Legacy cards: new card or copy per Legacy stone, endless card levels from copies, diminishing returns after the full-strength level, Cards sheet with copies and next-level effect. (LEG-04)
- [x] Portrait single screen: phone column without page scrolling, HUD on top, left rail (Level, Cards, Perfect, Bonus, Replay, Settings), right rail (feature screens), console at the bottom, sheets for everything else. (`css/layout.css`, `js/ui/panel-sheets.js`)
- [x] Audit balances for Legacy card copies. (`legacyCopies` group in `AuditBalances.Capture`: TOPPLE copies verify against the run's drops, PLACE, upgrades and loadout changes never change them; records written before the group existed still verify; AUD-09)
- [x] Re-run the incentive simulation and the economy report with config v5 (endless levels and cards). (Re-run on the active config `v6`, which keeps v5's levels and cards; all four criteria PASS; `docs/economy-report.md`)

## Deferred backlog

- [ ] Approved database adapter and internal multi-user deployment.
- [ ] Internal authentication, DNS and certificate.
- [x] Quests and seasons. (Built per `docs/ASYNC_BATTLES_AND_PROGRESSION_SPEC.md`: `docs/seasons.md`, ADR-0017)
- [ ] Groups/social systems.
- [ ] Events.
- [x] Skill-based side game. (The PERFECT timing game of the attack flow only: ADR-0014)
- [ ] Splitter and branching tracks.
- [ ] Public production/legal/privacy/hosting plan.

# Domino Rush

Two games live here: the **Unity game** (Tumble Kingdoms, `unity/`, start with [unity/README.md](unity/README.md)) and the
**web game with its .NET server** (`src/`, described below). Rules, commands and checks for contributors and coding
agents are in [AGENTS.md](AGENTS.md).

## Play the 2.0 build & topple preview

The new core is server-authoritative build & topple. With any local server running, open
**`http://localhost:5080/preview`** (dev 5081, pilot 5082). Pick a stone, place it on the guided path, then
**Topple**: the server validates the run, resolves the chain and pays the stars, and the page replays the returned
timeline. It is mobile-ready (390 px), keyboard/touch accessible and verified end to end by `BLD-26`.
See `docs/2.0-preview.md` and `docs/2.0-core-design.md`; the line game below remains the hidden legacy prototype.

Offline, dependency-free prototype of the Domino Rush PLACE / TOPPLE loop: Phase 0 guardrails, the Phase 1 vertical slice, Phase 2 combinations (Collection, Streak and Interaction combos, the Wild stone, the guaranteed/possible preview and versioned config snapshots), Phase 3 chain reactions (Fire, Lightning and Chain in a FIFO queue with hard caps), Phase 4 progression (Topple Charge, levels, capacity upgrades, Perfect Topple, Legacy items, the Freeze, Magnet and Legacy stones, the capped multiplier and the incentive simulation), Phase 5 hardening, and the visual and animation system of `docs/VISUAL_ANIMATION_REQUIREMENTS.md` (2.5D Canvas 2D presentation, Normal/Fast/Skip).

## Read order

1. `COPILOT_BUILD_SPEC_HE.md`: product, game rules, architecture, security and acceptance criteria.
2. `AGENTS.md`: rules, commands and checks for every contributor and agent.
3. `LICENSE_AND_APPROVALS.md`: mandatory approval gate and the dependency inventory.
4. `TASKS.md`: phased backlog.
5. `docs/DECISIONS_AND_ASSUMPTIONS.md`: decided, configurable and deferred items.
6. `docs/IMPLEMENTATION_PLAN.md`, `docs/architecture.md`, `docs/VISUAL_ARCHITECTURE.md`, `docs/UI_STYLE_GUIDE.md`, `docs/game-rules.md`, `docs/threat-model.md`, `docs/adr/`.

## Project tracking

- Repository: `github.com/Almogsb/DominoRush` (private), default branch `main`.
- Current snapshot: `STATUS.md`. Staged plan and milestone/issue map: `docs/ROADMAP.md`. Workflow, labels and verification: `docs/PROJECT_TRACKING.md`.
- `TASKS.md` is the historical execution record; the roadmap is the forward-looking plan. Remaining work is approval-gated (Phase 6) or out of scope by the product owner.

## Prerequisites

- .NET SDK **10.0.403**, pinned by `global.json` with `rollForward: disable`. The build is reproducible on that exact SDK; other SDKs need a temporary override or a `global.json` update.
- Windows PowerShell 5.1 and Microsoft Edge. The spec runner starts the installed Edge headless for the browser presentation specs (VIS-03); set `DOMINORUSH_EDGE` if `msedge.exe` is not in the default location.
- Network access is optional. With the pinned SDK and no package references the build restores nothing; `scripts\offline-env.ps1` can black-hole HTTP(S) for a fully offline run.

## Commands (from the repository root)

```powershell
# Full verification: dependency inventory, clean restore/build, spec runner, URL/CDN/font scan
powershell -ExecutionPolicy Bypass -File scripts\offline-check.ps1

# Run the local prototype on localhost only, then open http://localhost:5080/
# (visual lab with every stone preset and effect: http://localhost:5080/lab.html)
# Shortcut: double-click run-server.cmd in the repository root.
powershell -ExecutionPolicy Bypass -File scripts\run-server.ps1 [-Port 5080] [-DevAdmin]

# Run the DEV SANDBOX instead (development only, see below): http://localhost:5081/dev/
# Shortcut: double-click run-dev-server.cmd in the repository root.
powershell -ExecutionPolicy Bypass -File scripts\run-server.ps1 -Dev [-Port 5081]

# Optional: single-host SQLite store instead of the per-player file layout (default is file)
dotnet src\DominoRush.Server\bin\Release\net10.0\DominoRush.Server.dll --port 5080 --store sqlite --database data\dominorush.db
# Optional shared store: PostgreSQL (Npgsql); migration from the file data directory
dotnet src\DominoRush.Server\bin\Release\net10.0\DominoRush.Server.dll --port 5080 --store postgres --database "Host=...;Username=...;Database=..."
powershell -ExecutionPolicy Bypass -File scripts\migrate-data-to-store.ps1 -Store postgres -Database "Host=...;Username=...;Database=..."

# Specs only (after a build); --filter runs one group, for example TOP, CMB, SCN, VIS or DEV
. .\scripts\offline-env.ps1
dotnet build DominoRush.slnx -c Release --disable-build-servers
dotnet tests\DominoRush.SpecRunner\bin\Release\net10.0\DominoRush.SpecRunner.dll [--filter TOP]
```

Always dot-source `scripts\offline-env.ps1` before running `dotnet` by hand. It turns off telemetry, first-run and workload-update checks, and points HTTP(S) proxies at a black hole.

## Live testing in every stage

Double-click `start-all.cmd` (or run `scripts\start-local.ps1`) to build and start all three local modes at once, and `stop-all.cmd` to stop them. `status-all.cmd` shows whether each one is up, its version and its config. The start script waits for each health endpoint and keeps the servers running after it exits.

| Mode | URL | Build and data | What it is |
|---|---|---|---|
| production | `http://localhost:5080/` | Release, `data\` | The real game and the real local player |
| dev | `http://localhost:5081/` | Debug, `data\dev\` | Dev sandbox; panel at `http://localhost:5081/dev/` |
| pilot | `http://localhost:5082/` | Pilot, `data\pilot\` | Local multi-player: every tab sets a **Player** name; each name is its own player. The pilot forces the line core, so every name plays the current game |

Useful options: `start-local.ps1 -NoBuild` skips the builds and `-Open` opens the tabs. The individual launchers still work: `run-server.cmd`, `run-dev-server.cmd` and `run-pilot-server.cmd`. Logs and PID state are in `.local-servers\` (gitignored).

The launchers use `scripts\find-dotnet.ps1` to find the SDK pinned by `global.json` (10.0.403). If it is installed in a nonstandard place, set `DOMINORUSH_DOTNET` to its `dotnet.exe`. This is why the launchers kept failing when the machine only had a different SDK on `PATH`.

Only `pilot` is a local multi-player mode. `--auth oidc` signs in server-side through `/auth/login` and an HttpOnly session cookie (the browser never holds a token); `--auth jwt` is the tooling/service Bearer mode. `--host-mode InternalShared` needs TLS, an allowed host name and a network interface (see `docs/internal-shared.md`); those are deployment modes, not localhost tabs.

Runtime data lives in `data\`, which is gitignored and holds the player state, topple runs, the config snapshots that started sequences play with, and the local random key. Delete the folder to start over. `data\secrets\rng.key` is a `DRKEY2` DPAPI envelope; a legacy plain key is encrypted once on the next start.

The active game config is `config/game-config.v18.json` (the line core with the growing bet ladder and tuned stone effects); `v1` to `v17` stay installed for sequences and replays that started with them. A config version that sequences were built with is frozen: editing it in place makes the server refuse to start with an explanation. Ship new values as a new file and version (for example `game-config.v16.json`; see ADR-0006).

## Dev sandbox (development only)

Start it with `run-dev-server.cmd`, then open:

- `http://localhost:5081/dev/`, the dev panel:
  - the exact chance of every stone and of every possible result of one PLACE (including each Mystery outcome);
  - expected rewards per PLACE, per full turn wallet, per hour and per day;
  - per sequence length: average rewards, the chance of at least one stone of each type, the regeneration time, and the TOPPLE length on screen in Normal and Fast (measured with the game's own cue builder and visual theme);
  - combos and chain reactions: how often each combo pays per sequence length, and what combos and Fire, Lightning and Chain add per TOPPLE (sampled with the real rules, fixed seed);
  - an editor for every parameter: time per turn (minutes and seconds), starting turns and capacity, stone weights, unlock levels and rewards, Mystery outcome weights and ranges, combo tiers, rewards and priorities, Fire, Lightning and Chain rules (radius, targets, strength, eligible stones), reward value weights (what a Wild maximizes), sequence limits, safety caps and the TOPPLE pacing including the combo and reaction delays. The odds update while you type; invalid values are flagged with the same validation the game uses;
  - a seeded simulation that builds and topples sequences in memory with the real PLACE draw and TOPPLE resolver, with per-combo, Wild and per-reaction statistics (firings, depths, cap hits);
  - dev player shortcuts: refill turns, grant N turns, place N stones (each costs a turn and is drawn exactly like a click), restart the dev player.
- `http://localhost:5081/`, the game playing with the dev values, with a DEV strip (refill turns, a custom Amount with **Add turns** and **Place N**, and the +10/+50 presets).

How it stays separate from the real game:

- It plays with `config/dev/game-config.dev.json` (`"configVersion": "dev"`; a copy of the production config until you change it; recreated from production if deleted) and keeps its player in `data/dev/`. After a structural change such as a new core, run `scripts\sync-dev-config.ps1` to rebuild the dev copy from the active production config; the panel still keeps your value edits. The normal server never loads that file, and the sandbox never touches `config/game-config.v*.json` or the real player in `data/`.
- **Apply** validates the draft, saves the file (the previous one is kept as `.bak`) and restarts the dev player in the same locked step, so new turn rules take effect at once and no sequence mixes old and new values. A hand edit of the file while the server is stopped has the same effect at the next start; a restart without a change keeps the dev player.
- `/dev/` and `/api/v1/dev/*` exist only with `--dev`; a normal server answers 404 and its game page hides the DEV strip. Dev shortcuts are revision checked, so a double click can never apply twice.
- It listens on port 5081 and builds in Debug, so it can run next to a normal server.
- To make tuned values real, copy the file to the next free version, for example `config/game-config.v16.json` with `"configVersion": "v16"`: a balance change is a new config version, and released versions are never edited in place.

Browser-side animation timing (camera reveal, Mystery suspense, finale) lives in `src/DominoRush.Server/wwwroot/visual/theme.default.json`; the dev panel shows its values and `/lab.html` previews every effect.

## Audit ledger (Phase 5)

Every committed mutation (player creation, PLACE, TOPPLE, capacity upgrade, loadout change, dev sandbox tools) appends one line to `data\players\{playerId}\audit.jsonl`, after the commit it describes: sequence number, kind (`Create`, `Place`, `Topple`, `Upgrade`, `Loadout`, `Other`), time from the server clock, the idempotency key of the intent, the balances before and after (wallet, turns, Charge, progression counters, Legacy ranks and the Freeze bank), the active sequence and the newest run with its outcome hash. Each line ends with the SHA-256 of its own bytes and names the previous line's hash, so edits, removals and reordering are detected.

- Verify it on a server started with `-DevAdmin` (or the dev sandbox): `GET http://localhost:5080/api/v1/admin/audit/verify`. The report says whether the ledger is intact (no edited, removed or reordered records; PLACE never changed the wallet; every TOPPLE changed it by exactly its run's ledger and spent no turns; the newest record matches the committed state) and complete (no revision gaps).
- A crash between a commit and its audit line, or an audit file that cannot be written, never fails the mutation; the verifier reports the missing revision as a gap. A torn last line is reported and the next line chains past it; the server always starts.
- Saves from before Phase 5 report one `BeforeFirstRecord` gap: the ledger starts with their first commit after the update.

## Backup and restore (Phase 5)

```powershell
# Copy data\ to backups\{yyyyMMdd-HHmmss}\ with a SHA-256 manifest (backup-manifest.json). Safe while a server runs.
powershell -ExecutionPolicy Bypass -File scripts\backup-data.ps1 [-DataDirectory data] [-BackupRoot backups]

# Restore one backup. Stop the server first: the script refuses while a server holds data\.server.lock.
powershell -ExecutionPolicy Bypass -File scripts\restore-data.ps1 -Backup backups\20261208-101500 [-DataDirectory data]
```

- The backup copies the player pointer, the audit logs and the player states first, then the topple runs, config snapshots and the random key, listing each group only when its turn comes. Runs and snapshots are written before the state that references them (ADR-0002, ADR-0006), so every run and snapshot a copied state needs is in the backup, even during play. `.server.lock` and unfinished `*.tmp` files are skipped.
- The restore checks every file against the manifest (missing, changed or extra files, paths outside the backup) and changes nothing if one fails. It copies the backup to a staging directory next to `data\`, verifies it again, renames the current `data\` to `data.before-restore-{timestamp}\` and puts the staging directory in its place.
- Backups contain the encrypted random key and every player file: keep them like `data\` (they are gitignored). Restore the key with the same Windows user/machine, or follow the rotation runbook.
- If only `local-player.json` is lost or damaged, no restore is needed: the server adopts the only stored player at its next start (with several players it refuses to start and asks for the file or a restore).

## Local playtest report (Phase 5)

```powershell
# Markdown report of the newest saved TOPPLE runs (default 100) in data\reports\playtest-{timestamp}.md
powershell -ExecutionPolicy Bypass -File scripts\playtest-report.ps1 [-Newest 100] [-DataDirectory data] [-OutputDirectory data\reports]
```

It reads `data\players\*\runs\*.json` (newest by file time, orphan runs from interrupted commits skipped) and reports: cycles, stones placed and qualifying TOPPLEs; stones per TOPPLE (min, median, mean, max and the buckets 1-4, 5-9, 10-24, 25-49, 50-99, 100+); rewards per TOPPLE by reward type; where rewards come from, grouped by ledger `sourceType` (`Stone`, `Mystery`, `Combo` and any later source such as `Reaction`), with the Combo and Mystery shares; safety limits reached; time from the first PLACE to the TOPPLE and time between TOPPLEs; ability events by depth and combos achieved. Unknown run fields are ignored and missing ones skipped, so runs of later phases still report. Use `-DataDirectory data\dev` for the dev sandbox. Everything stays on the machine.

## Progression and the incentive simulation (Phase 4)

`config/game-config.v15.json` is the active config: Domino Rush 2.0 plays the one-button endless line, with the five-zone tower, Stoke, Blueprints and the attack side game (ADR-0041 to ADR-0043). The v14 sequence core and its progression stay installed for runs that started on them (v7 removed the turn-capacity ceiling; v8 adds live event windows; v9 adds a disabled Splitter MVP; v10 raises the per-run safety bound to 10,000 stones; v11 adds the Merge Island side-game event; v12 and v13 add the Stoke bar and Blueprints; v14 makes one spark produce one item): Topple Charge, levels with stone unlocks, capacity upgrades bought with Charge, the Perfect Topple target, Legacy items with a three-slot loadout, the Freeze, Magnet and Legacy stones and the capped Topple Multiplier (rules and values: `docs/game-rules.md`, ADR-0008 to ADR-0010, ADR-0031). Bonus turns may exceed capacity; free regeneration resumes only below it (ADR-0033). Only a TOPPLE of at least 5 stones progresses. A qualifying TOPPLE feeds the active side-game wallet; the merge board pays Domino turns (ADR-0038, `docs/SIDE_GAMES_AND_EVENTS.md`). The game page shows Charge and the level in the HUD and a progression panel with the upgrade button, the Perfect target, the Freeze bank and the Legacy loadout, which can change only while the sequence is empty. A Side games tab appears while an event is running.

```powershell
# Incentive simulation of spec 13.6 (TOPPLE habits per 100 stones) with the real rules; writes docs\economy-report.md.
# 100,000 cycles per strategy by default (several minutes); exit code 0 only when the acceptance criteria hold.
powershell -ExecutionPolicy Bypass -File scripts\incentive-simulation.ps1 [-Cycles 100000] [-Seed 1] [-Level 1] [-NoBuild]
```

The dev sandbox panel adds editors for every progression value, the draw per level, the simulation at a chosen level, the incentive simulation (up to 5,000 cycles) and dev shortcuts (grant Charge, set the level, give a Legacy item, draw a new Perfect target).

## Deployment package, install and rollback (Phase 6)

Release mechanics for the internal pilot, on this machine or a later host, with the approved SDK and Windows PowerShell only. Runbook, data rule and troubleshooting: [docs/deployment.md](docs/deployment.md); decision record: ADR-0012.

```powershell
# Package: offline dotnet publish (never bin\Release or bin\Debug) -> releases\DominoRush-<version>\ and .zip with release-manifest.json
# (SHA-256 of every file). The version comes from <Version> in Directory.Build.props unless -Version is given.
powershell -ExecutionPolicy Bypass -File scripts\package-release.ps1 [-Version 1.2.0] [-Output releases]

# First install or upgrade: verify, unpack to <DeployRoot>\versions\<version>, stop the verified server, back up data,
# switch current.json, start in the background, health-check; a failed health check rolls back automatically.
powershell -ExecutionPolicy Bypass -File scripts\install-release.ps1 -Package releases\DominoRush-1.2.0.zip -DeployRoot D:\DominoRush [-Port 5080] [-DataDirectory D:\DominoRush\data] [-ExpectedManifestSha256 <sha256>]

# Back to the version before the last install; -RestoreData also restores the pre-upgrade backup
# (required when the newer version migrated the player files; the output says so).
powershell -ExecutionPolicy Bypass -File scripts\rollback-release.ps1 -DeployRoot D:\DominoRush [-RestoreData]

# Start or stop the current version (idempotent; only a verified server of this deployment is ever stopped)
powershell -ExecutionPolicy Bypass -File scripts\start-release.ps1 -DeployRoot D:\DominoRush
powershell -ExecutionPolicy Bypass -File scripts\stop-release.ps1 -DeployRoot D:\DominoRush

# Health of a running server: status, version, active config version, start time (no player data)
Invoke-RestMethod http://localhost:5080/api/v1/health
```

- The deployment root holds `versions\`, `current.json` (current and previous version, pre-upgrade backup, history), the PID file `server.pid.json`, `backups\pre-<version>-<timestamp>\`, `logs\` and, by default, `data\`.
- The server runs in the background in the session of the user who started it. Running it as a Windows service needs an approval (`Microsoft.Extensions.Hosting.WindowsServices` is `PENDING`); a scheduled task or an `sc.exe` registration needs one too.

## Database readiness (Phase 6)

The game supports three stores: the file layout (default), SQLite (`--store sqlite`) and PostgreSQL (`--store postgres`, ADR-0023). The relational layout is `docs/db/postgresql-schema.sql`; the shared pilot uses PostgreSQL, and the one-way migration is `scripts\migrate-data-to-store.ps1`. The managed service, credentials and hosting remain deployment inputs, not code gaps.

## Global deployment

The public-launch plan, sizing for 10,000 concurrent players and the Supabase/host/domain steps are in [docs/global-launch.md](docs/global-launch.md). The container reads `DOMINORUSH_*` environment settings (HOST-05), takes the random key from `DOMINORUSH_RNG_KEY`, and runs behind the Caddy template in `deploy/Caddyfile`; start from `.env.example` and `docker-compose.prod.yml`. This is configuration only: no external service, domain or credential is committed.

## Shared pilot: identity and host modes (Phase 6)

Three launchers in the repository root, all on this machine only (loopback):

| Launcher | What | Address |
|---|---|---|
| `run-server.cmd` | The real game, one local player (`--auth local`, data in `data\`) | `http://localhost:5080/` |
| `run-dev-server.cmd` | The dev sandbox (development only, data in `data\dev\`) | `http://localhost:5081/` |
| `run-pilot-server.cmd` | Local multi-player pilot (`--auth dev-users`, the real config, data in `data\pilot\`): open several tabs and give each a different name in the **Player** field | `http://localhost:5082/` |

- `--auth dev-users` names the player in the `X-Dev-User` header; it proves nothing and works only on loopback. `--auth jwt` checks `Authorization: Bearer` tokens with a built-in validator (RS256 and ES256 keys from a local JWKS file, HS256 from an environment variable). `--auth oidc` performs authorization code + PKCE on the server (`/auth/login`, `/auth/callback`), validates the id token and its nonce, and keeps only an opaque HttpOnly session cookie plus a CSRF cookie; no access or refresh token is stored in the browser (ADR-0035).
- The server finds the player of each request from its identity; the client never sends a player id.
- `--host-mode InternalShared` serves other machines: it requires `jwt`, `--listen`, `--allowed-hosts` and a certificate or a trusted gateway, adds HSTS and per-identity rate limiting, and refuses the dev tools. Invalid options stop the start with exit code 2.
- The real identity tenant/consent (for example Microsoft Entra ID or Supabase Auth), the internal-CA certificate, the DNS name and the network host remain external inputs. No client secret is stored in the repository.

How to run every mode, all options, rate limits and what an operator provides: [docs/internal-shared.md](docs/internal-shared.md); decision record: ADR-0013.

## Layout

```text
config/                  game-config.v1.json to v14.json (v14 active) + game-config.schema.json
config/dev/              game-config.dev.json: dev sandbox values (never loaded by the normal server)
config/seasons/          monthly season definitions (November 2026 to February 2027)
src/DominoRush.Domain/          pure rules (no I/O, clock or random globals)
src/DominoRush.Application/     use cases, idempotency, API contracts
src/DominoRush.Infrastructure/  files, clock, HMAC random streams, config loading
src/DominoRush.Server/          loopback HTTP API + wwwroot single-screen UI
  wwwroot/js/presentation/      animation event system, director, scene, camera, effects (pure)
  wwwroot/js/render/            rendering adapters (Canvas 2D, Web Audio) behind contract.js
  wwwroot/js/ui/                UI components: placed-stones panel below the track view
  wwwroot/js/shared/            projection, math, color, visual vocabulary
  wwwroot/visual/               visual theme: presets per visualToken, effects, camera, quality tiers
  wwwroot/lab.html              visual lab (presentation preview only, no API calls)
  wwwroot/dev/                  dev sandbox panel (served only with --dev)
tests/DominoRush.SpecRunner/    dependency-free spec runner (IDs map to docs/IMPLEMENTATION_PLAN.md)
tests/scenarios/                data-driven HTTP scenarios (restart, retry, double click) and the Phase 2 combo matrix
tests/fixtures/                 a save written by the Phase 1 build (compatibility spec SNAP-03)
tests/web/                      browser presentation specs, run in the approved Edge by VIS-03
scripts/                        offline-env, offline-check, approval-inventory, scan-urls, run-server (-Dev)
run-server.cmd, run-dev-server.cmd, run-pilot-server.cmd   double-click launchers: normal game / dev sandbox / local multi-player pilot
scripts/*-release.ps1, release-*.ps1  package, install, rollback, start and stop releases (Phase 6, docs/deployment.md)
releases/                       release packages and their build output (gitignored, excluded from the scans)
```

## API (`/api/v1`)

| Method | Path | Notes |
|---|---|---|
| GET | `/bootstrap` | State, server time, regenerated turns, preview, last run, feature flags |
| POST | `/place` | `Idempotency-Key` header; body `{ "expectedRevision": n }` |
| POST | `/topple` | `Idempotency-Key` header; body `{ "expectedRevision": n, "sequenceId": "...", "animationMode": "Normal" \| "Fast" \| "Skip" }` |
| GET | `/topples/{runId}` | Saved replay; no new randomness |
| POST | `/admin/config/validate` | Only with `-DevAdmin` or `-Dev`; empty body validates installed configs |
| GET | `/dev/state` | Dev sandbox only: running dev config, production reference, odds analysis, dev player |
| POST | `/dev/analyze`, `/dev/simulate` | Dev sandbox only, read-only: `{ "config" }` (+ `topples`, `stonesPerTopple`, `seed`) |
| PUT | `/dev/config` | Dev sandbox only: `{ "expectedRevision", "config" }`; validates, saves and restarts the dev player |
| POST | `/dev/player/refill`, `/dev/player/grant-turns`, `/dev/player/place-many`, `/dev/player/reset` | Dev sandbox only: `{ "expectedRevision" }` (+ `amount` or `count`); revision checked |
| POST | `/upgrades/capacity` | Phase 4: `Idempotency-Key` header; body `{ "expectedRevision": n }`; spends Charge for one capacity step (`422 NotEnoughCharge`, `422 CapacityAtMaximum`) |
| PUT | `/legacy-loadout` | Phase 4: `Idempotency-Key` header; body `{ "expectedRevision": n, "items": ["GoldenLegacy", ...] }`; only while the sequence is empty (`422 SequenceNotEmpty`), unknown, unowned, duplicate or too many items `400` |
| POST | `/dev/incentive` | Dev sandbox only, read-only: `{ "config", "cycles" (at most 5000), "seed", "level"? }` |
| POST | `/dev/player/grant-charge`, `/dev/player/set-level`, `/dev/player/give-legacy`, `/dev/player/new-perfect-target` | Dev sandbox only: `{ "expectedRevision" }` (+ `amount`, `level` or `itemId`); revision checked, audited as `Other` |
| GET | `/health` | Phase 6, every host mode: `{ "status": "ok", "version", "configVersion", "startedAt" }`; no player data, `no-store`; other methods `405` |

Errors are returned as `{ "error": { "code", "message", "correlationId", "details" } }` with status `400`, `404`, `409`, `415`, `422` or `500`; the shared modes add `401 Unauthenticated`, `403` and `429 RateLimited` (see `docs/internal-shared.md`).

## Scope

The local prototype uses `localhost` and needs no purchased domain, database or hosting. A shared or public deployment is a later, approval-controlled phase.


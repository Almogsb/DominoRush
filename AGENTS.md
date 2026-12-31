# AGENTS.md - Domino Rush

## Project

- Source: `C:\DominoRush\DominoRush_Copilot_Pack` (this repository).
- Git remote: `github.com/Almogsb/DominoRush` (private), default branch `main`.
- Live product plan: `docs/roadmap/roadmap.json` (site `http://localhost:5086/`); `docs/ROADMAP.md` is the historical narrative. Current snapshot: `STATUS.md`. Tracking rules: `docs/PROJECT_TRACKING.md`.
- Historical execution record: `TASKS.md`; architecture and rules: `COPILOT_BUILD_SPEC_HE.md`, `docs/architecture.md`, `docs/game-rules.md`, `docs/adr/`.

## Policy (2026-12-09)

Development is open-world. Public packages, SDKs, services and tools are allowed under their own
licenses. Review a new dependency's license and record it in `THIRD_PARTY_NOTICES.md`. Never commit
secrets, keys, player data, backups or `.env` files.

## Toolchain

- .NET SDK **10.0.403** (pinned by `global.json`, `rollForward: disable`). On this machine it is at
  `C:\Users\almog\.dotnet403`; put it first on `PATH` for ad-hoc commands.
- Windows PowerShell 5.1.
- Microsoft Edge for the browser presentation specs. `DOMINORUSH_EDGE` can override the path.

```powershell
$env:PATH = 'C:\Users\almog\.dotnet403;' + $env:PATH
. .\scripts\offline-env.ps1
dotnet build DominoRush.slnx -c Release --disable-build-servers
dotnet tests\DominoRush.SpecRunner\bin\Release\net10.0\DominoRush.SpecRunner.dll
```

Full verification (also what CI runs):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\offline-check.ps1
```

Expected: dependency inventory 4/4 and 5/5, 352/352 specs, URL scan 0 violations.

The database specs `REPO-11`, `DBR-03` and `REPO-13` skip unless `DOMINORUSH_POSTGRES` names a
throwaway test database (for example `Host=127.0.0.1;Port=55432;Username=postgres;Database=dominorush_test`);
they drop and recreate the `players`, `topple_runs` and `meta` tables. `LOAD-01` runs on the file
store by default and on PostgreSQL when the same variable is set (it resets those tables first).
`powershell -ExecutionPolicy Bypass -File scripts\check-postgres.ps1` starts an embedded PostgreSQL 16
on a free loopback port, runs those specs against it and deletes the cluster; CI uses that path.

## Live testing

```powershell
.\start-all.cmd          # builds and starts production 5080, dev 5081 and pilot 5082
.\status-all.cmd         # health, version and config of each mode
.\stop-all.cmd           # stops them (also pauses the watchdog)
.\dev-servers.cmd        # live status, writes progress\env-status.json for the dashboard badges
.\dev-servers.cmd watch  # keep all three up and auto-restart one that stops
.\dev-servers.cmd pause  # before a manual rebuild or full verification; resume to re-enable
```

- production: `http://localhost:5080/` (Release, `data\`)
- dev: `http://localhost:5081/`, panel `http://localhost:5081/dev/` (Debug, `data\dev\`); its config is a forked copy of the active production config and the launchers force the line core, so sequence stones left by the dev shortcuts never pin the sandbox back to the legacy game. After a structural change (a new core), run `scripts\sync-dev-config.ps1` to rebuild it from production.
- pilot: `http://localhost:5082/` (Pilot, `data\pilot\`); each tab sets a **Player** name, each name is a separate player. The launchers set `DOMINORUSH_CORE=line` for the pilot only, so a name whose old test sequence still holds stones also plays the current line; production keeps such a player on the sequence core until it is consumed.
- The launchers find the pinned SDK with `scripts\find-dotnet.ps1`; set `DOMINORUSH_DOTNET` if it is elsewhere.
- Logs and PID state: `.local-servers\` (gitignored).
- The watchdog never rebuilds: a missing build is reported as unavailable (run `start-all.cmd`). `start-local`/`stop-local` create and release the pause marker so a build or an intentional stop is never undone by a restart race. A pause is a 5-minute lease; after that the watchdog resumes, or run `dev-servers.cmd start` to resume immediately.
- The dashboard polls `progress\env-status.json` every 15 seconds and shows each environment as up, down, unhealthy, conflicted, or unavailable with its version and config.

## Rules

- Server is authoritative; the browser sends intents only.
- `PLACE` costs one turn and persists one stone; `TOPPLE` is free and commits once.
- Every mutation is idempotent, revision checked and audited.
- Animation modes never change outcomes.
- Economy values live in versioned config; a released config version is frozen.
- A balance or feature change ships as a new `config/game-config.vN.json`.
- Map work to an issue and a spec before coding. Update `STATUS.md` when the state changes.
- **Live roadmap:** after every task, update `docs/roadmap/roadmap.json` (status, evidence, `updatedAt`) and run `scripts\roadmap-sync.ps1 -Update`. The site at `http://localhost:5086/` and `docs/ROADMAP.generated.md` are generated; never hand-edit them. `offline-check` fails on roadmap drift.

## Git delivery (standing task for every task)

Every task finishes with a **Git delivery** step, and every task description/plan must include it:

1. Run the relevant verification for the change (`scripts\offline-check.ps1`, `scripts\g0-unity-verify.ps1`, or the targeted specs) before committing.
2. Group the work into logical commits (one feature/fix/doc change per commit) with Conventional Commit messages: `type(scope): short summary` (<= 72 chars), then a body that explains what changed, why, and the verification evidence. Types: `feat`, `fix`, `docs`, `test`, `refactor`, `chore`, `ci`, `build`, `perf`, `style`, `revert`.
3. Stage only intended files. Never commit `data\`, `keys\`, `.env`, `backups\`, `.local-servers\`, `bin\`, `obj\`, `Library\`, `Builds\`, `node_modules\` or other runtime/secret/generated state.
4. Push to the delivery remote with `powershell -ExecutionPolicy Bypass -File scripts\git-ship.ps1 -Message "<type(scope): summary>" [-Paths <files>]` (or `git push origin HEAD` on `main`). Never force-push or rewrite published history. The delivery remote is `origin`; if a separate GitLab remote is configured (`git remote add gitlab ...`), push there too.
5. If nothing changed, say so instead of making an empty commit.

Git on this machine: `C:\Program Files\Git\cmd\git.exe` (not always on `PATH`; the script finds it).








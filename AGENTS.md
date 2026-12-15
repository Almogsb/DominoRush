# AGENTS.md - Domino Rush

## Project

- Source: `C:\DominoRush\DominoRush_Copilot_Pack` (this repository).
- Git remote: `github.com/Almogsb/DominoRush` (private), default branch `main`.
- Product plan: `docs/ROADMAP.md`. Current snapshot: `STATUS.md`. Tracking rules: `docs/PROJECT_TRACKING.md`.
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

Expected: dependency inventory 4/4 and 5/5, 258/258 specs, URL scan 0 violations.

The database specs `REPO-11`, `DBR-03` and `REPO-13` skip unless `DOMINORUSH_POSTGRES` names a
throwaway test database (for example `Host=127.0.0.1;Port=55432;Username=postgres;Database=dominorush_test`);
they drop and recreate the `players`, `topple_runs` and `meta` tables. `LOAD-01` runs on the file
store by default and on PostgreSQL when the same variable is set (it resets those tables first).

## Live testing

```powershell
.\start-all.cmd          # builds and starts production 5080, dev 5081 and pilot 5082
.\status-all.cmd         # health, version and config of each mode
.\stop-all.cmd           # stops them
```

- production: `http://localhost:5080/` (Release, `data\`)
- dev: `http://localhost:5081/`, panel `http://localhost:5081/dev/` (Debug, `data\dev\`)
- pilot: `http://localhost:5082/` (Pilot, `data\pilot\`); each tab sets a **Player** name, each name is a separate player.
- The launchers find the pinned SDK with `scripts\find-dotnet.ps1`; set `DOMINORUSH_DOTNET` if it is elsewhere.
- Logs and PID state: `.local-servers\` (gitignored).

## Rules

- Server is authoritative; the browser sends intents only.
- `PLACE` costs one turn and persists one stone; `TOPPLE` is free and commits once.
- Every mutation is idempotent, revision checked and audited.
- Animation modes never change outcomes.
- Economy values live in versioned config; a released config version is frozen.
- A balance or feature change ships as a new `config/game-config.vN.json`.
- Map work to an issue and a spec before coding. Update `STATUS.md` when the state changes.








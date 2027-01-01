# AGENTS.md - Domino Rush

Instructions for every coding agent and contributor. Run commands from the repository root in Windows PowerShell 5.1.

## What is in here

| Part | Where | What it is |
|---|---|---|
| Unity game | `unity/DominoRushTumble/` | **Tumble Kingdoms**, Unity 6000.3.31f1. Runs offline on the device; no server |
| Server | `src/` | .NET 10 game server: `Domain` (pure rules), `Application` (use cases), `Infrastructure` (file, SQLite, PostgreSQL), `Server` (HTTP, sign-in) |
| Web client | `src/DominoRush.Server/wwwroot/` | Plain JavaScript modules, no build step |
| Specs | `tests/`, `unity/tests/` | Server and browser specs; headless tests of the Unity rules |
| Config | `config/` | Versioned economy. `config/g0/` belongs to the Unity game |

The Unity game and the web game share a name, not code. Check which one a request is about before editing.

Where to read more: rules `docs/game-rules.md`, structure `docs/architecture.md`, decisions `docs/adr/`,
Unity `unity/README.md`, API `contracts/`, current state `STATUS.md`. `docs/ROADMAP.md`, `TASKS.md` and
`COPILOT_BUILD_SPEC_HE.md` are history; where they disagree with the code or this file, they are out of date.

## Set up a shell

The build needs exactly .NET SDK 10.0.403 (`global.json`). `find-dotnet.ps1` finds it, usually in
`%USERPROFILE%\.dotnet403`; set `DOMINORUSH_DOTNET` if it is somewhere else.

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force   # this shell only; Windows blocks scripts by default
$env:PATH = (Split-Path (& .\scripts\find-dotnet.ps1)) + ';' + $env:PATH
. .\scripts\offline-env.ps1
```

`offline-env.ps1` blocks network access for that shell. Use a new shell for `npm`, `git push` or a first restore.
Browser specs use Microsoft Edge; `DOMINORUSH_EDGE` overrides its path.

## Check your change

Run the row that matches what you touched, then the full check before a pull request. Outside a prepared shell, start
a script with `powershell -ExecutionPolicy Bypass -File <script>`.

| Changed | Run |
|---|---|
| Server or rules | `dotnet build DominoRush.slnx -c Release --disable-build-servers`, then `dotnet tests\DominoRush.SpecRunner\bin\Release\net10.0\DominoRush.SpecRunner.dll --filter TOP` (any spec id prefix) |
| Web client | `npm ci --prefix tools\web` once, `scripts\check-web.ps1`, specs `--filter VIS` and `--filter PWA`; `scripts\check-a11y.ps1` for UI, `scripts\check-offline.ps1` for `sw.js` |
| Database stores | `scripts\check-postgres.ps1` (starts and deletes its own PostgreSQL) |
| API routes | `scripts\check-api-contract.ps1` |
| Unity | `scripts\g0-unity-verify.ps1`; add `-EditorTests` for EditMode and PlayMode |
| Anything | `powershell -ExecutionPolicy Bypass -File scripts\offline-check.ps1` |

Expected from the full check: every stage passes, 352/352 specs, 0 URL violations.

- `REPO-11`, `DBR-03` and `REPO-13` only record "skipped" without a database, so a green run does not cover
  PostgreSQL. `check-postgres.ps1` does. Never point `DOMINORUSH_POSTGRES` at a database you want to keep: the
  specs drop its tables.
- Adding or removing a spec changes generated counts: run `scripts\generate-doc-facts.ps1`, then fix the counts it reports.
- CI (`.github/workflows/verify.yml`) does not build the Unity game or run its editor tests. Do that locally.
- A bug fix starts with a test that fails for the reported reason.

## Unity

- Keep the game silent in every automated launch. `-shotPath` runs mute themselves; mute any other launch first.
- A build rewrites files in `Assets/Settings` and `ProjectSettings`. Revert them unless the change is intended.
- Judge colours from `-shotPath` captures, plain or in 4K with `-shotWidth 2160 -shotHeight 3840`; both look the same.
- Move and delete assets together with their `.meta` file.
- Assets are also loaded by name at run time (`Resources.Load`, names built in code). A missing one fails only
  while playing, so a text search alone does not prove that an asset is unused.
- `Assets/Resources/tumble-config.v3.json` is the copy the game loads. It must stay identical to `config/g0/`
  and to the `StreamingAssets` copy; tests compare them.

## Run it locally

```powershell
.\start-all.cmd      # build and start production 5080, dev 5081, pilot 5082
.\status-all.cmd     # health, version and config of each
.\stop-all.cmd       # stop them and pause the watchdog
.\dev-servers.cmd    # status; "watch" restarts a stopped server, "pause" and "resume" control that
& ".\Play Domino Rush.cmd"
```

| Mode | Address | Data |
|---|---|---|
| production | `http://localhost:5080/` | `data\` |
| dev, with panel at `/dev/` | `http://localhost:5081/` | `data\dev\` |
| pilot, several named players | `http://localhost:5082/` | `data\pilot\` |

Pause the watchdog before a manual rebuild: running servers lock their DLLs. After a structural config change run
`scripts\sync-dev-config.ps1`. Logs are in `.local-servers\`.

## Rules that must hold

Server and web:

- The server decides every result. The browser sends intents only.
- `PLACE` costs one turn and saves one stone. `TOPPLE` is free and commits once.
- Every change to player state is idempotent, revision checked and audited. A retry resends the same key and body
  (`api.submitWithRetry` in `js/api.js`; screens use the `api` they are given and never import it).
- Animation modes never change a result.
- `Domain` has no I/O, clock or unseeded randomness.
- `js/presentation`, `js/render` and `js/shared` only draw committed results: no network or storage.
- A client error never shows a stack trace.

Both games:

- Economy values live in versioned config, never in code. A released version is frozen: ship a balance change as a
  new `config/game-config.vN.json` or `config/g0/tumble-config.vN.json`.
- Old saves must keep loading. Never replace a save that could not be read.
- A change to game behaviour or balance needs the owner's decision first.
- Record every new package, asset or service, with its licence, in `THIRD_PARTY_NOTICES.md`.
- Never commit secrets, keys, player data, backups or `.env` files. Screenshots and logs go in `artifacts\`, which is ignored.

Style: English names in code and UI; comments give reasons, not syntax. Web UI follows `docs/UI_STYLE_GUIDE.md`,
Unity UI follows `docs/g0/ui-ux-design-system.md`.

## Working next to other sessions

Several agents often work here at the same time.

- Look at `git status` and `git log -3` before you start and again before you commit.
- Do larger work on a branch in its own git worktree.
- Stage files by name. Never revert, stash or commit changes you did not make.
- `data\`, `Builds\` and the servers on 5080-5082 are shared. Test with your own ports and folders.

## Deliver

1. Run the checks above and read their output. Say what you did not run.
2. After a task, update `docs/roadmap/roadmap.json` (status, evidence, `updatedAt`) and run
   `scripts\roadmap-sync.ps1 -Update`. Update `STATUS.md` when the state changed. Never edit
   `docs/ROADMAP.generated.md` or `docs/parallel/generated/` by hand; the full check fails on drift.
   The dashboard folder is `C:\DominoRush\progress`, or `DOMINORUSH_PROGRESS`; in a worktree set that variable to a
   temporary folder, so the shared dashboard keeps showing `main`.
3. Commit one logical change at a time: `type(scope): summary`, at most 72 characters, then what changed, why, and
   the evidence. Types: `feat`, `fix`, `docs`, `test`, `refactor`, `chore`, `ci`, `build`, `perf`, `style`, `revert`.
4. Push `main` with
   `powershell -ExecutionPolicy Bypass -File scripts\git-ship.ps1 -Message "<summary>" -Paths <file>,<file>`,
   or push your branch and open a pull request against `main` on `github.com/Almogsb/DominoRush`.
   Never force-push or rewrite published history.
5. If nothing changed, say so instead of making an empty commit.

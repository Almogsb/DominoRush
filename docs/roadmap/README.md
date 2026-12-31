# Live roadmap

`roadmap.json` is the **single source of truth** for the Domino Rush launch plan. The live page at
`http://localhost:5086/` and `docs/ROADMAP.generated.md` are generated from it by
`scripts/roadmap-sync.ps1`.

## Files

| File | Role |
|---|---|
| `roadmap.json` | Canonical phases, tasks, findings, decisions, gates, plans, blockers and log. |
| `roadmap.schema.json` | Shape contract. |
| `scripts/roadmap-sync.ps1` | Validate and project: `-ValidateOnly`, `-Update`, `-Check`. |
| `scripts/roadmap-watch.ps1` | Watches the roadmap/facts/state and re-projects on change. |
| `progress/index.html`, `progress.js`, `progress.css` | The command center (outside git). |
| `progress/status.json` | Generated site payload (outside git). |

## Update protocol

After every task:

1. Edit `roadmap.json`:
   - set the task `status` (`todo`, `active`, `done`, `blocked`, `cancelled`);
   - add **evidence** for `done` (path, command, spec, screenshot, hash);
   - set `blockedBy` for `blocked`;
   - update `updatedAt`.
2. Run `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\roadmap-sync.ps1 -Update`.
3. `offline-check` runs `-Check`; drift fails the build.

The `progress` folder is `C:\DominoRush\progress`, or the folder in the environment variable
`DOMINORUSH_PROGRESS`. If it does not exist, `-Update` writes only the generated markdown.

Never hand-edit `progress\status.json`, `docs\ROADMAP.generated.md` or the `roadmap` block of the
dashboard. If the site is stale, run `-Update`; if the source is wrong, fix `roadmap.json`.

## Rules

- Every plan is listed in `plans` as `active`, `superseded`, `generated`, `reference` or `archived`.
- Every open finding is a task or finding with an owner and a phase.
- A done task without evidence is invalid.
- Counts (specs, browser, config, routes) are generated from `FACTS.md`/the contract; never typed by hand.
- No level-of-effort dates: phases and gates are evidence-driven.

## Run

```powershell
# site
powershell -NoProfile -ExecutionPolicy Bypass -File C:\DominoRush\progress\serve.ps1
# watcher (optional, while working)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\roadmap-watch.ps1
# validate / project
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\roadmap-sync.ps1 -ValidateOnly
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\roadmap-sync.ps1 -Update
```

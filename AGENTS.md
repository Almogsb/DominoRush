# AGENTS.md - Domino Rush: Tumble Kingdoms

Rules for every contributor and coding agent. Run commands from the repository root in Windows PowerShell.

| Part | Where |
|---|---|
| Unity game (6000.3.31f1) | `unity/DominoRushTumble/` |
| Rule tests and robot players, no Unity needed | `unity/tests/DominoRushTumble.CoreTests/` |
| Balance and puzzles | `config/` |
| Build and check | `scripts/` |
| Documents | `docs/`, start with `docs/HANDOFF.md` |

The former browser game and server are only in the branch `archive/web-game`. Do not bring them back into `main`.

## Check your change

```powershell
powershell -ExecutionPolicy Bypass -File scripts\verify.ps1               # rules and compile check
powershell -ExecutionPolicy Bypass -File scripts\verify.ps1 -EditorTests  # before every pull request
powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -Target Windows
```

The checks need .NET SDK 10.0.403; set `DOMINORUSH_DOTNET` if it is not found. CI runs the rule tests only,
because the editor tests need a Unity licence. A bug fix starts with a test that fails for the reported reason.

## Rules that must hold

- Balance lives in `config/tumble-config.vN.json`, never in code. Once a version is released it is frozen: ship a
  change as a new number. The copies in `Assets/Resources` and `Assets/StreamingAssets` must be identical; tests compare them.
- Old saves must keep loading. Never replace a save that could not be read.
- The result of a push is fixed before the animation. Animation, skipping and accessibility settings never change it.
- Files in `Assets/Features`, `Core/State`, `Core/Config` and `Core/Save` are plain C#: no `UnityEngine`, no clock or
  randomness that is not passed in.
- A change to gameplay or balance needs the owner's decision first.
- Record every new package, asset or service, with its licence, in `THIRD_PARTY_NOTICES.md`.
- Never commit secrets, signing keys or player data.

## Unity

- Keep the game silent in automated launches. `-shotTour`, `-shotPath` and `-robot` mute themselves.
- A build rewrites files in `Assets/Settings` and `ProjectSettings`. Revert them unless the change is intended.
- Move and delete assets together with their `.meta` file.
- Models, icons and sounds are also loaded by name (`Resources.Load`). A missing one fails only while playing.
- Judge colours from plain `-shotPath` pictures at 540x960; `-shotWidth`/`-shotHeight` renders too dark.

## Style

English in code and screens, plain words, no developer terms in player text. Comments give reasons. The screens follow
`docs/DESIGN_SYSTEM.md`: royal blue, golden PUSH, green actions, never a red button.

## Deliver

1. Run the checks and say what you did not run.
2. Update `docs/ROADMAP.md` when a step is done, and the document that describes what you changed.
3. Commit as `type(scope): summary` (at most 72 characters), then what, why and evidence. Stage files by name.
4. Open a pull request against `main` on `github.com/Almogsb/DominoRush`. Never force-push `main`.

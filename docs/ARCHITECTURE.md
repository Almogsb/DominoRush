# Architecture

One Unity project, no server. Rules are plain C# and can be tested without Unity; Unity code only shows them.

```mermaid
flowchart LR
  Config["config/*.json"] --> State
  Features["Assets/Features: rules"] --> State["Core/State: PrototypeSession"]
  State <--> Save["Core/Save: local file"]
  State --> Boot["Core/Boot: GreyboxGame"]
  Boot --> World["World, camera, effects"]
  Boot --> UI["Core/Boot/UI: screens"]
  Boot --> Audio["Core/Audio"]
  Tests["unity/tests: tests and robots"] --> State
```

## Where things are

Paths are under `unity/DominoRushTumble/Assets`.

| To change | Open |
|---|---|
| What a push pays, tours, storms, saving of progress | `Core/State/PrototypeSession.cs` |
| Odds and timeline of a push, combo | `Features/Tumble/` |
| Landmarks, raids, cards, quests and pass, shop | `Features/Kingdom`, `Raid`, `Album`, `Progression`, `Shop` |
| Puzzle solver and levels | `Features/Build/` |
| Game flow and launch options | `Core/Boot/GreyboxGame.cs` |
| The falling line and its payout | `Core/Boot/TumblePresentationDirector.cs` |
| Worlds and landmarks in 3D | `Core/Boot/GreyboxWorldBuilder.cs`, `WorldLandmarks.cs` |
| Home screen and windows | `Core/Boot/UI/GameUiController.cs`, `GameUiController.Sheets.cs` |
| Colours, sizes, shared parts | `Core/Boot/UI/UiTheme.cs`, `UiFactory.cs` |
| Puzzle screen | `Core/Boot/BuildModeController.cs`, `BuildStage.cs` |
| Sound and music, generated in code | `Core/Audio/AudioDirector.cs` |
| Builds and menu commands | `Editor/GameLauncher.cs` |

## How a push runs

1. The PUSH button calls `GreyboxGame.RequestPush`.
2. `PrototypeSession.Push` takes the cost, draws the result, pays it and returns a timeline.
3. `TumblePresentationDirector` plays the timeline. `PayoutPending` keeps the screen from giving away the result.
4. Taps on the beats go to the combo, which is paid at the end of the line.
5. `OnPushSettled` redraws the world and saves.

The result is saved before the animation starts, so closing the app cannot draw it again.

## Saving

- File: `Application.persistentDataPath/DominoRush/profile.json`, with a version, a checksum and a `.bak` copy.
- A broken file is set aside and the backup is used. A file from a newer version is never overwritten.
- New values need a default when they are missing, so old saves load. Add a case to the save tests.

## Assets

- World art: shapes built in code (`ShapeMeshes`), KayKit models in `Resources/KayKit`, Poly Haven textures.
- Icons and stone signs are drawn by the Python scripts in `unity/DominoRushTumble/Tools~`. Change the script, not the picture.
- Pipeline: URP. Phones use `Settings/Mobile_RPAsset`, computers `PC_RPAsset`.

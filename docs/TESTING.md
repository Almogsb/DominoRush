# Testing

## Everything before a pull request

```powershell
powershell -ExecutionPolicy Bypass -File scripts\verify.ps1 -EditorTests
```

| Part | Checks | Count |
|---|---|---|
| Core tests | Rules, economy, saves, puzzles, without Unity | 42 |
| Compile check | Unity code against the installed editor | - |
| EditMode | Config and rules inside Unity | 10 |
| PlayMode | First session, restart, world change, a puzzle | 4 |

Close the project in Unity first: two editors cannot open it at once. GitHub runs the core tests only.

## Robot players

Rules, 90 days, seven kinds of players, and every puzzle board (about half a minute):

```powershell
cd unity\tests\DominoRushTumble.CoreTests
dotnet run -c Release -- --robot
```

The real screen, pressing only what a finger can reach. Silent, with its own save:

```powershell
Builds\Windows\DominoRushTumble.exe -robot C:\temp\robot1 -robotSeed 1 -robotSkill 0.5 -robotSeconds 120
```

It writes `robot.txt` and pictures. Exit code 1 means it found a problem.

## Pictures

- `DominoRushTumble.exe -shotTour C:\temp\tour -shotPart 1` photographs everything and logs `LAYOUT` lines for text
  that does not fit. Part 1 is home and windows, 2 dialogs and puzzles, 3 the first five pushes.
- Add `-shotHighContrast`, `-shotTextSize 2` or `-shotReducedMotion`. `-shotWorld 3 -shotStep 4` shows a finished world.

## By hand on a phone

Nothing automatic covers this. Use one cheap and one newer phone.

1. Play 20 minutes: smooth, not hot, battery loss noted.
2. Tap along with the beat: does "Perfect" feel fair? Repeat with Bluetooth sound.
3. Top bar clear of the notch; all buttons easy to hit with a thumb.
4. Close the app in the middle of a push, take a call, turn on flight mode, restart the phone: progress is kept.
5. Update from an older build: progress is kept.

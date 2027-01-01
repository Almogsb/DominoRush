# Economy and balance

Active file: `config/tumble-config.v5.json` (`g0-tumble-v5`). Earlier versions are in the branch `archive/web-game`.

## Targets

| Check | Target | Measured 2027-01-01 |
|---|---|---|
| World 1 finished, median | about day 4 | day 4.0 |
| Coins from pushes | 60 to 75% | 70.0% |
| Coins from raids | 8 to 22% | 13.5% |
| Coins from quests and events | 10% or more | 13.5% |
| Coins from gifts | small | 3.0% |
| Pushes without something useful | at most 2 in a row | 2 |

The core test `ECONOMY-UNITY-01` plays 300 players for 14 days and fails outside its limits.

## 90 days of simulated players

| Player | Day each world was finished (1 to 6) | Worlds built by day 90 | Coins left |
|---|---|---|---|
| Never taps, Fortune only | 4, 10, 18, 35, 59, 87 | 5.8 | 450,000 |
| Casual | 3, 8, 16, 28, 46, 68 | 6.6 | 41,000 |
| Regular | 2, 5, 9, 17, 27, 40 | 9.0 | 46,000 |
| Regular hours, never taps | 3, 7, 13, 23, 37, 54 | 7.4 | 49,000 |
| Regular hours, perfect taps | 2, 4, 8, 13, 22, 32 | 10.0 | 65,000 |
| Expert, the lane the next building needs | 2, 4, 7, 13, 22, 33 | 10.0 | 64,000 |
| Expert, Fortune only | 2, 4, 12, 23, 40, 58 | 7.0 | 4,813,000 |
| Expert, Relics only | 2, 5, 11, 18, 29, 44 | 8.0 | 79,000 |
| Expert, Guard only | 2, 5, 17, 35, 58, 87 | 5.9 | 2,506,000 |

Reading it:

- **Skill:** the two "regular hours" rows push equally often (62 a day) and choose lanes the same way. Perfect taps finish
  world 6 on day 32 instead of day 54, about 40% sooner.
- **Choice:** changing lanes wins clearly over staying in one.

## Known weak points

- Someone who stays in Fortune or Guard collects millions of coins that nothing can use, because the buildings wait for
  dust or shields.
- Prices grow about twelvefold by world 6, coins from goals fourfold and coins from pushes twofold.
- Robots play every day; real casual players will not.

## Change a number

1. Before the first store release v5 may still be edited. After it, copy to `tumble-config.v6.json` and change the
   file name in `TumbleConfigLoader.cs`, the tests and the two asset copies.
2. Copy the file to `Assets/Resources` and `Assets/StreamingAssets`.
3. Run the tests and the robots (see [TESTING.md](TESTING.md)) and compare the table above.
4. Update this page and ask the owner before merging.

## Puzzles

`config/build-levels.v2.json` is generated from `config/puzzle-seeds`. The generator tries every board, replaces
copies, sets the star goals and orders the levels. It takes about half a minute:

```powershell
cd unity\tests\DominoRushTumble.CoreTests
dotnet run -c Release -- --puzzles
```

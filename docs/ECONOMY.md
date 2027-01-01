# Economy and balance

Active file: `config/tumble-config.v5.json` (`g0-tumble-v5`). Earlier versions are in the branch `archive/web-game`.

## Targets

| Check | Target | Measured 2027-01-01 |
|---|---|---|
| World 1 finished, median | about day 4 | day 4.0 |
| Coins from pushes | 60 to 75% | 72.3% |
| Coins from raids | 8 to 22% | 13.6% |
| Coins from quests and events | 10% or more | 11.8% |
| Coins from gifts | small | 2.2% |
| Pushes without something useful | at most 2 in a row | 2 |

The core test `ECONOMY-UNITY-01` plays 300 players for 14 days and fails outside its limits.

## 90 days of simulated players

| Player | Day each world was finished (1 to 6) | Worlds built by day 90 | Coins left |
|---|---|---|---|
| Never taps, Fortune only | 4, 9, 18, 35, 58, 86 | 5.9 | 247,000 |
| Casual | 3, 8, 16, 30, 49, 73 | 6.0 | 44,000 |
| Regular | 2, 5, 10, 18, 30, 45 | 8.0 | 61,000 |
| Expert, the lane the next building needs | 2, 4, 9, 16, 26, 39 | 9.0 | 53,000 |
| Expert, Fortune only | 2, 5, 12, 23, 39, 58 | 7.0 | 2,797,000 |
| Expert, Relics only | 2, 7, 13, 23, 36, 55 | 7.0 | 50,000 |
| Expert, Guard only | 2, 6, 17, 35, 58, 87 | 5.9 | 1,295,000 |

Reading it: changing lanes wins clearly over staying in one. The regular and expert players also push more often
(62 against 40 a day), so the table does not prove how much skill alone is worth. That is roadmap step 4.

## Known weak points

- First place in the league pays 1,000 coins, about one average push. Pass tiers pay 60 to 205.
- World 6 steps cost up to about 109,000 coins, so small rewards mean nothing there.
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

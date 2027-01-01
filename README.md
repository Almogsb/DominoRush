# Domino Rush: Tumble Kingdoms

A portrait phone game made in Unity. Push a line of dominoes, tap in time as hidden elements appear, and use the
coins to rebuild six ruined worlds. A second mode has 60 domino puzzles. It runs offline: no account, no ads, no
real money.

**State (January 2027):** the whole game is playable on Windows and covered by automatic tests. It has not run on a
phone yet, and no outside player has tried it. [docs/ROADMAP.md](docs/ROADMAP.md) lists what is left before the stores.

## Play it

1. Install Unity 6000.3.31f1 with Unity Hub (add Android Build Support for phone builds).
2. Open `unity/DominoRushTumble`, open `Assets/Scenes/TumbleKingdoms.unity` and press Play.

To make a Windows player instead: `powershell -ExecutionPolicy Bypass -File scripts\build.ps1`, then double-click
`Play Domino Rush.cmd`.

## Documents

| Read | For |
|---|---|
| [docs/HANDOFF.md](docs/HANDOFF.md) | **New developer: start here** |
| [docs/ROADMAP.md](docs/ROADMAP.md) | What to build next, in order |
| [docs/GAME_RULES.md](docs/GAME_RULES.md) | How the game plays |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | How the code is organised |
| [docs/ECONOMY.md](docs/ECONOMY.md) | Numbers, balance and how to change them |
| [docs/DESIGN_SYSTEM.md](docs/DESIGN_SYSTEM.md) | Colours, parts and rules of the screens and worlds |
| [docs/TESTING.md](docs/TESTING.md) | Tests, robot players and screenshots |
| [docs/RELEASE.md](docs/RELEASE.md) | Google Play and App Store checklist |
| [AGENTS.md](AGENTS.md) | Rules for contributors and coding agents |

The older browser game and its server are no longer here. They are kept in the branch `archive/web-game`.

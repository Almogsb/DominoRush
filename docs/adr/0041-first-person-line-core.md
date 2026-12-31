# ADR-0041: First-person endless line core (Domino Rush 2.0)

Status: accepted, 2026-12-16.

## Context

The v14 loop asks the player to build a sequence and then commit to a TOPPLE, with Blueprints, Stoke sparks and a
spatial run competing for decisions. Playtests showed the first minute is unclear and the loop is front-loaded: the
reward arrives after a long setup, and the best move is often to stop. The product direction is a one-button,
zero-decision, endless first-person line, with skill moved into a separate attack side game.

The old core cannot be removed: existing v14 sequences, saved runs and replays must keep resolving with v14 values
(ADR-0006). A second core must therefore live beside the first, selected per player and pinned until a v14 sequence is
consumed.

## Decision

1. **v15 adds `core.mode` (`line` | `sequence`).** `CoreModeResolver` pins a player with a non-empty v14
   `ActiveSequence` to `sequence` until it is consumed; everyone else plays the configured core. `DOMINORUSH_CORE`
   overrides the choice for rollback and the pilot. No destructive migration runs.
2. **The line is endless and server-authoritative.** `POST /api/v1/line/knock` spends exactly one turn, draws exactly
   one tile from a seeded hidden stream, then resolves FIRE/CHAIN reactions in the same unit of work. A mismatch ends
   the run, not the line; already-granted loot is kept. The client never receives the seed or a future tile.
3. **Three pips, nine stones, four families.** Edge matching auto-orients the tile so a matching end faces the chain;
   `Wild` matches any edge and `Key` bridges one mismatch. Rewards are color (stone type); continuation is pips.
4. **The multiplier is sub-linear** (`min(x5, 1 + 0.15 x floor(sqrt(streak)))`), so long cascades do not dominate the
   economy. Patterns are family based: Value Run, Perfect Line, Reaction Duo, Armed Run and a delayed Mystery.
5. **Tokens and shields are the only bridge to the attack side game.** At most one of each per knock, no time
   regeneration in line mode. An Attack tile arms one attack that fires when the run ends; a second becomes Coins.
6. **Attacks target real players only.** The attacker picks one of the three visible tower zones; timing reuses
   `StokeMath.ZoneFor` (D11); damage produces Elo (start 1000, K 24). A tower attack loots tribute from the chosen
   zone and never the defender's main wallet.
7. **Every knock is committed and replayable.** `LineKnock` stores the reveals, totals, patterns, token/shield, break,
   revisions and a SHA-256 outcome hash next to the topple history. `GET /api/v1/line/knocks/{id}` serves the player's
   own committed knock.
8. **The v14 scene stays installed.** `app.js` selects the line scene from `core.mode`; the sequence console, its
   endpoints, configs and replays are untouched. Practice rivals, Blueprints and the spark economy are not used in
   line mode.

## Consequences

- Two cores must be tested side by side; `LIN-01..12`, `TWR-01` and the existing v14 suite cover the split.
- The line economy is config-driven (`line.*`), so weights, pips, multiplier and caps can be tuned without code; a
  released config freezes those values.
- The line UI is a new full-bleed Canvas 2D scene with a STRIKE button and pseudo-3D camera; the legacy console and
  rails are hidden in line mode, and the remaining screens open as full-screen pages from direct main-screen buttons.
- Real players are the first choice for raids; when no real rival is online (solo/offline play or everyone is on
  cooldown) a labelled practice rival fills in so the armed token stays playable. Practice raids loot the rival's
  simulated tower tribute and never touch another player's state.

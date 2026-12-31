# ADR-0045: Growing bet ladder with turns (v17)

Status: accepted, 2026-12-20.

## Context

v16 introduced the STRIKE bet chip with a fixed ladder (`line.bets: [1, 2, 3, 5]`) and exposed only the levels affordable
with the current turn wallet; the dev sandbox used `[1, 2, 3, 5, 8, 10]`. Players with large turn wallets (for example
10,000 turns from a bonus or the dev shortcuts) saw the chip stop at the top of that short list: x5 in production, x10 in
dev. The intended rule was that the multipliers keep growing as the number of turns grows, so a big wallet offers
proportionally bigger bets instead of a hard cap at x10.

v16 is frozen (ADR-0006), so the change to the ladder rules ships as a new config version, `v17`.

## Decision

1. **`line.betGrowth` (v17).** `LineRules` gains an optional `betGrowth` boolean (schema: `lineRules.properties.betGrowth`,
   absent or false in v16 and older). In `config/game-config.v17.json` it is `true` and everything else is v16 unchanged
   (`line.bets` stays `[1, 2, 3, 5]`; one config edit, one new version). The dev config also sets `betGrowth: true` and
   keeps its wider base ladder `[1, 2, 3, 5, 8, 10]`.
2. **Base levels repeat every decade while affordable.** `LineBets.Ladder(configured, strikeCost, turns, growth)`
   computes the levels shown in `LineView.bets`: without growth it is the affordable configured list (v16 behaviour);
   with growth each base level is multiplied by 10, 100, ... while `level x strikeCost <= turns`. So 7 turns offer
   x1, x2, x3, x5; 12 turns add x10; 100 turns reach x100; 10,000 turns reach x10,000 (17 levels); 1,000,000 turns reach
   x1,000,000. The dev base ladder reaches x10,000 with 21 levels (x8, x80, x800 are kept). The lowest level always stays
   available, so the chip is never empty when turns are zero.
3. **Validation is level shape plus affordability.** `LineFeature.Knock` accepts a bet that is a configured base level
   times a power of ten (`LineBets.IsLevel`: x10, x20, x10000 are legal; x4 and x15 never are) when growth is on, and the
   exact configured levels otherwise. Affordability is still checked separately: turns below `bet x knockCostTurns` is
   `NoTurnsAvailable`, which already means a legal but unaffordable level can be requested and is refused without spending.
   The bet stays part of the request fingerprint; the payout semantics are unchanged from v16 (one stone, rewards x bet).
4. **Frozen v16.** `game-config.v16.json` has no `betGrowth`, so it keeps the fixed x1/x2/x3/x5 ladder; `LIN-21` pins
   both the v17 ladder and the frozen v16 behaviour.
5. **Bet chip text for long ladders.** The chip still cycles `line.bets` on tap and clamps to the largest affordable
   level below the remembered bet; its title and status now summarise a long ladder as `x1 to x10000 (17 levels)` instead
   of listing every level, and name the turns that unlock the next level.

## Consequences

- Multipliers scale with the wallet: every additional decade of turns unlocks a decade of bets, with no configuration cap
  beyond the turn count itself. x1 play is unchanged and v15/v16 replays keep their hashes and semantics.
- A very large wallet makes `LineView.bets` longer (about four levels per decade). The client handles any length; the
  compact chip summary keeps the UI readable, and the screen-reader label still lists the available levels.
- `line.betGrowth` without `line.bets` is a validation error (`betGrowth requires line.bets to list the base levels`).
- Config validation limits for the base ladder (at most 6 levels, values at most 10, must contain 1, strictly ascending)
  are unchanged: they bound the seeds, not the derived ladder.

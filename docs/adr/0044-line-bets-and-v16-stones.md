# ADR-0044: Line bets (x1/x2/x3/x5), Echo/Bomb/Skip stones and the v16 x5 calibration

Status: accepted, 2026-12-19.

## Context

The endless line (ADR-0041) spends one turn per STRIKE and draws one primary tile. Players asked for more control over
risk and pace: spend several turns in one press for multiplied payouts, and add stones that bend the break rule. v15
is frozen (ADR-0006), so any change to the line economy or stone catalog ships as a new config version.

Separately, non-line Coin and Gem prices and flows were calibrated for one-tile-per-turn play. With a x5 bet, a single
press can earn five times the line rewards, so every non-line sink and flow must move with it or x5 play would trivialize
the tower, Machine, Empire and battle economy.

## Decision

1. **Bets x1/x2/x3/x5 in v16.** `line.bets` lists the allowed levels (`[1, 2, 3, 5]` in v16). A missing or empty
   `line.bets` means x1 only, so frozen v15 keeps working. Level 1 is mandatory; levels must be strictly ascending,
   distinct, at most 10, at most 6 listed. The committed `LineView.bets` exposes only the levels affordable with the
   current turn wallet (at least x1), so the chip grows with more turns and shrinks as turns are spent; validation still
   uses the full configured ladder. The dev sandbox config uses the ladder `[1, 2, 3, 5, 8, 10]` to exercise it.
2. **One command, one revision, one idempotency key.** `POST /api/v1/line/knock` accepts an optional `bet` (default 1);
   `LineKnockCommand.Bet` is part of the request fingerprint. `LineFeature.Knock` reveals exactly ONE stone (plus that
   stone's own reactions) and returns one committed knock in `LineKnockResponse.Knocks`. An xN press requires
   `N x knockCostTurns` turns and multiplies that stone's currency payouts by N; tokens, shields and line state are
   never multiplied. A bet outside `line.bets` is `ValidationFailed`, turns below the bet is `NoTurnsAvailable`.
3. **Exact integer linearity.** Every currency payout of a knock is multiplied by the bet after its x1 integer scaling:
   line stone payouts, Value Run steps, Reaction Duo, Attack overflow Coins (armed and token overflow), and Mystery picks
   (stored `PendingMystery` range is `baseMin x bet .. baseMax x bet`, resolved at run end). Tokens, shields and line
   state are never multiplied. `LineOutcomeHasher` appends a `bet:N` segment only when `N != 1`, so v15 hashes are
   unchanged and a stored knock without `bet` reads as 1.
4. **New stones and weights that total 100.** Gold 36, Gem 14, Mystery 9, Wild 5, Fire 7, Chain 4, Attack 4, Shield 4,
   Key 4, Echo 5, Bomb 4, Skip 4.
   - **Echo +3** (`Echo`, Reaction, `EchoBurst` targets 3): a matched non-replay Echo queues 3 extra stream tiles at the
     50% reaction share (`FromReaction`); they can break like Fire and can themselves trigger reactions.
   - **Bomb** (`Bomb`, Reaction, `BombBlast` targets 2): a matched non-replay Bomb queues 2 extra stream tiles at the 50%
     share with `Work.ForcedMatch = true`: always counted as matched regardless of pips, the open pip is unchanged
     (Wild-like on a fresh edge), streak increments and the run never breaks on them.
   - **Skip** (`Skip`, Save, `SkipSave`): a matched non-replay Skip sets `LineState.SkipArmed` (cap 1). The next
     non-replay mismatch is revealed with `Matched=false`, `AbilityId="SkipSave"`, no reward, unchanged open pip and
     streak, and the loop continues; the arm is consumed. A break clears `SkipArmed` with `KeyArmed`.
5. **Key bridge fix.** A matched non-replay Key now sets `KeyArmed = true`; the next non-replay mismatch is bridged by
   the armed Key (`Matched=true`, `AbilityId="KeyBridge"`, its 50% share paid, the tile's far edge becomes the open pip)
   and the Key is consumed. Key is checked before Skip, so an armed Key takes precedence.
6. **Calibration x5.** v16 equals v15 with every non-line Coin/Gem price and flow multiplied by 5: tower upgrade,
   tribute caps, daily grant/cap and protected floor; Machine and Empire `baseCost`; side-game `topTierBonus`;
   level-up, season-quest and legacy combo rewards; attack level rewards, per-level reward and max reward; shield
   overflow Coins; defender `dailyLossCap` and `protectedCoinFloor`; rival `minCoins`/`maxCoins`; daily gifts, Gem packs,
   Blueprint gem grants and the Golden Legacy coin cap. Not scaled: stone `baseRewards`, Mystery pool ranges, Value Run
   steps, Reaction Duo, `battle.attack.chargeOverflowCoins`, tokens/shields rules, `line.multiplier`/safety, turns,
   Stoke timings and Charge costs. `line.patterns.mysteryCap` goes 500 to 2500 (x5, keeping the capped result linear).
7. **Client.** The bet chip is its own `button#strike-multiplier` sibling over the STRIKE button's top-right corner;
   it cycles through `line.bets`, is remembered in `localStorage` (`dominorush.line.bet`), shows the turn cost, marks
   unaffordable levels and updates its `aria-label`. STRIKE sends the bet, plays `result.knocks` in order with a short
   pause between knocks, keeps the last knock's status/celebration, and AUTO stops when turns are below the bet. The
   decorative ghost wave is removed: only real reveals fall, and the unrevealed look-ahead stones are a static row.
   Echo, Bomb and Skip get scene emblems, CSS color tokens and `visual/theme.default.json` presets.
8. **Config validation.** Line configs enable the nine core stones (required for v15) and may enable Echo, Bomb and Skip;
   no other stone may be enabled, and each line stone must carry its family. `EchoBurst` and `BombBlast` require
   `reaction.targets` in 1..5 and forbid every other reaction parameter; `SkipSave` takes none. The JSON schema gains
   the optional `line.bets` array (1..6 items, integers 1..10).

## Consequences

- v16 (`config/game-config.v16.json`) becomes the active config; v1..v15 stay installed and replayable unchanged. A
  stored v15 config without `line.bets` and without `bet` in its history stays valid and verifies with the old hashes.
- New specs: `LIN-15` (bets, one stone, exact xN scaling, idempotency, dynamic turn ladder), `LIN-16` (Echo, Bomb, Skip, Key),
  `LIN-17` (calibration, weights, 1,000-knock max-bet economy), `LIN-18` (client wiring); `CFG-01` and `DEV-01` track
  v16 as the active config.
- The v16 simulation at x5 measures 21.06 coin-equivalent per turn, 1.26 reveals per knock, 311 breaks, 3 tokens and
  27 shields per 1,000 knocks with no safety-limit hit.
- The Key bridge fix lives in the shared resolver, so a v15 line's armed Key now bridges as documented in ADR-0041.
- ADR number note: the plan proposed `0042`, but 0042 and 0043 were already assigned, so this record is 0044.

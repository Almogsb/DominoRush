# 0046 - v18 economy tuning, stone redesign and Rocco's grace saves

Status: Accepted (2026-12-20)

## Context

v16/v17 line odds gave a flat ~58% pip match rate: the median run reached only 2 stones and only ~19% of runs reached
5 stones, so most ability stones and long-streak rewards rarely appeared. v18 (initial cut) tuned Echo/Bomb/Chain/Key/Fire
and weights, but the 5-stone share was still ~30%. A pure weight change cannot reach 80% because 3 pip values with
two ends give 55.6% base match probability; 80% of runs reaching 5 stones needs a forgiving early-run mechanic.

## Decision

1. **Bet semantics (kept).** An xN STRIKE costs N turns and reveals exactly ONE stone (plus that stone's own reactions),
   multiplying that stone's currency payouts by N. The bet ladder grows with turns (`line.betGrowth` from v17).
2. **Every ability weight is raised over v16 while the line totals 100.**
   Gold 20, Gem 7, Mystery 10, Wild 12, Fire 10, Chain 5, Attack 5, Shield 5, Key 9, Echo +2 7, Bomb 5, Skip 5.
   Families: Value 27, Reaction 22, Bridge/Save 26, Trigger/Defense 20, Mystery 10.
3. **`line.effects` percentage tuning (absent keeps v16 defaults):**
   - Echo: 2 extra stream tiles at 75% share (they can break and count streak when matched).
   - Bomb: 2 forced-match tiles at 65% share, keeping the open pip.
   - Chain: replays the last 2 matched stones at 70% share (inside a knock cascade).
   - Key: a matched Key arms one bridged mismatch at 75% share.
   - Fire: matching Fire arms `FireForced`; the NEXT primary stone is a guaranteed match (full share), no extra stones.
   - Rocco's grace: `graceSaves: 3` per run. The first 3 mismatches are revealed as `GraceSave` (no payout, no streak or
     pip change, run continues); the 4th mismatch breaks. Skip still takes precedence and saves its own mismatch.
4. **Reward shape:** `sqrtStepBp` 1,700, Value Run 3/5 = 12/30 Coins (+1 Gem at 5), Reaction Duo 15 Coins, Mystery
   streak 1,500 bp, Mystery cap 3,000.
5. **Targets:** at least 80% of runs reach 5 matched stones; the 10,000-knock deterministic v18 simulation reaches
   83.4% at ~21 coin-equivalent per knock (within the 15-28 guardrail).
6. v16 and v17 stay frozen for their sequences and replays; v18 is active. The dev config mirrors stones/effects/grace
   and keeps its `[1,2,3,5,8,10]` bet ladder. `LineState` gains `FireArmed` and `GraceSavesLeft`.

## Consequences

- Runs last much longer and ability stones have distinct roles: value (Gold/Gem), risk/reward cascade (Echo),
  guaranteed cascade (Bomb), replay value (Chain), bridge (Key), save (Skip), next-match guarantee (Fire), streak-safe
  start (3 Rocco saves), mystery, meta (Attack/Shield).
- `LIN-22` covers weights, effects, Fire, Echo/Bomb/Chain shares, Key bridge, grace countdown and the 80% run target;
  `LIN-15` covers one-stone bet scaling; `LIN-17`/`LIN-21` cover config lineage and the growing ladder.
- Frozen v15/v16/v17 outcomes are unchanged because all new behaviour lives behind `line.effects` and the new
  optional `LineState` fields default to legacy behaviour.

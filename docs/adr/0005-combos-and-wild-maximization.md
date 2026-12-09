# ADR-0005: Combos as versioned data, Wild stones by exact value maximization

- Status: Accepted (2026-12-07)
- Context: Phase 2 adds Collection, Streak and Interaction combos (spec section 4) and the Wild stone (section 3.3), which must count as the best stone type with a deterministic tie-break. Combos must never take back a guaranteed reward, must appear in the preview, and must be resolved in the mandatory order of section 4.3.

## Decision

1. **Combos are config data** (`combos[]` in `game-config.v2.json`, schema `$defs/combo`), never code:
   - `Collection`: `stoneId` + `tiers`. Counts that stone type anywhere in the sequence.
   - `Streak`: `stoneId` + `tiers` (thresholds 2-20). Every maximal run of the type pays its own tier.
   - `Interaction`: `pattern` of 2-3 neighbouring stone types + `rewards`; `ordered: false` also matches the reversed pattern. Every matching window pays, and windows may overlap.
   - A Collection or Streak pays only its highest tier reached. Tier thresholds must rise and a higher tier must be worth at least as much as the one below it.
2. **Anchor and ledger.** A combo belongs to the stone that completes it: the stone that reaches a Collection threshold, the last stone of a Streak run, or the last stone of an Interaction window. Its grants are ledger entries with `sourceType: Combo`, `sourceId` = the anchor stone, `ruleId: combo:{id}:{tier}` and `isGuaranteed: true`. Achievements are ordered Collection, Streak, Interaction, then by rule priority, rule id and anchor.
3. **Combos are guaranteed.** They depend only on the stone types fixed at PLACE (a Mystery stone counts as `Mystery`, never as its outcome), so the preview's `Guaranteed` includes them and TOPPLE grants exactly that amount plus Mystery (PRV-01).
4. **Timeline.** Each combo is a `ComboBonus` event (`outcomeId` = achievement id `{comboId}@{anchor}`) followed by one `Reward` event per grant, `animation.comboDelayMs` after the anchor stone's own reward. The browser presents the grants through the ordinary reward cues and shows the banner only with the committed amounts (JS-CUE-06).
5. **Wild.** Every Wild counts as one stone type used by a Streak or Interaction rule, or as nothing, so that the total value of those combos is maximal. Value = sum of `amount x rewardTypes[].valueWeight` (Coins 1, Gems 20 in v2), computed in `Int128`. A Wild never counts towards a Collection.
6. **Exact algorithm.** A dynamic program over the positions with the state (type two stones back, previous type, current run length capped at the longest Streak tier) finds the maximum in time linear in the sequence length. The validator bounds the work: at most 8 stone types in Streak/Interaction rules, patterns of at most 3, Streak tiers of at most 20.
7. **Tie-break.** Among the maximal assignments the earliest Wild decides first. Its choice order is: nothing, then the stone types of the Streak/Interaction rules sorted by rule `priority` and `id` (inside one pattern by stone id). Only a strictly better total replaces an earlier choice.
8. **Caps.** `caps.maxRewardEvents` must cover the base entries plus the worst-case number of combo entries of a maximum-length sequence, so a cap can never cut a guaranteed combo. If a cap is still reached, a combo lists only what was paid and nothing is taken back.

## Consequences

- The same stones and config always give the same combos and Wild choices. The outcome hash (run schema 2) seals the config fingerprint, the Wild assignments and the combos.
- Proven by CMB-01 (hand-computed matrix in `tests/scenarios/phase2-combo-matrix.json`), WILD-01 (every Wild assignment enumerated on 750 random sequences against an independent reference), CMB-02, PRV-01, CFG-09 and PERF-04 (500 stones with 71 Wilds: TOPPLE p95 about 15 ms).
- Rejected alternatives: Wilds in Collections (a Wild would always pick the largest collection, and the optimum is no longer local), greedy left-to-right choice (not optimal: see the matrix case `wild-keeps-runs-apart-when-better`), and run-time brute force (exponential in the number of Wilds).
- The v2 values are prototype balance: with 25 stones combos add about 35% of the base value (dev simulator, seed 1). Tune them in the dev sandbox and ship them as a new config version (ADR-0006).

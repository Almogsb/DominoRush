# ADR-0007: Chain reactions in one engine for TOPPLE and the preview, with a FIFO queue and hard caps

- Status: Accepted (2026-12-08)
- Context: Phase 3 adds Fire and Lightning (spec section 3.1, effect "by a data rule") and Chain (section 3.4). They must run as the FIFO queue of step 8 in the section 4.3 order and respect the caps of section 3.4. Section 5.2 allows only some variations at TOPPLE, and the preview must show a range or a minimum guaranteed, never a wrong promise. A reaction must never take a reward back, and the result must not depend on the animation mode.

## Decision

1. **Reactions are config data**: `abilities[].reaction` (schema `$defs/reaction`) holds `radius`, `targets`, `percent`, `minPercent`/`maxPercent` and `eligibleStoneIds`.
   - The validator (CFG-10) requires exactly the parameters each ability uses and forbids the others:
     - FireBurst: `radius` and `minPercent`..`maxPercent`;
     - LightningStrike: `radius`, `targets` and `percent`;
     - ChainReplay: `targets` only, at most 3 (section 3.4).
   - Bounds: radius ≤ 5, targets ≤ 5, percent ≤ 1000. Eligible stones must exist and have base rewards. Base reward amounts and Mystery maxima are capped at 10^12, so every scaled amount fits.
2. **The v3 abilities:**
   - **FireBurst** burns every eligible stone within 1 place for 50-150% of that stone's base rewards.
     - The strength is a TOPPLE variation (section 5.2). It is drawn once per firing from the run's own stream: purpose `topple-reaction`, context `{runId}|{stone}|fire|{firing}`.
     - Every target of one firing gets the same strength.
   - **LightningStrike** strikes the 2 nearest eligible stones within 3 places, the left one first at equal distance, and grants their base rewards again (100%).
     - Section 5.2 allows Lightning targets to vary. They are deterministic here so that the preview can promise them exactly.
   - **ChainReplay** replays the 3 previous stones, nearest first. A replay grants a stone's base rewards again, and its revealed Mystery outcome again. A replayed Fire, Lightning or Chain fires again one level deeper.
3. **One engine** (`Rules/ToppleEngine.cs`) runs TOPPLE and the preview, in this order:
   1. Each stone's own activation, left to right: base rewards, its Mystery outcome, and for a reaction stone its firing. A firing only plans effects, one per target, and appends them to the queue.
   2. Collection, Streak and Interaction combos (ADR-0005).
   3. The FIFO queue of effects. Firings planned while the queue runs are appended to it, so the run is breadth-first.

   Nothing but a replay fires a stone again, so each ability instance runs once unless a Chain replays it (section 3.4). Reactions scale base rewards only, never combo or other reaction amounts, so values cannot compound.
4. **Ledger and events.**
   - A reaction grant has `sourceType: Reaction`, `sourceId` = the target stone, and `ruleId` = `reaction:{event}`, the sequence number of the ability event that granted it.
   - Each ability event records its source, target, depth and rule (section 3.4).
   - Guaranteed grants: replayed base rewards, Lightning, and Fire only when `minPercent == maxPercent`. Grants that are not guaranteed: variable Fire, and replayed Mystery outcomes.
   - A `ReactionBurst` records each firing: ability, source, depth, the replay event that set it off, its effects, targets and strength.
5. **Rounding.** `floor(amount × percent / 100)` in `Int128`, and never below 1, so a reaction always grants something positive (RCT-07).
6. **Caps** (section 3.4). Reaching a cap never fails the run and never removes a grant already made. The run stops creating events, sets `safetyLimitReached` and commits normally.
   - A firing deeper than `maxActivationDepth` is skipped. It sets `safetyLimitReached` only if it would have reached a stone; skipping an empty firing cuts nothing.
   - `maxAbilityExecutions` and `maxRewardEvents` are checked before every event and every grant.
   - The validator allows at most 100,000 executions. Every execution grants at most one stone's entries, so this bounds the work of a TOPPLE and of the preview built on every PLACE, however densely Chains replay each other.
   - The number and order of events never depend on the variations, only amounts do. So a cap cuts at the same place in a TOPPLE and in its preview.
   - v3 uses the spec values for depth (20) and executions (1,000), but 4,000 reward events instead of the spec's 2,000. The reason: the validator requires the reward cap to cover every guaranteed grant of a maximum-length sequence, combos included (ADR-0005), and the v2 combos already need more than 2,000.
7. **Preview.** The preview runs the same engine with the lowest Fire strength, and once more with the highest when Fire varies.
   - **Guaranteed** = the guaranteed entries of the lowest run: exactly what TOPPLE grants as guaranteed (PRV-02). Each reaction stone is listed with its share.
   - **Possible bonus** = "Fire bursts" as a min-max range, and the Mystery outcomes that a Chain replays.
   - A warning is shown when the sequence reaches a cap.
8. **Persistence and replay.**
   - Run schema 3 adds `reactions`.
   - Outcome hash `outcome-v3` adds each event's depth, ability and targets, plus the reaction records. v1 and v2 runs keep their hash forms.
   - Invariants (`CheckReactions`) tie every grant to an effect on its target, and every effect to exactly one firing. A trigger must be a replay of the source, one level up.
   - Timeline v3: each firing is a `ChainReaction` event with its source, targets, depth and ability, followed by its grants' `Reward` events at the targets. The event comes `animation.reactionStepMs` (180) after what set it off: the stone's own reward, or the replay that re-activated it.
9. **Presentation** only shows committed firings.
   - The cue builder matches every `ChainReaction` event to exactly one committed firing (source, depth, ability, targets). It refuses forged, duplicated and missing firings (JS-CUE-07).
   - The director draws beams from the source to its targets. Chains of depth 2 or more get one headline at a time, shared with combos, and a small camera roll that reduced motion disables (JS-DIR-08).
   - A stone's own power effect plays with its own reward, never before it falls. A Fire or Lightning reaches the stones to its right while they still stand; its grants appear there without moving their power (JS-CUE-07).

## Consequences

- Proven by RCT-01..08, PRV-02, CFG-10, PERF-06 and VIS-03 (JS-CUE-07, JS-DIR-08).
  - PERF-06: 500 reaction-heavy stones that reach the execution cap; TOPPLE p95 is a few milliseconds and the preview p95 stays well under its 100 ms limit.
  - Phase 3 exit criteria (no loops, freezes or duplicate grants; results independent of the animation mode): RCT-05 and RCT-08.
- v3 balance with 25 stones (dev simulator, seed 1): about 306 Coins per TOPPLE on average.
  - Combos add about 47 Coins and reactions about 57 (about 28% of the base value).
  - The deepest chain seen was 3 levels, and no cap was reached.
  - These are prototype values; tune them in the dev sandbox and ship them as a new config version (ADR-0006).
- Rejected alternatives:
  - Depth-first recursion: the order would depend on nesting, and a cap would cut it unfairly.
  - Reactions on top of combo or reaction amounts: values compound quickly.
  - Random Lightning targets: the preview could not promise them.
  - Rounding to the nearest value: small amounts could round to 0.
- Adding a reaction ability later takes four steps: a `KnownAbilities` id, its required and forbidden parameters in the validator, its effect in the engine, and its verb in the TOPPLE summary.

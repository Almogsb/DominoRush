# ADR-0010: Legacy items and loadout; Legacy, Freeze and Magnet stones; progression stages in the timeline

- Status: Accepted (2026-12-09)
- Context: Spec 6.2 adds a Legacy inventory with three active slots, spec 3.1 adds Freeze and Magnet stones. Every
  effect must be positive, capped, versioned and visible in the preview; the loadout must not change the draw or the
  outcome of a sequence after it started; nothing may stack without bound.

## Decision

1. **Legacy stone (hybrid).** A `LegacyDrop` stone (v4: unlock level 2, 5 Coins base) gets a hidden token at PLACE
   like Mystery. At a qualifying TOPPLE it reveals one item drawn by weight from `legacy.pool` with its own stream
   (purpose `topple-legacy`, context `{run context}|{stone}|{token}`); the token never reaches the client. The pool
   holds only items (always a positive result); the validator refuses empty pools, unknown items and weights below 1.
2. **Inventory without infinite stacks.** Items have ranks up to `maxRank` (v4: 1-3). A drop raises the rank by one;
   at the highest rank it becomes `legacy.surplusCharge` Charge instead (v4: 8). The inventory may hold more items
   than there are slots; new items fill free slots automatically.
3. **Loadout.** `legacy.slots` active items (v4: 3, at most 5). `PUT /api/v1/legacy-loadout` with `expectedRevision`,
   an Idempotency-Key and the whole list of item ids changes it only while the active sequence is empty
   (`422 SequenceNotEmpty` otherwise); unknown, unowned or duplicate items or more items than slots are `400`. The
   first PLACE locks the loadout into the sequence with the ranks of that moment (`LockedLegacyLoadout`), so every
   draw and the TOPPLE of that sequence use exactly those effects, even if ranks change meanwhile.
4. **Effects (versioned in config, validated per kind).**
   - `RewardBonus` (Golden Legacy): `percentPerRank` of the sequence's base rewards of one type, at most
     `capPerRank x rank` (v4: 5% per rank, cap 20 Coins per rank), at a qualifying TOPPLE, guaranteed.
   - `ReactionBoost` (Lightning Legacy): adds `percentPerRank x rank` to Lightning or Magnet (v4: +25 per rank),
     bounded by the reaction percent limit.
   - `DrawWeight` (Wild Legacy): adds `weightPerRank x rank` to one stone's draw weight (v4: Wild +1 per rank).
   - `ReplayBoost` (Chain Legacy): Chain replays `targetsPerRank x rank` more stones, never more than 3 (spec 3.4).
   - `LuckyBonus` (Lucky Legacy): a `chancePercentPerRank x rank` roll (v4: 10% per rank) at a qualifying TOPPLE for
     one extra positive outcome of a Mystery pool, from the run's own stream; a bonus, never guaranteed.
   Boosts (Lightning, Wild, Chain) apply to the sequence at any length; Golden and Lucky pay only at a qualifying
   TOPPLE. Effects of every equipped item are listed in the preview.
5. **Freeze stone.** `FreezeBank` (v4: unlock level 3): each Freeze stone of a qualifying TOPPLE banks
   `freeze.rewards` (v4: 15 Coins) for the next qualifying TOPPLE, the bank capped at `freeze.bankCap` (v4: 45). The
   next qualifying TOPPLE pays the whole bank once (`Frozen` ledger entry, guaranteed) and refills it from its own
   Freeze stones; a shorter TOPPLE keeps the bank untouched.
6. **Magnet stone.** `MagnetPull` (v4: unlock level 4) is a reaction ability in `ToppleEngine` (rule
   `reaction:pull`): on its fall (and again when a Chain replays it, one level deeper) it copies `percent` (v4: 50%)
   of what each eligible neighbour within `radius` (v4: 1; eligible Gold, Gem, Mystery) granted on its own fall,
   nearest first, left before right. Copies of base rewards are guaranteed, copies of a revealed Mystery outcome are
   bonuses; a Magnet never copies another reaction or bonus. Each firing is one `ReactionBurst` and exactly one
   `ChainReaction` timeline event with the same source, depth, ability and targets, and the existing invariants and
   caps apply.
7. **Presentation.** Timeline version 4 adds `LegacyReveal` (the drop at its stone), `BonusStage` (one per progression
   source: Freeze bank, each Legacy item, the Perfect target, the multiplier; its grants follow as Reward events
   without a stone at the same time) and `ChargeAward` (the run's total). The stone interval leaves room for the
   stages (`animation.bonusStageMs`, v4: 300 ms each), so Normal stays near its target length. `cues.js` refuses runs
   whose stages, stage grants, Charge award or Legacy reveals disagree with the committed run, and shows one banner at
   a time. The Legacy stone has a generated `stone-legacy` theme preset; no image files.

## Consequences

- Equipment cannot be swapped mid-sequence to change a draw or a result, and every item is capped.
- Specs: LEG-01..03, FRZ-01, MAG-01, PRV-03, CFG-11, LEG-02 over the use cases, API-09/SEC-05 over HTTP,
  JS-PRG-01/02 in the browser.

# ADR-0019: Level-up rewards, stone tiers and longer Machine tracks (config v6)

- Status: Accepted (2026-12-08), product owner decision
- Context: The owner asked again for "more than 4 stages, up to infinity, balanced with the game economy". v5 already had
  endless Charge levels (ADR-0015), but every stone unlocked by level 4, the Level panel then said "every stone type is
  unlocked", the dev sandbox listed only levels 2-4, and a level gave nothing visible of its own. Machine tracks also
  stopped at levels 2-10. Players read this as "the game ends at level 4".

## Decision

1. **Level-up rewards** (`progression.levelUp`, v6): reaching level L pays `baseAmount + amountPerLevel x (L - 1)` of each
   listed reward (v6: Coins 100 + 50/level, Gems 2), exactly once, in the TOPPLE whose Charge reaches it. A TOPPLE that
   crosses several levels pays every level (closed form, Int128, clamped). With `refillTurns` the same commit fills the
   turn wallet to its capacity (regeneration continues from its anchor, so no turn is created beyond capacity).
   Ledger source `LevelUp` (progression, guaranteed: the preview's Charge never exceeds the real one).
2. **Stone tiers** (`progression.stoneTiers`, v6): stones are tier `1 + floor((level - 1) / levelsPerTier)` (v6: every 5
   levels) and every tier above 1 adds `bonusBasisPointsPerTier` (v6: 10%) of the sequence's own Coins (Stone, Mystery,
   Combo, Reaction entries, never a bonus) at every TOPPLE, qualifying or not. The level cannot change while a sequence
   is built, so the tier is fixed per sequence and needs no stamp on the stones. Ledger source `Tier` (a bonus stage,
   not progression), split into a guaranteed and a bonus entry like the multiplier. Technical ceiling x101.
3. **Record and hash.** `ToppleProgress.TierBonusBasisPoints`, `LevelUpRewards` and `RefillTurns`; the outcome hash adds
   a `level-up` record only when one of them is set, so every earlier run keeps its hash. Run invariants check that tier
   grants are exactly their share, that level-up grants equal the record, and that rewards and a refill need a level.
4. **Machine tracks** (v6): Capacity goes to level 40 (maxValue 200, halfLevel 30) and Reward Engine to level 60
   (maxValue 6000, halfLevel 12, cap 5000 = the code's safety cap), keeping v5's early values. Costs grow x1.5 and x1.4
   per level, so the last levels cost billions of Coins: in practice they never end. Chain Mastery, Legacy Vault, Shield
   Capacity and Stone Discovery stay capped: their effects are bounded by game rules (Chain replay cap, slots, shields).
5. **Visible progress.** The bootstrap's progression view carries `stoneTier`, `tierBonusBasisPoints`,
   `levelUpRefillsTurns` and a `road` of the next 6 levels (Charge, rewards, new tier, unlocks); the Level sheet draws it
   as a road of stops. The dev sandbox shows the next 20 curve levels with their rewards and tiers.
6. v1-v5 are unchanged; v5 sequences finish on v5 (ADR-0006). The dev config gets the same sections.

## Consequences

- Every level now pays something and every 5th level makes stones stronger, without end.
- Incentive simulation (spec 13.6) on v6 passes all four criteria at level 1 and at level 26 (tier 6); Coins per 100
  stones rise about 25% from level 1 to 26 while level costs rise quadratically, so the economy stays bounded.
- Specs: LVL-03, TIER-01; CFG-01 (v6 active), MYS-02 (positive stage sources allowed).

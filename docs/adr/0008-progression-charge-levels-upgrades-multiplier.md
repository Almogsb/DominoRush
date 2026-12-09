# ADR-0008: Progression model — Topple Charge, levels, capacity upgrades and the Topple Multiplier

- Status: Accepted (2026-12-09)
- Context: Phase 4 (spec sections 2.2-2.4, 6.4, 13.6) adds long-term progression to the core loop. It must reward
  qualifying TOPPLEs without making spam or one fixed habit dominant, stay server-authoritative, idempotent and
  revision checked, keep every value in versioned config, and keep saves and replays of Phases 1-3 working.

## Decision

1. **Progression state.** `PlayerState.Progression` gains `Charge`, `LifetimeCharge`, `ChargeSpent`,
   `CapacityUpgrades`, `CapacityGained`, `MultiplierBonusBasisPoints`, `PerfectClaims`, `PerfectGeneration` and
   `FrozenBank`, all `init` members with zero defaults, so older documents load unchanged (player document schema 3,
   migrated when read). Invariant: `Charge = LifetimeCharge - ChargeSpent`, nothing negative.
2. **Topple Charge (spec 2.4).** Earned only by a TOPPLE of at least `minimumQualifyingLength` (5) stones:
   `min(capPerTopple, completion + floor(sqrt(length) x lengthFactor) + comboTierPoints + min(chainDepth, chainDepthCap))`,
   computed with integers (`floor(sqrt(n) x f) = isqrt(f^2 x n)`). `comboTierPoints` adds the configured points of every
   paid combo's tier (Interactions count as tier 1; tiers above the list use its last value); `chainDepth` is the
   deepest reaction firing of the run. A claimed Perfect target and Legacy surplus add their Charge on top of the
   capped formula. v4: completion 5, length factor 2, chain depth cap 10, cap 50, tier points 1/2/3. The run records
   the whole breakdown (`progress.charge`); the preview shows the same breakdown for the sequence as it stands.
3. **Levels and unlocks (spec 2.2, 6.3).** `progression.levels` lists the lifetime Charge of each level (rising by one
   level at a time, strictly rising thresholds; v4: L2 40, L3 150, L4 350). The level is
   `max(level, levelFor(lifetimeCharge))` and changes only at a TOPPLE, so every PLACE of a sequence draws at one
   level. PLACE draws enabled stones with `unlockLevel <= level`; the chances are the weights of the drawable stones
   only. The validator requires a drawable stone at the starting level and refuses enabled stones above the highest
   level (they could never be drawn). Charge is not in the reward wallet.
4. **Capacity upgrades (spec 2.2, 2.3).** `POST /api/v1/upgrades/capacity` (Idempotency-Key, `expectedRevision`) spends
   `baseCost + upgrades x costIncrease` Charge (v4: 40, 60, 80, ...) for `step` turns of capacity (v4: 5) up to
   `turns.maxCapacity` (100). Regeneration is settled at the old capacity first; the new room is not filled, only
   regeneration fills it. Refusals change nothing: `422 NotEnoughCharge` (with price and balance),
   `422 CapacityAtMaximum`, `422 FeatureUnavailable` for a config without upgrades. Retries return the stored answer;
   the same key with another payload is `409`, a stale revision `409`.
5. **Capped Topple Multiplier (spec 6.4).** A progression value in basis points above x1.0. A qualifying TOPPLE pays
   `floor(own x bonus / 10000)` for each `eligibleRewardTypes` type (v4: Coins), where `own` is the sequence's own
   grants (Stone, Mystery, Combo, Reaction entries) only: the multiplier never multiplies itself, the Freeze bank,
   Legacy bonuses or the Perfect reward. It is two ledger entries per type (`sourceType: Multiplier`): the share of the
   guaranteed grants (guaranteed, so the preview is exact) and the rest (bonus). The value used is the one before this
   TOPPLE; afterwards a qualifying TOPPLE with at least one paid combo raises it by `stepBasisPoints` (v4: 200 = +2%)
   up to `maxBonusBasisPoints` (v4: 5000 = x1.5; validator: at most 10000). It never decreases in the prototype.
6. **One commit.** All progression of a TOPPLE is computed by `ProgressionStage` (shared by TOPPLE and the preview)
   from the sequence's frozen config, persisted in the run (`ToppleRun.Progress`, run schema 4) and applied by
   `ToppleCommit` in the same new state as the wallet, so it is granted exactly once and never without the reset.
   Stage grants are reserved below `caps.maxRewardEvents` (`ProgressionStage.MaxEntries`: 4 per reward type plus one
   per Legacy slot), so a reaction cap can never cut a progression grant; the validator includes the reserve.
7. **Hash and audit.** Runs of schema 4 hash with the `outcome-v4` form, which covers every progression field; older
   runs keep their v1-v3 forms and replay unchanged. The audit ledger captures `charge` (balance, lifetime, spent),
   `progression` (capacity bought, upgrades, multiplier, Perfect claims), `legacy` (rank per item) and `frozen`
   (bank per type) in `AuditBalances.Capture`; the verifier checks TOPPLE Charge against the run's award and every
   progression change against `run.progress`, a capacity upgrade (`Upgrade`) as exactly price-for-step with no new
   room filled, a loadout change (`Loadout`) as changing no balance, and PLACE as changing no progression.

## Consequences

- Charge rewards finishing a qualifying sequence (completion) more than its raw length (square root), so medium
  sequences progress fastest while long ones keep the rare combos and chains (economy report, INC-01).
- Spam below the qualifying length earns no Charge, multiplier, Perfect claim, Legacy item or Freeze payout.
- New economy values are config only; v1-v3 stay installed and immutable, v4 is active. Specs: CHG-01/02, LVL-01,
  UPG-01/02, MUL-01, PRV-03, DET-04, CFG-11, AUD-08, API-09, SEC-05.

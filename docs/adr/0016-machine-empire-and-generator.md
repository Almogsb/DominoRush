# ADR-0016: Domino Machine, Domino Empire and the procedural progression generator

- Status: Accepted (2026-12-08)
- Context: Continuation spec 8.1, 8.2 and 9 add two permanent progression tracks paid with Coins and a generator that
  keeps the Empire going after the hand-made content runs out. Costs must follow formulas, bonuses must have
  diminishing returns and hard caps, everything must be config driven, idempotent, ledgered and deterministic.

## Decision

1. **Machine tracks.** `machine.tracks` holds the six tracks (Capacity, StoneDiscovery, ChainMastery, LegacyVault,
   RewardEngine, ShieldCapacity). Each has `baseCost`, `growthBasisPoints` (15000 = x1.5), `maxLevel` and an `effect`
   of a known kind. Upgrading from level L costs `round(baseCost x growth^L)`, computed with `decimal` (basis-point
   factors are exact; rounding is half away from zero) and capped at 10^15 Coins, so there is no double drift.
2. **Diminishing returns with a hard cap.** An effect at level L is `min(cap, floor(maxValue x L / (L + halfLevel)))`:
   it reaches half of `maxValue` at `halfLevel` and flattens after it. The validator refuses a level that would add
   nothing, so each paid level is worth at least 1 and never more than the level before.
3. **One bonus function.** `MetaEffects.Compute(state, config)` sums Machine track effects (levels above `maxLevel`
   are ignored) and Empire unlocks, then clamps: ExtraChainReplays <= 2, ExtraLegacySlots <= 2, RewardBonus <= 5000 bp,
   DiscoveryLevels <= 5, ExtraShieldCapacity <= `battle.shield.cap - startMax` (0 without battles), each reaction bonus
   <= 50%. The validator bounds config caps by the same constants, so a valid config never relies on the clamp.
4. **Capacity is applied by the upgrade.** The TurnCapacity effect is not a bonus: the upgrade settles regeneration
   (`TurnMath.Regenerate`), raises `TurnWallet.Capacity` by the curve's step cut to `turns.maxCapacity`, and never
   fills the new room. No room left is `LimitReached`. It sits next to the Charge capacity upgrade (BALANCING B-08).
5. **Empire tiers raise level caps.** Of the two prestige options (raise caps or add a new set) we raise caps: a tier
   lists the buildings it uses and a `levelCap`; levels are never reset. A later tier must keep every building of the
   earlier one and may add buildings (tier II adds Legacy Temple and Chain Reactor, tier III Statues), and its cap and
   cost multiplier must rise. Building level L costs `round(baseCost x growth^L x worldCostMultiplier)`.
6. **Automatic prestige.** The build that brings the last building of the tier to the cap moves the Empire to the next
   tier and world in the same commit (`prestiged: true` in the answer). No separate intent is needed, nothing is lost
   and nothing can be skipped. Without a generator, the last hand-made tier stays complete (`complete: true`).
7. **Generator.** `ProgressionGenerator.Generate(rules, buildingIds, playerLevel, worldIndex, seed)` returns a world
   built only from configured pools: theme, palette variant, one building variant per building and a two-part name,
   chosen with SplitMix64 over `seed`, `worldIndex` and a salt (FNV-1a of the building id). No `Random`, no clock.
   `levelCap(w) = firstLevelCap + levelsPerWorld x w`; `costMultiplier(w) = round(base x growth^w x (1 + min(maxLevel
   Cost, levelCost x (playerLevel - 1))))`, bounded at x100,000. World w uses hand-made tier w while one exists and the
   generator after that; the validator checks that the first generated world continues the last tier (higher cap,
   costs never lower). A player's seed is FNV-1a of `empire|{playerId}`; the player's level when a world starts is
   stored (`EmpireState.WorldPlayerLevel`), so a world's costs never change while it is built.
8. **Prepared assets only.** Themes must be ones the renderer draws (meadow, golden-temple, frozen-kingdom,
   space-invasion, dragon-awakening); palette variants (day, dusk, night, festival) and building variants (classic,
   crystal, banner, lantern, mossy, royal) are the looks the Empire scene has prepared. Nothing is generated as art.
9. **Protocol.** `POST /api/v1/machine/upgrade {expectedRevision, trackId}` (operation `machine-upgrade`) and
   `POST /api/v1/empire/build {expectedRevision, buildingId}` (operation `empire-build`) run through
   `MetaMutation.ExecuteAsync`: Idempotency-Key, revision check, meta tick, one `Economy.Apply` debit with
   `MachineUpgrade` / `EmpireBuild`, commit with the stored answer. Errors: Validation (unknown id), FeatureUnavailable,
   LimitReached, NotReady (a building of a later tier), NotEnoughCurrency. `GET /api/v1/machine` and `/api/v1/empire`
   read the views; bootstrap carries them as `meta.machine` and `meta.empire`.

## Consequences

- The core consumes `MetaBonuses` (RewardBonusBasisPoints, ExtraChainReplays, DiscoveryLevels, ExtraLegacySlots,
  ReactionBonuses) in a later integration step; `BattleMath.MaxShields` already uses ExtraShieldCapacity.
- Generated worlds are infinite but bounded: costs saturate at the multiplier cap instead of overflowing.
- Config `v5` adds `machine`, `empire` and `generator`; older configs hide both screens.

# Domino Machine and Domino Empire

Permanent progression paid with Coins (continuation spec 8.1, 8.2) and the procedural worlds that keep the Empire
going (spec 9). Design decisions: [ADR-0016](adr/0016-machine-empire-and-generator.md).

## Domino Machine

Six tracks in `machine.tracks` (config `v5`). Upgrade from level L costs `round(baseCost x growth^L)` Coins; the effect
at level L is `min(cap, floor(maxValue x L / (L + halfLevel)))`.

| Track | Effect | Base cost | Growth | Max level | Effect by level (v5) |
|---|---|---|---|---|---|
| Capacity | +turn capacity (never above `turns.maxCapacity`) | 300 | x1.5 | 8 | 5, 10, 13, 16, 18, 20, 21, 22 |
| Stone Discovery | stones unlock N levels earlier | 800 | x2.0 | 3 | 1, 2, 3 |
| Chain Mastery | +N Chain replays | 2,000 | x2.5 | 2 | 1, 2 |
| Legacy Vault | +N Legacy slots | 1,500 | x2.5 | 2 | 1, 2 |
| Reward Engine | +TOPPLE Coins (basis points) | 400 | x1.4 | 10 | 4.54%, 8.33%, ... 25% |
| Shield Capacity | +N shields | 600 | x1.6 | 3 | 1, 2, 3 |

- Capacity: the upgrade settles regeneration first, raises capacity by the step (cut to the room left) and never
  fills the new room. At `turns.maxCapacity` the track answers `LimitReached` and shows "Turn capacity is at its
  maximum".
- Hard clamps in `MetaEffects.Compute`, whatever the config or save: Chain replays <= 2, Legacy slots <= 2, reward
  bonus <= 50%, discovery <= 5 levels, shields <= `battle.shield.cap - startMax`, reaction bonuses <= 50%.
- Machine Power = the sum of all track levels.

## Domino Empire

Buildings (`empire.buildings`) level up inside prestige tiers (`empire.tiers`). Building level L costs
`round(baseCost x growth^L x worldCostMultiplier)`.

| Tier | World (theme, palette, variant) | Buildings | Level cap | Cost multiplier |
|---|---|---|---|---|
| Empire I | Meadow Hamlet (meadow, day, classic) | Palace, Gardens, Bridges, Lightning Tower | 3 | x1.0 |
| Empire II | Golden Temple (golden-temple, festival, royal) | + Legacy Temple, Chain Reactor | 5 | x1.5 |
| Empire III | Frozen Kingdom (frozen-kingdom, night, crystal) | + Statues | 7 | x2.2 |
| Empire IV+ | Generated | all seven | 9, 11, 13, ... | x1.35 per world (+1% per player level, at most +30%) |

- **Prestige is automatic**: the build that brings the last building of the tier to its cap moves the Empire to the
  next tier and world in the same commit. Levels are kept; the next tier raises the cap.
- **Visual layers** (`empire.layers`): base (level 1), towers (2), statues (4), effects (6). The Empire screen draws
  each building with the layers it has reached; the world's theme and palette colour the scene.
- **Unlocks** (small and bounded): Lightning Tower level 3 +5% LightningStrike; Gardens level 4 +2% TOPPLE Coins;
  Chain Reactor level 5 (top of tier II) +1 Chain replay; Statues level 6 +5% FireBurst.
- Empire Prestige = the sum of all building levels.

## Procedural generator

`ProgressionGenerator.Generate(rules, buildingIds, playerLevel, worldIndex, seed)` is pure: the same input gives the
same world. It picks a theme, a palette variant, a building variant per building and a name ("Starlit Harbor") from
the configured pools with its own integer hash, and computes the level cap (next targets) and cost multiplier by
formula. A player's seed is a hash of the player id; the player level at the start of a world is stored, so a world's
costs never change while it is being built.

## API

| Call | Body | Answer |
|---|---|---|
| `POST /api/v1/machine/upgrade` | `{expectedRevision, trackId}` + Idempotency-Key | revision, level, coinsSpent, capacityGained, wallet, turnWallet, machine view |
| `POST /api/v1/empire/build` | `{expectedRevision, buildingId}` + Idempotency-Key | revision, level, coinsSpent, prestiged, tier, wallet, empire view |
| `GET /api/v1/machine`, `GET /api/v1/empire` | | the views (also in bootstrap as `meta.machine`, `meta.empire`) |

Errors: `400 ValidationFailed` (unknown track or building, missing field, extra field, no key), `409` revision or key
conflict, `422 NotEnoughCurrency`, `422 LimitReached` (maximum level, capacity at maximum, tier cap),
`422 NotReady` (building of a later tier), `422 FeatureUnavailable` (config without the section).

## Screens

- **Machine**: six paper cards with an icon, level pips, "bonus now → next level", and a leaf Upgrade button with the
  Coin cost; Machine Power in a wood pill. A badge on the tab counts affordable upgrades.
- **Empire**: candy ribbon with tier and world, Prestige and progress pills, a "Procedural world" pill for generated
  worlds, the canvas-drawn Empire (Canvas 2D, no assets; animated glows only while the screen is open and motion is
  allowed) and build cards with layers, unlock text and the Build button.
- `empire-lab.html` draws sample Empires (all themes and palettes) and the two screens with sample data, for screenshots.

## Tests

`tests/DominoRush.SpecRunner/Specs/MachineEmpireSpecs.cs`: MCH-01..09 (cost formula, max level, diminishing bonuses
and clamps, NotEnoughCurrency, idempotent replay, Capacity, audit, HTTP 200/422/400, config validation), EMP-01..03
(levels, costs and layers, bounded unlocks, automatic prestige keeping progress and continuing into generated worlds),
GEN-01..04 (determinism, variety, configured ids only, monotonic costs and targets).

## Balancing questions

| # | Question | Default chosen | Where |
|---|---|---|---|
| M-01 | Machine track base costs and growth | 300-2,000 Coins, x1.4-x2.5 | `machine.tracks[*]` |
| M-02 | Machine track maximum levels and caps | Capacity +22 (cap 30), Discovery 3, Chain 2, Legacy 2, Reward +25%, Shields +3 | `machine.tracks[*].effect` |
| M-03 | Should Machine Capacity and the Charge capacity upgrade share `turns.maxCapacity` (100)? | Yes, both stop at 100 | `turns.maxCapacity` |
| M-04 | Building costs and growth | 150-400 Coins, x1.3-x1.4 per level | `empire.buildings[*]` |
| M-05 | Tier caps and multipliers | 3 / 5 / 7, x1.0 / x1.5 / x2.2 | `empire.tiers[*]` |
| M-06 | Which buildings unlock bonuses, and how much | Lightning Tower +5% Lightning, Gardens +2% Coins, Chain Reactor +1 replay, Statues +5% Fire | `empire.buildings[*].unlock` |
| M-07 | Generated world growth | cap +2 levels per world, costs x1.35 per world, +1% per player level (at most +30%) | `generator` |
| M-08 | Prestige: automatic or by an explicit intent? | Automatic on the completing build | ADR-0016 |
| M-09 | Machine Chain Mastery plus Chain Reactor exceed the replay clamp (2 + 1 > 2): keep the clamp or lower Chain Mastery to 1? | Clamp at 2 | `MetaEffects` |

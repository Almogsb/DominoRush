# Game rules implemented in Phases 1 to 4

All numbers are prototype values, not final balance. `config/game-config.v18.json` is the active version (`v17` and older stay installed for replays and rollback).

## Domino Rush 2.0: the endless line (v15, bets and three new stones in v16, growing bet ladder in v17, tuned stone effects in v18)

`core.mode: line` replaces the build-then-topple console for new and empty-sequence players. One `STRIKE` draws hidden
tiles from a server-seeded stream, matches either end of a tile against the open pip and dollies the camera forward. A
matching tile grows the streak; a mismatch ends the run but keeps everything already granted. v16 adds the bet chip:
x1/x2/x3/x5. An xN STRIKE costs N turns and still reveals ONE stone (plus that stone's own reactions); every currency
payout of that stone is multiplied by N, while tokens, shields and line state are not. Example: a Gold stone worth 20
Coins pays 200 at x10. The levels shown in `line.bets` follow the current turn count: they grow as turns grow and shrink
to the affordable levels when turns are low (x1/x2/x3 at 3 turns, x1/x2/x3/x5 at 5 turns). v15 stays installed and is
x1 only. The dev sandbox extends the base ladder to x1/x2/x3/x5/x8/x10.

**v17 grows the ladder with turns.** `line.betGrowth: true` makes `line.bets` the base levels: each one repeats in
every decade (x10, x20, x30, x50, x100, ...) while a STRIKE with it is affordable (`level x knockCostTurns <= turns`).
v17 at 12 turns offers x1..x10, at 100 turns x1..x100, at 10,000 turns x1..x10,000 (17 levels), and the top level keeps
growing with the wallet; the dev ladder also keeps its x8 family (x8, x80, x800 ...). A knock accepts a base level times
a power of ten (x4 and x15 are never legal) and charges `bet x knockCostTurns` turns. v16 has no `betGrowth` and stays
frozen at its fixed x1/x2/x3/x5 list. See ADR-0045.

**v18 tunes the ability stones and line payouts.** `line.effects` sets Echo +2 at 75% (two extra stream tiles), Bomb +2 at
65% (two forced-match tiles), Chain +2 at 70% (replays up to two earlier matched tiles), the Key bridge at 75%, Fire
arming a forced match on the next primary stone instead of queueing two reaction tiles, and 3 Rocco saves per run (the
first 3 mismatches are caught as `GraceSave` with no payout and the run continues; the fourth breaks). Every ability
weight is raised over v16 while the line still totals 100 (Gold 20, Gem 7, Mystery 10, Wild 12, Fire 10, Chain 5,
Attack 5, Shield 5, Key 9, Echo +2 7, Bomb 5, Skip 5); the streak multiplier step rises to 0.17, Value Run 3/5 pays
12/30 coins (+1 gem at 5), Reaction Duo 15 coins, Mystery streak 1,500 bp with cap 3,000. A 10,000-knock simulation
reaches 5+ stones in 83.4% of runs at about 21 coin-equivalent per knock. v17 stays frozen with the growing bet ladder
and v16 with its fixed x1/x2/x3/x5 list. See ADR-0046.

| Rule | v18 value |
|---|---|
| Bets | `line.bets: [1, 2, 3, 5]` + `line.betGrowth: true`: base levels repeat every decade while affordable (10,000 turns unlock x1..x10,000); xN costs N turns, reveals ONE stone and pays Nֳ— that stone's x1 value; v16 is frozen at the fixed x1/x2/x3/x5 list; v15 is x1 only; dev ladder seeds `[1,2,3,5,8,10]` |
| Edge values | 3 pips (`0..2`) + Wild; auto-oriented so a matching end faces the chain |
| Match rate | about 58% (target band 55-65%) |
| Streak multiplier | `min(5.0, 1 + 0.17 x floor(sqrt(streak)))`; resets on a break (v16/v17: 0.15) |
| Stones | Gold 20, Gem 7, Mystery 10, Wild 12, Fire 10, Chain 5, Attack 5, Shield 5, Key 9, Echo +2 7, Bomb 5, Skip 5 (v16/v17: 36/14/9/5/7/4/4/4/4/5/4/4; v15: 42/16/10/6/8/5/4/4/5) |
| Families | Value 27, Reaction 22, Bridge/Save 26, Trigger/Defense 20, Mystery 10 (v16/v17: 59/20/13/8) |
| Rocco saves | 3 per run (`line.effects.graceSaves`): the first 3 mismatches are revealed as `GraceSave` with no payout/streak/pip change and the run continues; the 4th mismatch breaks (v16/v17: 0) |
| Echo +2 (v18, Reaction) | matched non-replay Echo queues 2 extra stream tiles at 75% share; they can break like Fire (v16/v17: +3 at 50%) |
| Bomb (v16, Reaction) | matched non-replay Bomb queues 2 extra stream tiles at 65% share (v18; 50% in v16/v17) that always count as matched, keep the open pip, never break and count streak |
| Skip (v16, Save) | matched non-replay Skip arms one save: the next mismatch is revealed as `SkipSave` with no payout, no streak or pip change, and the run continues; the save is consumed |
| Key bridge | a matched non-replay Key arms `KeyArmed`; the next non-replay mismatch counts as matched at its 75% share (v18; 50% in v16/v17), the far edge becomes the open pip and the Key is consumed (Key takes precedence over Skip) |
| Patterns | Value Run 3/5 = 12/30 Coins (+1 Gem at 5), Perfect Line 5/10, Reaction Duo 15 Coins, Armed Run, Mystery at run end (streak +1,500 bp, cap 3,000 Coins in v18; v16/v17: cap 2,500 and x5 v15) |
| Tokens / shields | at most 1 each per knock; no time regeneration in line mode; never multiplied by the bet |
| Armed attack | fires at run end and brings one raid token if the player has none; a second Attack tile pays its overflow Coins ֳ— the bet |

v16 is calibrated as v15 with every non-line Coin and Gem price or flow multiplied by 5 (tower upgrade, tribute and daily
floor, Machine and Empire base costs, level-up and season rewards, attack rewards, shield overflow, defender caps, rival
purses, daily gifts, Gem packs, side-game top-tier bonus, Blueprint gem grants and legacy combo rewards); line payout
primitives (stone base rewards, Mystery ranges, Value Run steps, Reaction Duo, `chargeOverflowCoins`, tokens, shields,
safety caps) are unchanged, so an x5 press has v15's purchasing power and an x1 press has one fifth. See ADR-0044.

The attack side game prefers real rivals and falls back to labelled practice rivals when nobody real is online, so solo
and offline play can still raid. The attacker picks one of the three visible tower zones; timing reuses the
Stoke bar (`StokeMath.ZoneFor`), and an Elo rating (start 1000, K 24) moves on every attack. Tower tribute is looted,
never the defender's main wallet; the owner upgrades, repairs and collects it. See `LIN-01..18` and `TWR-01`.

The v14 sequence core remains installed and frozen: v14 sequences and replays keep their values.

`config/game-config.v15.json` is the previous active version. The sections up to "Config versions" describe Phases 1 to 4 with the v4 values. v5 adds endless levels, Legacy cards and the portrait screen; v6 adds level-up rewards, stone tiers and higher Machine caps; v7 removes the turn-capacity ceiling; v8 adds live event windows; v9 adds a disabled Splitter MVP; v10 raises the per-run sequence safety bound from 2,000 to 10,000 stones; v11 adds the Merge Island side-game event; v12 and v13 add the Stoke bar and Blueprints; v14 makes each spark produce one item; v15 introduces the endless line core (ADR-0041); v16 adds bets and the Echo, Bomb and Skip stones (ADR-0044). Their defaults are in `docs/DECISIONS_AND_ASSUMPTIONS.md` and `docs/BALANCING_TODO.md`.

These versions stay installed so that sequences and replays started with them keep their values (ADR-0006):
- `game-config.v1.json`: no Wild, no combos; Gold 70, Gem 20, Mystery 10.
- `game-config.v2.json`: combos and Wild, no reactions; Gold 64, Gem 18, Mystery 10, Wild 8.
- `game-config.v3.json`: Fire, Lightning and Chain, no progression.

## Turns

| Rule | v3 value |
|---|---:|
| Regeneration | 1 turn per 180 s |
| Starting capacity / starting turns | 30 / 30 |
| Maximum capacity (for future upgrades) | 100 |
| PLACE cost | 1 (validator enforces exactly 1) |
| TOPPLE cost | 0 (validator enforces 0) |

- `newTurns = floor(elapsed / interval)`; the anchor `lastRegenerationAt` moves by whole intervals only (no drift).
- Capacity is the regeneration target, not a hard cap: a bonus (daily gift, Gem pack, quest or dev grant) adds its turns in full and may leave the wallet above capacity. Free regeneration adds only while below capacity and never reduces a bonus balance; `nextTurnAt` is null at or above capacity.
- A clock that moves backwards gives no credit and changes nothing.
- Regeneration is computed when read and persisted only by a mutation.

## Stones (v3 catalog)

| Stone | Weight | Unlock level | Fixed at PLACE | Resolved at TOPPLE |
|---|---:|---:|---|---|
| Gold | 55 | 1 | 10 Coins (guaranteed) | - |
| Gem | 16 | 1 | 1 Gem (guaranteed) | - |
| Mystery | 9 | 1 | Pool `mystery-basic` (visible), hidden token (server-only) | 15-40 Coins (weight 65) or 1-3 Gems (weight 35) |
| Wild | 6 | 1 | 5 Coins (guaranteed) | Counts as the stone type that gives the most combo value (see Wild) |
| Fire | 6 | 1 | 5 Coins (guaranteed); burns its Gold, Gem and Wild neighbours | Burn strength 50-150% (see Chain reactions) |
| Lightning | 5 | 1 | 5 Coins (guaranteed); strikes the 2 nearest Gold or Gem stones within 3 places (guaranteed) | - |
| Chain | 3 | 1 | 5 Coins (guaranteed); replays the 3 stones before it | Replayed Mystery outcomes |

- The draw considers enabled stones with `unlockLevel <= level` and an ability implemented by this build. Candidates are ordered by id, and the pick is unbiased and weighted.
- A stone's properties are copied into the sequence when it is placed, so later config changes cannot alter it.

## PLACE

Consumes exactly one turn and appends exactly one stone at the next position. It is rejected without any state change when:

- no turn is available (`422 NoTurnsAvailable`, with `nextTurnAt`);
- the sequence already holds 500 stones (`422 SequenceFull`).

**HOLD FOR AUTO.** Holding the PLACE button (or Space or Enter on it) for 1 second switches it to AUTO: it reads STOP and keeps sending ordinary PLACE intents, one every 250 ms and never two at once, until it is pressed again or the player presses anywhere else on the screen (or Escape). AUTO also ends on no turns, a full sequence, TOPPLE, a hidden tab, an open sheet, and a PLACE that still fails after quiet resends with the same key. A Perfect target that becomes claimable does not stop it: the Perfect rail and TOPPLE flash gold. Each stone is still one PLACE that costs one turn and is decided by the server (ADR-0015).

## TOPPLE

- Free. Allowed from 1 stone.
- Sequences of at least 5 stones are marked `isQualifying`, which is used by Charge and Perfect Topple from Phase 4.
- Grants every base reward, every combo, every reaction and every resolved Mystery outcome once, in the section 4.3 order:
  1. Mystery resolution.
  2. Each stone's own activation, left to right: its base rewards, its Mystery outcome, and for Fire, Lightning and Chain its firing.
  3. Collection, Streak and Interaction combos.
  4. The FIFO queue of reaction effects.

  The sequence is consumed and a new empty sequence starts in the same commit.
- The result (ledger, Mystery reveals, combos, Wild choices, reactions, timeline, outcome hash) is saved before the client sees it and can be replayed any number of times without granting again.

## Combos (v2 and v3)

Combos depend only on the stone types fixed at PLACE, so they are known before TOPPLE and count as guaranteed. A combo is paid on the stone that completes it (its anchor). Details and the reasons behind them: ADR-0005.

| Combo | Family | Rule | Pays (count: reward) |
|---|---|---|---|
| Gold collector | Collection | Gold stones anywhere in the sequence | 10: 10 Coins, 20: 30 Coins, 40: 80 Coins |
| Gem collector | Collection | Gem stones anywhere | 4: 1 Gem, 8: 2 Gems, 15: 5 Gems |
| Mystery hoard | Collection | Mystery stones anywhere | 3: 15 Coins, 6: 30 Coins + 1 Gem |
| Gold streak | Streak | Gold stones in a row | 3: 5 Coins, 5: 15 Coins, 8: 40 Coins |
| Gem streak | Streak | Gem stones in a row | 2: 1 Gem, 3: 2 Gems, 4: 4 Gems |
| Gem sandwich | Interaction | Gold, Gem, Gold next to each other (this order) | 5 Coins per match |
| Mystery pair | Interaction | Two Mystery stones next to each other | 12 Coins per match |

- A Collection pays its highest tier reached, once per TOPPLE. Every separate Streak run pays its own highest tier. Every matching Interaction window pays, and windows may share stones.
- With 25 stones combos add about 35% to the base value in v2 (Gems valued at 20 Coins; dev simulator, seed 1).

## Chain reactions (v3)

Fire, Lightning and Chain fire when their stone falls. Their effects run after the combos, in first-in, first-out order. Every effect grants new rewards on its target and never takes anything back. Details and the reasons behind them: ADR-0007.

| Stone | Reaches | Grants on each target | Known before TOPPLE |
|---|---|---|---|
| Fire | Every Gold, Gem or Wild stone 1 place away | 50-150% of its base rewards. The strength is drawn at TOPPLE, once per firing, and every target of that firing gets the same strength | The range only (Possible bonus) |
| Lightning | The 2 nearest Gold or Gem stones within 3 places, left first at equal distance | 100% of its base rewards again | Yes (Guaranteed) |
| Chain | The 3 stones before it, nearest first | Its base rewards again, its revealed Mystery outcome again, and a replayed Fire, Lightning or Chain fires again one level deeper | Base rewards yes, Mystery outcomes no |

- Scaled amounts are rounded down, and never below 1.
- Caps per TOPPLE: depth 20, 1,000 ability executions and 4,000 reward events (see ADR-0007 for why 4,000).
  - At a cap, the remaining effects are not created and everything already granted stays.
  - The run is marked `safetyLimitReached` when a cap actually stops something, and the preview warns beforehand.
- With 25 stones v3 pays about 306 Coins per TOPPLE on average: reactions add about 28% and combos about 23% of the base value. The deepest chain in the simulation was 3 levels (dev simulator, seed 1).

## Wild

- A Wild stone counts, for Streak and Interaction combos only, as the stone type that gives the sequence the highest total combo value (Gems valued at 20 Coins), or as nothing when no type adds value. It never counts towards a Collection.
- Ties: the earliest Wild decides first and prefers nothing, then the type of the Streak/Interaction rule with the lowest priority (then rule id, then stone id).
- The choice of every Wild is shown in the preview and in the TOPPLE summary, and it is sealed in the outcome hash.

## Preview

- **Guaranteed**: base rewards plus every combo already achieved and every fixed reaction grant (Lightning, replayed base rewards), with each combo and reaction stone listed. TOPPLE grants exactly this plus the Mystery results and the Fire strengths (`PRV-01`, `PRV-02`).
- **Possible bonus**: Mystery stones with their ranges (always positive), Fire bursts as a range, Mystery outcomes that a Chain will replay, and the next tier each Collection and the trailing Streak are building towards. None of these is a promise.

## Mystery contract

Mystery outcomes are grants only: both bounds of every outcome must be greater than 0, the pool must not be empty, and the reward type must be configured. The preview lists Mystery as **Possible bonus** with its ranges and never as guaranteed. The resolved totals are never below the guaranteed preview (`MYS-04`).

## Animation

The server returns one canonical timeline in integer milliseconds:

- Stone interval: `clamp(4500 / stones, 8, 450)` ms.
- Fall: 300 ms. Reward reveal: 220 ms after each fall. Combo banner and combo rewards: 200 ms after the reward of the stone that completes the combo.
- A reaction firing and its rewards: 180 ms after what set it off (its stone's reward, or the Chain replay that re-activated it).
- Summary: 600 ms after the last reveal.

The browser presents that timeline. It adds a camera reveal, the stones' visual powers, beams from each reaction to its targets, one banner at a time for combos and for chains two or more levels deep, and a finale, all timed from the visual theme. It offers **Normal**, **Fast** (40% of the Normal duration) and **Skip** (summary at once; the default when `prefers-reduced-motion` is set). The mode never changes the outcome or the rewards shown. See [VISUAL_ARCHITECTURE.md](VISUAL_ARCHITECTURE.md).

## Side games (v11+)

A side game is a temporary event with its own turn wallet and progress. The first is **Merge Island**
(48 h to 60 d windows are supported by config; v11 runs a two-month event):

- A qualifying TOPPLE grants `sideTurnsPerQualifyingTopple` side turns (5 in v11), capped per event
  (`maxSideTurnsPerEvent`, 500). Starting side turns are 10.
- The player may also exchange Domino turns for side turns; v11 exchanges 1:1.
- `spawn` costs one side turn and places one tier-1 piece (`spawnPerAction`, 1 in v14).
- `merge` is free and combines two equal pieces into the next tier; the merged piece lands in the cell you drop it on. Tier 2..13 pay the configured
  Domino turns (1, 1, 2, 3, 5, 8, 13, 21, 34, 55, 89, 144); reaching tier 13 pays a 500-turn bonus
  and completes the run.
- Side turns are event-scoped and do not regenerate. The board is deterministic: no randomness,
  and the server owns every result. `docs/SIDE_GAMES_AND_EVENTS.md` is the full envelope and roadmap.

## Config versions

A balance change is a new file and version (for example `game-config.v5.json`). A version that sequences were already built with must not be edited in place: the server refuses to start and says so. Started sequences finish with the exact values they were built with (ADR-0006). Try values first in the dev sandbox (`run-dev-server.cmd`).

## Phase 4: progression (config v4; v14 active)

Phase 4 implements Topple Charge, levels and unlocks, capacity upgrades, Perfect Topple, Legacy items, the Freeze, Magnet and Legacy stones and the Topple Multiplier. `config/game-config.v14.json` (v4 plus endless progression, level-up/tier values, unbounded turns, event windows, the Splitter MVP, the raised sequence safety bound, the Merge Island side game, Stoke/Blueprints and one item per spark) is the active version; v1 to v13 stay installed and unchanged. With v14 the flags `toppleCharge`, `perfectTopple`, `legacy`, `capacityUpgrades` and `toppleMultiplier` are `true`. Reasons and details: ADR-0008, ADR-0009, ADR-0010, ADR-0015, ADR-0019, ADR-0020, ADR-0027, ADR-0031, ADR-0032 and ADR-0038. Balance evidence: [economy-report.md](economy-report.md).

### Only a qualifying TOPPLE progresses

A TOPPLE of at least 5 stones (`sequence.minimumQualifyingLength`) earns Charge, can claim the Perfect target, reveals Legacy items, pays the Freeze bank, Golden and Lucky Legacy bonuses and the multiplier, and can raise the multiplier. A shorter TOPPLE still grants its stones, combos and reactions, and changes no progression. Reaction boosts and draw weights of equipped items always apply.

### Topple Charge (spec 2.4)

`Charge = min(50, 5 + floor(sqrt(length) x 2) + combo tier points + min(chain depth, 10))`, plus the Perfect target's Charge (10) when claimed and 8 per Legacy item that is already at its highest rank. Combo tier points: 1, 2 and 3 for a paid combo of tier 1, 2 and 3 (Interactions count as tier 1). Chain depth: the deepest reaction firing of the run.

| Stones | Charge without combos or chains |
|---:|---:|
| 1-4 | 0 |
| 5 | 9 |
| 10 | 11 |
| 25 | 15 |
| 50 | 19 |
| 100 | 25 |

Charge is a progression balance, not a reward in the wallet. Lifetime Charge decides the level; Charge spent on upgrades never lowers it.

### Levels and unlocks

| Level | Lifetime Charge | Unlocks |
|---:|---:|---|
| 1 | 0 | Gold, Gem, Mystery, Wild, Fire, Lightning, Chain |
| 2 | 40 | Legacy |
| 3 | 150 | Freeze |
| 4 | 350 | Magnet |

The level changes only at a TOPPLE, so every stone of a sequence is drawn at one level. PLACE draws the enabled stones of the level with the chance weight / sum of the drawable weights.

### v4 stone catalog

| Stone | Weight | Unlock | Base reward | Ability |
|---|---:|---:|---|---|
| Gold | 50 | 1 | 10 Coins | - |
| Gem | 15 | 1 | 1 Gem | - |
| Mystery | 8 | 1 | - | 15-40 Coins or 1-3 Gems at TOPPLE |
| Wild | 6 | 1 | 5 Coins | counts as the best stone type for Streaks and Interactions |
| Fire | 6 | 1 | 5 Coins | burns neighbours (radius 1) for 50-150% of their base rewards |
| Lightning | 5 | 1 | 5 Coins | strikes the 2 nearest Gold/Gem within 3 for +100% |
| Chain | 3 | 1 | 5 Coins | replays the 2 stones before it |
| Legacy | 3 | 2 | 5 Coins | reveals a Legacy item at a qualifying TOPPLE |
| Freeze | 3 | 3 | 5 Coins | banks 15 Coins for the next qualifying TOPPLE (bank at most 45) |
| Magnet | 3 | 4 | 5 Coins | copies 50% of what its Gold, Gem or Mystery neighbours (radius 1) grant on their own fall |

Combos are those of v2 and v3.

### Capacity upgrades

`POST /api/v1/upgrades/capacity` spends 40, 60, 80, ... Charge (base 40, +20 per upgrade) for +5 capacity, up to 100 (14 upgrades, 2,380 Charge in total). Turns regenerated so far are settled at the old capacity first; the new room fills only by regeneration (one turn per 180 s). Not enough Charge or the maximum capacity: `422`, nothing changes.

### Perfect Topple

One persisted target at a time, drawn by weight from the templates the player can meet at their level: gold-rush (8 Gold, 15+ stones, weight 3), gem-trio (3 Gems, 12+ stones, weight 3), twin-fire (2 Fire in a row, weight 1), rainbow (5 different stone types, weight 2), cold-pair (2 Freeze, 10+ stones, level 3+, weight 1), magnet-field (2 Magnet, 10+ stones, level 4+, weight 1). A qualifying TOPPLE that meets it pays 30 Coins and 10 Charge once and draws the next target; otherwise the target stays (it never expires). The preview shows its progress.

### Legacy items and loadout

| Item | Rarity | Max rank | Effect per rank | Drop weight |
|---|---|---:|---|---:|
| Golden Legacy | Rare | 3 | +5% of the base Coins, at most 20 Coins | 30 |
| Lightning Legacy | Rare | 2 | Lightning +25 percentage points | 20 |
| Wild Legacy | Uncommon | 3 | Wild draw weight +1 | 20 |
| Chain Legacy | Epic | 1 | Chain replays 1 more stone (never more than 3) | 10 |
| Lucky Legacy | Rare | 3 | 10% chance of one extra Mystery outcome | 20 |

Three slots. New items fill free slots. The loadout can change (`PUT /api/v1/legacy-loadout`) only while the sequence is empty; the first PLACE locks it, with its ranks, for the whole sequence. A drop of an item at its highest rank gives 8 Charge instead.

### Topple Multiplier

Starts at x1.00, +2% per qualifying TOPPLE with at least one paid combo, at most x1.50; it never decreases. It applies to Coins only, with the value from before the TOPPLE, as `floor(own Coins x bonus)` where own Coins are the sequence's Stone, Mystery, Combo and Reaction Coins; it never multiplies itself, the Freeze bank, Legacy bonuses or the Perfect reward.

### Preview and animation

The preview adds what a TOPPLE now would earn: the exact Charge breakdown, the Freeze payout, Golden Legacy bonus, Perfect reward and multiplier share (all included in Guaranteed), and as possible bonuses the Lucky chance, Legacy drops and Mystery copies of a Magnet. After the last stone the TOPPLE animation shows one banner per progression source (Freeze, each Legacy item, Perfect, multiplier, 300 ms each) and then the Charge award; a Legacy stone reveals its item when it falls.

## Endless progression and Legacy cards (config v5, ADR-0015)

Nothing in v5 has a last level. Every step still costs more, or adds a little less, than the one before.

- **Levels.** After level 4 (350 lifetime Charge) each level needs 100 more Charge than the step before: level 5 at 650, 6 at 1,050, 7 at 1,550, ... (`progression.levelCurve`: 300, +100).
- **Topple Multiplier.** The cap is x1.50 at level 1 and rises by 1% per level (x1.53 at level 4, x2.49 at level 100; `multiplier.maxBonusPerLevelBasisPoints` 100). The multiplier still rises +2% per qualifying TOPPLE with a combo, up to the cap of the level the TOPPLE reaches, and never decreases.
- **Turn capacity.** From v7 there is no ceiling: capacity upgrades continue without end, each costing 20 Charge more than the last. Turns also regenerate without end; capacity is only how many can be banked by regeneration. Bonus turns from gifts, packs or quests may exceed it, and free regeneration resumes only once the wallet falls below capacity (ADR-0033). From v10 the per-run sequence safety bound is 10,000 stones (an engine limit, not an economy limit).
- **Legacy cards.** A card helps only while it is in one of the 3 slots (the first PLACE locks them). A Legacy stone in a qualifying TOPPLE reveals a card: a new card at level 1, or a copy of one you own. Level L needs L copies for level L+1, and the copies are used up. Levels never end, and copies never become Charge.
- **Level-up rewards (v6, ADR-0019).** Reaching level L pays 100 + 50 x (L - 1) Coins and 2 Gems, once, in the TOPPLE that reaches it (level 2: 150 Coins, level 100: 5,050 Coins), and refills the turns to capacity. A TOPPLE that crosses several levels pays each of them.
- **Stone tiers (v6, ADR-0019).** Every 5 levels the stones reach the next tier (tier 2 at level 6, tier 3 at level 11, ...). Each tier above 1 adds 10% of the sequence's own Coins at every TOPPLE, shown as a "Stone tier" bonus. The Level sheet shows the next levels as a road with their rewards and tiers.
- **Machine (v6).** Capacity continues to level 40 and Reward Engine to level 60, with costs growing x1.5 and x1.4 per level.

| Card | Per level, up to its full-strength level | Full-strength level | Ceiling (never reached) | Drop weight |
|---|---|---:|---|---:|
| Golden Legacy | +5% of the base Coins, at most +20 Coins | 3 | 30%, 120 Coins | 30 |
| Lightning Legacy | Lightning +25 percentage points | 2 | +100 points | 20 |
| Wild Legacy | Wild draw weight +1 | 3 | +6 | 20 |
| Chain Legacy | Chain draw weight +1 | 3 | +6 | 10 |
| Lucky Legacy | 10% chance of one extra Mystery outcome | 3 | 60% | 20 |

After the full-strength level a card still grows: at level L it gives `perLevel x full x (2 - full / L)`, for example Golden 15% at level 3, 18% at level 4, 22% at level 6 and 29% at level 100. The Cards sheet shows each card's level, its copies towards the next level and what the next level gives.

The game screen is one portrait phone screen without scrolling: the HUD at the top, the scene in the middle, PLACE and TOPPLE at the bottom, the game panels (Level, Cards, Perfect, Bonus, Replay, Settings) on the left rail and the feature screens on the right rail, each opening as a sheet.

## Not in the prototype

These are outside the MVP (spec sections 1.5 and 14): Splitter and branching tracks, quests, seasons, groups and other social systems, events, the skill-based side game, real-money purchases and ads.

Feature flags in `/api/v1/bootstrap`:
- `combos` is `true` when the active config has combos.
- `chainReactions` is `true` when the active config can draw Fire, Lightning or Chain.
- The Phase 4 flags are listed at the start of the Phase 4 section.

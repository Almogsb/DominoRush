# Async battles, economy and progression: gap analysis and plan

Status: step 1 of `ASYNC_BATTLES_AND_PROGRESSION_SPEC.md` (the continuation spec), written before any code change.
Open balancing questions are in [BALANCING_TODO.md](BALANCING_TODO.md).

## 1. What exists today (Phases 1-6)

| Area | Existing implementation | Reused for |
|---|---|---|
| Core loop | PLACE (1 turn, server draw), TOPPLE (free, pure resolver, persisted run, rewards once), NORMAL/FAST/SKIP never change results | ATTACK and SHIELD stones plug into the same draw and resolution |
| Stone powers | Base, Mystery (always positive), Wild, Fire, Lightning, Chain (re-triggers), Magnet, Freeze, Legacy | Chain re-triggers count toward the attack multiplier |
| Combos | Collection, Streak, Interaction rules in config | The attack multiplier follows the same count/streak idea |
| Progression | Charge, levels, Charge capacity upgrade, Topple Multiplier, Perfect Topple, Legacy loadout, Freeze bank | Kept unchanged; Machine and Empire are added next to it |
| Economy | Coins and Gems in one wallet; per-run reward ledger; hash-chained audit with before/after balances | The audit becomes the integrity check of the new currency ledger |
| Persistence | File store, compare-and-swap saves, idempotency per player, versioned immutable configs with snapshots | Every new mutation uses the same idempotent, revision-checked protocol |
| Players | `local` (one player), `dev-users` and `jwt` (many players), `IPlayerDirectory` | Attack targets and leaderboards |
| Presentation | Director, cues, camera, effects, particles, Canvas 2D renderer, visual theme, sound | New cues for attack, shield and the timing game |
| Dev tools | Dev sandbox with its own config, odds panel, simulation | New parameters are edited there like the existing ones |

## 2. Gap list against the continuation spec

| Spec | Gap | Size |
|---|---|---|
| 5 Economy | No single currency ledger for non-TOPPLE changes; Coins and Gems have no sinks; no Gem packs or Gem turns | M |
| 2 ATTACK/SHIELD | New abilities, stones, multiplier table (count, consecutive, Chain re-triggers, cap), shield grants with capacity and overflow Coins | M |
| 3 Attacks | Attack charges, target selection (random eligible, revenge; cooldown, level range, no self), `AttackSession` with shield snapshot, charge lock, seed and multiplier; transactional defender impact; attack log | L |
| 4 Timing game | Seeded marker, zones, server-side zone computation, anti-cheat (expiry, single use, impossible timings, PERFECT-rate statistics), timeout resolves as MISS | M |
| 6 Daily gift | Daily claim with reset hour, 7-day cycle, grace days, monthly login collection | M |
| 8.1 Machine | Six upgrade tracks with `baseCost x growth^level` Coin costs, diminishing bonuses and caps | M |
| 8.2 Empire | Buildings with levels and visual layers, small bounded unlocks, prestige tiers | M |
| 7 Seasons | Season files, collection, generated quests (daily/weekly/monthly), reward track, leaderboard, completion reward, relics, monthly reset | L |
| 9 Generator | Deterministic `ProgressionGenerator(playerLevel, worldIndex, seed)` for worlds, targets, costs and visual variants | M |
| 10 Notifications | In-app queue with per-type and per-day caps, quiet hours, break reminder | S |
| 11 API | `/attack/start`, `/attack/submit`, `/attack/log`, `/daily/claim`, `/season/current`, `/season/quest/claim`, `/machine/upgrade`, `/empire/build`, plus Gem packs and notifications | M |
| Graphics | Stones are flat cards; the field around the track is empty; no attack, shield, timing, daily, machine, empire or season visuals | L |

## 3. Decisions (recorded in DECISIONS_AND_ASSUMPTIONS.md)

1. **Scope.** The continuation spec is the product owner's extension of the MVP. It supersedes the MVP exclusions of quests, seasons, the skill mini-game and one-sided attacks. Real-money purchases, ads, public hosting, chat and a friends graph stay out: Gem purchases are a stub, and "friend" targets wait for an approved social graph.
2. **Practice rivals.** In the single-player `local` mode there is nobody to attack, so the server simulates rival defenders from config (deterministic per player and day). In `dev-users`/`jwt` real players are the targets, and rivals fill in when too few players are eligible. A rival never touches a real player's state.
3. **One currency ledger.** Every Coin and Gem change, including TOPPLE, attacks, defender loss, daily gifts, upgrades, buildings, packs and quests, is a `CurrencyTransaction` (currency, amount, reason, source, idempotency key) committed with the wallet change. The audit verifies, for every commit, that the wallet moved exactly by the ledger.
4. **Charge stays.** Charge keeps driving levels and the existing capacity upgrade. Coins are the spend currency of the Machine and the Empire, as the spec asks.
5. **Configs.** Config `v5` adds the new stones and sections; sequences started on `v4` finish on `v4` (no battle grants). Seasons live in `config/seasons/*.json`. The dev sandbox config gets the new sections without changing the existing values.
6. **Shields.** The shield count snapshotted at attack start sets the multiplier reduction. Shields are consumed at resolution under the defender's lock, at most the shields left, and only once per session, so a shield can never be consumed twice.
7. **Timing.** The server derives the marker parameters from the session seed and sends them, so the client can draw the marker. The client sends only the elapsed tap time; the server recomputes position and zone. It refuses expired, replayed, too-fast or late inputs, and taps later than the server has observed. PERFECT rates are recorded and flagged above a configured rate. A session nobody finishes resolves as MISS after its timeout, so a charge is never lost without a result.
8. **Leaderboards** are computed on read from the player store (pilot scale). A database adapter later turns this into an indexed query (ADR-0011).
9. **Season scoring** is quest-based with uniform targets, so it does not scale with Machine power.
10. **Notifications** are in-app only (push needs approved services). Caps and quiet hours come from config; the break reminder is a client timer set from config.
11. **Graphics** stay procedural Canvas 2D with no new assets: 3D domino bodies (sides, bevels, gloss, contact shadows), a decorated environment that shows the player's Empire, season palettes, richer particles, and new visuals for the attack, shield, timing game, daily gift, Machine, Empire and season screens.

## 4. Plan and order

The spec's 12 steps are kept. They run as parallel tracks on a shared foundation, so the preview server (port 5085) shows each finished step:

| Track | Steps | Owner |
|---|---|---|
| Foundation | State containers, config `v5` skeleton with validation hooks, currency ledger with audit invariant, shared meta-mutation protocol, API and screen scaffolding | Main |
| A. Battle | 2 ledger, 3 ATTACK/SHIELD, 4 attack sessions, 5 timing game, 6 log, revenge and animations | Main |
| B. Graphics | 3D stones, environment, particles, visuals for the new stones | Parallel |
| C. Daily and notifications | 7 daily gift, 12 notification queue and break reminder | Parallel, after the foundation |
| D. Machine, Empire, generator | 8 Machine, 9 Empire, 11 procedural generator | Parallel, after the foundation |
| E. Seasons | 10 season engine, quests, reward track, leaderboard, relics, reset | Parallel, after the foundation |
| Integration | Merge, full test run, documentation, code review | Main |

## 5. Tests (spec section 13)

New spec groups: `ECO` (ledger, no duplicate rewards per key, Coins/Gems rules), `BAT` (charges exactly once under concurrency, shield snapshot, never consumed twice, multiplier floor and caps, defender caps and protected floor), `TIM` (zone from seed and time; expired, replayed and impossible inputs), `DAY` (streak, grace, cycle restart), `MCH`, `EMP`, `SEA` (reset keeps permanent progress), `GEN` (deterministic generator), `NOT` (caps, quiet hours). Existing specs keep passing, including NORMAL/FAST/SKIP equivalence and positive Mystery outcomes.

# G0 three-lane Tumble economy model

Date: 2026-12-24
Owner: game design / economy
Status: G0 model and simulator; tuning is hypothesis-driven and must be recalibrated with soft-launch data
Sources of truth:
- `config/g0/tumble-config.v1.json` — versioned G0 economy parameters (`g0-tumble-v1`)
- `tools/economy/tumble-sim.mjs` — deterministic simulator and acceptance checks
- `docs/g0/economy-simulation-report.md` — generated report for 2,000 players × 14 days, seed 20261224

## 1. Design intent

The Tumble is a one-tap, fixed-cost, three-lane action. It replaces the slot spin with a physical domino chain reaction. The player chooses a lane before pressing **Push**; the lane biases a server-owned weighted table. The server commits the result and an ordered presentation timeline before animation starts. The client animates the timeline and never rolls or decides rewards.

Three rules anchor the economy:

1. **No wagers, no bet multipliers, no cash-out.** A Push always costs one Push. Lane choice is preference, not risk.
2. **Three pushes always produce visible progress.** A landmark step, a relic card, a shield, a raid, a wreck, or a large/ jackpot coin grant arrives within three pushes (enforced by pity).
3. **No permanent loss.** Raids take a capped share of a rival's vault (production savings), never their wallet. Wrecks break a shield or temporarily damage a landmark; the owner repairs at a discount and gets a rebuild reward.

## 2. Currencies and status

| Resource | Role | Sources | Sinks / guardrails |
|---|---|---|---|
| **Pushes** | Energy per Tumble | Starts at 5, capacity 5, one per 20 minutes; level-ups, gifts, events, capped opt-in ad refill | Consumed per Push; no paid random outcomes at launch |
| **Coins** | Main progression | Tumble, raids, quests/events, gifts/ads, world completion | Landmark upgrades (80%+ of sinks), discounted repairs |
| **Gems** | Premium currency | Sparse free grants from leagues, albums, events | Deterministic bundles, event boosts, cosmetics; no paid random pulls at launch |
| **Relic cards** | Collection | Tumble, jackpots, chests, events, trading | Set completion; duplicates convert to Relic Dust |
| **Relic Dust** | Duplicate sink | Duplicate cards | Guaranteed missing card at high cost (240 dust in G0) |
| **Event points / season XP** | Event-scoped progress | Eligible actions during an event | Milestone tracks and pass tiers only |
| **Shields** | Status, not currency | Tumble, gifts, events | Cap 2; each blocks one incoming raid or wreck |

## 3. Lanes and outcome tables

Each lane weights the same eight outcomes and totals 100. Raid, wreck and jackpot remain possible in every lane so no lane is a dead end for social play.

| Outcome | Fortune | Relics | Guard | What it grants |
|---|---:|---:|---:|---|
| `coinsSmall` | 45 | 25 | 30 | 80-150 coins |
| `coinsMedium` | 22 | 16 | 15 | 220-380 coins |
| `coinsLarge` | 9 | 5 | 5 | 650-1,050 coins |
| `relic` | 5 | 30 | 6 | 1 relic card |
| `shield` | 3 | 3 | 30 | +1 shield, or 150 coins if at cap 2 |
| `raid` | 7 | 7 | 6 | Steal 15% of the richest Sparring rival vault, capped at 1,000 coins |
| `wreck` | 5 | 5 | 5 | Break a rival shield or damage one rival landmark |
| `jackpot` | 4 | 9 | 3 | 2,500-4,500 coins + 2 relic cards |
| **Total** | **100** | **100** | **100** | |

**Default lane policy in the G0 simulation:** Fortune 60%, Relics 25%, Guard 15%. In the live game the player chooses per Push; this policy stands in for the expected engaged-player mix and must be validated by telemetry (`lane_select`).

**Big moments:** `coinsLarge`, `raid`, `wreck`, `jackpot`. A big moment is guaranteed within every 10 pushes even in the worst lane draw.

## 4. Pity, FTUE and pacing rules

| Rule | G0 value | Purpose |
|---|---|---|
| Meaningful outcome within | 3 pushes | Guarantees visible progress; meaningful = large coins, relic, shield, raid, wreck, jackpot |
| Big moment within | 10 pushes | Guarantees excitement and social touchpoints; checked before the meaningful window, since every big moment is also meaningful |
| First raid within | 6 pushes | Introduces raid/revenge early (FTUE scripts it on push 3) |
| First shield within | 5 pushes | Introduces protection early (FTUE scripts it on push 5) |
| First relic card within first session | 5 pushes | FTUE scripts it on push 4 |

**Scripted first session (all players in G0 simulation):**

| Push | Scripted outcome | Emotional beat |
|---|---|---|
| 1 | `coinsMedium` | Rocco introduces the domino wave; coins land; first landmark step is affordable by push 2 |
| 2 | `coinsMedium` | First landmark upgrade completes (cumulative coins ≥ the 300-coin Farm first step) |
| 3 | `raid` | Labeled Sparring rival, shield explanation, capped vault steal, revenge invitation |
| 4 | `relic` | First relic card and album teaser |
| 5 | `shield` | First shield and protection explanation; invites the social-end-of-session prompt |

The first Push happens on the first tap; the first landmark upgrade is reachable within two pushes (under 90 seconds at real session pace). The server records these as scripted/FTUE outcomes so tests and support can replay them exactly.

## 5. Kingdom progression (Sunny Valley, G0)

Six landmarks, four server-tracked upgrade steps each. Each landmark has three visible art states: **ruin → repaired → grand**; step 1 is ruin → repaired, steps 2-4 move the repaired state toward grand (with step 4 completing the landmark and the world when all six are completed).

| Landmark | Step 1 | Step 2 | Step 3 | Step 4 | Landmark total |
|---|---:|---:|---:|---:|---:|
| Farm | 300 | 750 | 1,500 | 2,700 | 5,250 |
| Windmill | 500 | 1,200 | 2,300 | 3,800 | 7,800 |
| Mill | 750 | 1,600 | 3,000 | 4,800 | 10,150 |
| Town Gate | 700 | 1,500 | 2,700 | 4,400 | 9,300 |
| Orchard | 650 | 1,400 | 2,500 | 4,100 | 8,650 |
| Cottage | 600 | 1,300 | 2,300 | 3,800 | 8,000 |
| **World total** | | | | | **49,150** |

Design target: an engaged player (about 9 pushes/day) completes Sunny Valley in roughly 10-12 days, so world one is a visible, shareable finish line rather than a multi-week grind. Later worlds should raise the coin cost per step and add new sinks (themes, pets, guild perks) so inflation is controlled as faucets grow.

## 6. Raid, wreck and shield rules

- **Raid:** the attacker chooses from a small matched set of rivals (kingdom tier, activity, region; real players preferred). The server computes a steal of 15% of the target's vault, capped at 1,000 coins, and never touches the target's wallet. The server marks the target as having a revenge invitation. Rival vaults accumulate 900 coins/day in the G0 model, cap at 7,000, and each rival has a 25% daily chance to gain one shield (for wreck testing).
- **Wreck:** breaks one target shield if present; otherwise damages one landmark, temporarily pausing its production. There is no permanent loss and no removal of paid items. The owner repairs at a 50% discount and receives a 120-coin Rebuild reward (reported under the `questsEvents` bucket in the simulator).
- **Shields:** cap 2. A shield outcome at cap converts to 150 coins. Each incoming raid or wreck consumes one shield; the incoming sparring schedule in the simulation is 0.6 wrecks/day for testing.
- **Sparring:** empty real-player pools are filled by clearly labeled Sparring AI. No fabricated social activity, no hidden bots, no fake names or online status.

## 7. Relic album, dust and trading

- Seven sets of nine cards at global launch (one set in the G1 vertical slice; 63 cards at global).
- G0 simulation models the first set plus overflow into later sets: card grants favor new cards at 65% within the active set; duplicates give 15 Relic Dust; 240 dust crafts a guaranteed missing card in the earliest incomplete set.
- Guild trading has daily limits and server validation; no external or real-money trading.
- G0 result: about 33 cards granted per player over 14 days, 23.5 unique, 9.7 duplicates, 0.04 crafts — the album is a long-tail goal and crafting is a genuine but slow safety valve.

## 8. Daily faucets and flow mix

| Bucket | G0 daily config | Target share (plan) | G0 band (acceptance) |
|---|---|---:|---|
| Tumble outcomes | Outcome table above | ~70% | 60%-80% |
| Raids (stolen vault coins) | 15% share, 1,000 cap | ~15% | 8%-22% |
| Quests/events (plus rebuild reward) | 340 coins/day | ~10% | 5%-15% |
| Gifts + opt-in rewarded ads | 55 + 110 = 165 coins/day | ~5% | 2%-8% |

The bands are deliberately wider than the plan's point targets because live lane mix, payer behavior, events and guild gifting will move the mix. The simulator fails if any bucket leaves its band.

## 9. Simulated results (seed 20261224, 2,000 players × 14 days)

Full tables are in `docs/g0/economy-simulation-report.md`. Headlines:

| Metric | Result | Verdict |
|---|---|---|
| Tumble / raid / quests-events / gifts-ads coin mix | 74.76% / 14.19% / 7.52% / 3.53% | Within bands |
| Coin reconciliation (faucets − sinks − balances) | 0 | Pass |
| Minimum wallet balance | 0 | Pass (never negative) |
| First landmark upgrade within 2 pushes | 100% of players (median push 1) | Pass |
| First raid / shield / relic (max push) | 3 / 5 / 4 | Pass |
| Max pushes without visible progress | 2 | Pass (limit 3) |
| Max pushes between big moments | 10 | Pass |
| Pushes with visible progress | 56.83% | — |
| Landmark upgrades per player | 23.95 (of 24) | — |
| Landmarks completed per player | 5.95 (of 6) | — |
| World completion | 96.1% of players; median day 10.7 | Pass (limit 14) |
| Player balance min / median / p90 | 0 / 15,794 / 28,488 coins | — |
| Raids per player per day; average steal | 0.84; 788.9 coins (max 1,000) | — |
| Shields held max; incoming wrecks blocked | 2 (cap 2); 84.7% | — |
| Jackpots per player | 7.82 | — |
| Unique / duplicate / crafted cards per player | 23.51 / 9.70 / 0.04 | — |

The simulation completes in about 0.6 seconds for 2,000 players × 14 days on the build machine and is deterministic across runs and machines (Node integer PRNG; no wall-clock or floating point sampling outside integer-range arithmetic).

## 10. Assumptions and limitations

- Simulated players are idealized engaged players: three sessions/day, 3 pushes/session (5 scripted in session 1), always choose the cheapest next landmark step, never churn, no purchases, no events, no guild gifting or trading beyond the modeled daily faucet.
- Rival behavior is deliberately simple: three Sparring rivals with a linear vault accrual and a daily shield chance. Real matchmaking, real-player vault behavior and revenge conversion must be calibrated with soft-launch telemetry.
- Gems, season pass, cosmetics and ad monetization are not modeled in G0. They must be added to the simulator before G2 monetization tuning.
- Coin inflation beyond 14 days, multiple worlds, and payer segmentation are out of scope for G0.
- The decline in "landmarks completed per player" vs "upgrades per player" (5.95 vs 23.95 of 24) reflects the 3.9% of players who did not finish their last step within 14 days, not a lost upgrade.

## 11. Tuning levers

| Lever | Primary effect | Secondary effect | Where |
|---|---|---|---|
| Landmark step costs | Time to world completion, coin sink | Median balance, upgrade cadence | `worlds[].landmarks[].steps` |
| Coin outcome ranges | Coin faucet volume | Time-to-next-landmark, balance spread | `rewards.coins*` |
| Raid steal share/cap, rival vault income | Raid flow share, revenge pressure | Vault growth, raid payout variance | `rivals.*` |
| Pity windows | Visible-progress guarantee, big-moment cadence | Outcome mix, coin flow | `pity.*` |
| Lane weights and lane policy | Which outcomes appear per lane | Perceived agency, social frequency | `lanes[].weights`, `lanePolicyBp` |
| Daily quest/event/gift/ad coins | Non-tumble flow share | Session reasons, ad pressure | `daily.*` |
| Duplicate dust / craft cost | Album completion speed | Duplicate frustration | `album.*` |
| Wreck repair/rebuild | Shield value, non-punitive loss | Coin sink/faucet balance | `incoming.*` |

Any tuning change ships as a new config version (`tumble-config.v2.json`, ...). The G0 file is frozen once released to a build; the simulator must be re-run and the report regenerated for every version.

## 12. G1 next steps

1. Port the Tumble outcome resolver and config schema into the .NET server as the authoritative `Tumble` module with idempotent commit, outcome hash and ordered presentation timeline.
2. Add golden outcome vectors (seed + lane + config version → timeline + hash) and a replay verifier, matching the existing solver discipline.
3. Move the simulator to run against the server's released config and emit the economy dashboard facts (faucets, sinks, balances, time-to-next-landmark).
4. Add one event template and the first album set to the simulation before G1 playtest; calibrate bands with playtest coin-per-session data.
5. Instrument `tumble_result`, `landmark_upgrade`, `raid_result`, `wreck_result`, `shield_*`, `relic_*` and reconcile server ledger to analytics for 100 synthetic players.

## G0/v2 addendum (2026-12-25)

`config/g0/tumble-config.v2.json` (`g0-tumble-v2`) is the active tuning config for the Unity vertical slice; v1 stays frozen and historical. v2 adds Chain Charge (`charge.max` 5, per-lane `chargedWeights` where charged big moments are 64-68%), raid target choice (3 labeled Sparring rivals) with a 12h +20% Revenge bonus, world 2 Candy Harbor (1.35x Sunny Valley costs), three rotating daily quests + a weekly quest, a 7-day streak chest, Tumble Rush 48h / Vault Raid weekend events, a 30-tier pass with a free track and mock premium track, levels, guild/league previews, 8 deterministic shop SKUs with a gem spend cap, and three opt-in simulated rewarded ads (no interstitials). Acceptance bands are enforced by `tools/economy/tumble-sim-v2.mjs`: tumble 68-76%, raid 12-18%, quests+events 8-12%, gifts+ads 3-6%; world 1 median completion 7.5-9.0 days; p90/median balance <= 2.2x; charged push every 5 pushes with >= 60% big moments; raid flow 12-18%; max gaps meaningful/big/visible 2/8/2; zero reconciliation deltas. Generated evidence: `docs/g0/economy-simulation-report-v2.md` (2,000 players x 14 days: 68.82 / 15.31 / 10.31 / 5.56%, median 7.7 days, p90/median 1.79x, charged 19.6% at 69.3% big moments, raid flow 12.9%, all checks PASS).

## Release 1 addendum (2027-01-01)

`config/g0/tumble-config.v3.json` (`g0-tumble-v3`, schema 3) was the first release config; v1 to v4 are frozen and v5 (last section) is active. Changes: push capacity and start 10; the first push pays for the first landmark; relics and guard lanes pay fewer coins than fortune but more cards and shields; three rival profiles (rich and hard to hit, or poorer and easy); attacks while the player is away (one 60% chance per 8 hours, two at most per return, none in the first 10 pushes); gems from quests, puzzles, landmarks, levels, streak and pass; shop prices only in gems; no money, ads or guild.

Checked by the core test REL economy run (300 players, 14 days): world 1 complete for all, median day 4.3; coins from tumble 68.6%, raids 17.0%, quests and events 12.0%, gifts 2.5%. The v2 simulator does not model v3.

Element combo (`combo` in v3): every push hides four random elements, derived from the seed and the push number, so the push result and its odds do not change. A tap within 170 ms of the beat pays 4 coins, within 75 ms 8. The same element caught in a row adds 6, 30 or 120 for two, three or four; all four different add 40. By chance 42% of pushes have no run, 47% a pair, 9% three and 2% four. With half of the simulated players catching every beat perfectly: median world 1 completion day 4.0, coins from tumble 69.8%, raids 16.4%, quests and events 11.5%, gifts 2.4%, all inside their bands. Element storms: a good tap adds 1 energy to its element and a perfect one 2; at `stormEnergy` (20) the next push deals that element four times, then the meter empties. A storm nobody tapped is kept. It pays only the normal four-in-a-row reward. In the 300-player, 14-day simulation, where half the players hit every beat, world 1 still takes a median of 4.0 days.

## Skill and lanes addendum (v4, 2027-01-01)

`config/g0/tumble-config.v4.json` (`g0-tumble-v4`) is frozen; v5 follows below. The owner asked for a combo that multiplies and for lanes that are a choice.

- **Combo.** Each tap adds a share of the coins of its push: good 3%, perfect 5%; a run of two, three or four adds 5, 20 or 60%; all four elements 40%. A perfect harmony pays x1.6, a perfect storm x1.8. The flat coins on top are smaller than in v3 (2, 4, 3, 15, 60, 20), so a combo still pays after a push without coins. The result of a push and its odds do not change.
- **Materials.** From world 2 on, the third step of a landmark also takes shields (1, 1, 1, 2, 2 by world) and the last one relic dust (45, 180, 260, 340, 420). Duplicate cards give dust also when the album is full. World 2 asks for less than the 60 dust at which a missing card is crafted, so an open album never blocks it. Every lane still gives some of everything: a player who never changes lanes is slower, not stuck. World 1 costs coins only.
- **World 1.** The last two steps of each landmark cost a tenth more, to keep the median of four days.

`dotnet run -c Release -- --robot`, 40 players of each kind, 90 days, day world 6 is finished:

| Player | v3 | v4 | Combo share of coins, v3 to v4 |
|---|---|---|---|
| Never taps | 89 | 89 | 0% to 0% |
| Casual | 86 | 85 | 3% to 11% |
| Regular | 46 | 44 | 7% to 21% |
| Expert, the lane the next building needs | - | 32 | 32% |
| Expert, Fortune only | 34 | 38 | 13% to 32% |
| Expert, Relics only | 53 | 46 | 21% to 33% |
| Expert, Guard only | 51 | 56 | 20% to 33% |

In v4 the first three kinds choose the lane that the next building needs, except "never taps", which stays on Fortune.

## Tours and bolder raids addendum (v5, 2027-01-01)

`config/g0/tumble-config.v5.json` (`g0-tumble-v5`) is the active config. The owner asked for gameplay, the first ten minutes and the rules to be lifted together.

- **Tours.** World 6 is no longer the end. A new tour starts again at world 1 with the prices 12% higher and the coins of a push 10% higher for every tour.
- **Raids.** A rival who is hard to hit pays more for a good strike: a perfect one pays x3 against Baron Brick, x2 against Captain Pip and x1.5 against Granny Acorn. At most 1,000 coins leave a vault; the strike bonus comes on top.
- **Lanes.** A combo in Relics or Guard can also pay its own gift, a card or a shield. A push without coins pays a few pocket coins (30 to 60).
- **Album.** Six sets of nine cards, one more with every world.
- **First minutes.** The end of the lesson gives ten pushes. The streak chest pays 300, 400, 500 and 1,000 coins on days 1, 4, 6 and 7.

`dotnet run -c Release -- --robot`, 40 players of each kind, 90 days:

| Player | World 6 finished on day | Worlds built by day 90 | Album full on day |
|---|---|---|---|
| Never taps | not in 90 | 5.2 | 66 |
| Casual | 86 | 6.0 | 59 |
| Regular | 43 | 8.6 | 30 |
| Expert, the lane the next building needs | 29 | 11.0 | 20 |
| Expert, Fortune only | 43 | 9.2 | 30 |
| Expert, Relics only | 42 | 9.0 | 28 |
| Expert, Guard only | 62 | 7.0 | 42 |

Economy test, 300 players, 14 days: world 1 median 4.0 days; coins from tumble 72.8%, raids 13.6%, quests and events 11.4%, gifts 2.1%, all inside their bands.

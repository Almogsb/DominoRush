# G0 Tumble economy simulation report

Generated from `config/g0/tumble-config.v1.json` by `tools/economy/tumble-sim.mjs`.
Regenerate with `powershell -ExecutionPolicy Bypass -File scripts\g0-economy-simulation.ps1` (add `-Players`, `-Days`, `-Seed` to test another cohort; the default cohort is 2,000 simulated players over 14 days at seed 20261224). The simulation is deterministic and offline; the block below is replaced between its markers on every run.

Model summary: each simulated player plays three sessions per day of up to three pushes (five scripted FTUE pushes in the first session), spends coins immediately on the cheapest next landmark step, chooses a lane by the config's lane policy (60% Fortune, 25% Relics, 15% Guard), receives daily quest/event, gift and opt-in ad coins, raids an always-labeled Sparring rival vault, and is hit by an incoming sparring wreck at the configured daily rate. Spire and vault values are per-player; no real players or fake social activity are modeled. Coins from the `questsEvents` bucket include the incoming-wreck rebuild reward; sinks include landmark upgrades and discounted repairs.

<!-- g0-tumble-sim:begin -->
Config `g0-tumble-v1`, 2000 simulated players x 14 days, seed 20261224; 256,000 pushes (9.1 per player per day).

## Coin faucets and flow mix

| Source | Coins (total) | Coins / player | Share | Target band | Verdict |
|---|---:|---:|---:|---|---|
| tumble | 97,710,891 | 48,855.4 | 74.76% | 60.0%-80.0% | PASS |
| raid | 18,547,632 | 9,273.8 | 14.19% | 8.0%-22.0% | PASS |
| questsEvents | 9,827,800 | 4,913.9 | 7.52% | 5.0%-15.0% | PASS |
| giftsAds | 4,620,000 | 2,310.0 | 3.53% | 2.0%-8.0% | PASS |
| **Total faucets** | **130,706,323** | **65,353.2** | 100% | | |

Total sinks: 98,109,346 coins (49,054.7 per player); reconciliation delta 0; median balance 15,794; top-decile balance 28,488.

## Outcome and lane distribution

| Outcome | Count | Share of pushes |
|---|---:|---:|
| coinsSmall | 76,669 | 29.95% |
| coinsMedium | 43,416 | 16.96% |
| coinsLarge | 23,711 | 9.26% |
| relic | 35,036 | 13.69% |
| shield | 22,458 | 8.77% |
| raid | 23,511 | 9.18% |
| wreck | 15,554 | 6.08% |
| jackpot | 15,645 | 6.11% |

| Lane | Pushes | Share |
|---|---:|---:|
| Fortune (fortune) | 153,141 | 59.82% |
| Relics (relics) | 64,560 | 25.22% |
| Guard (guard) | 38,299 | 14.96% |

## Pacing and progression

| Metric | Value |
|---|---|
| First landmark upgrade (median push / max push) | 1.0 / 2 |
| First upgrade within 2 pushes | 100.0% of players |
| First raid (max push) | 3 |
| First shield (max push) | 5 |
| First relic card (max push) | 4 |
| Max pushes without visible progress | 2 |
| Max pushes between meaningful outcomes | 2 |
| Max pushes between big moments | 10 |
| Pushes with visible progress | 56.83% |
| Landmark upgrades per player | 23.95 |
| Median minutes between upgrades | 480.0 |
| Landmarks completed per player | 5.95 |
| World completion | 96.1% of players; median day 10.7 |
| Player balance (min / median / p90) | 0 / 15,794 / 28,488 |

## Social, shields, and collection

| Metric | Value |
|---|---|
| Raids launched per player | 11.76 (0.84 per day) |
| Coins stolen per raid (average / max) | 788.9 / 1000 |
| Raid coins per player | 9,273.8 |
| Wreck shield breaks / damages per player | 3.41 / 4.36 |
| Shields gained / spent per player | 7.92 / 7.10 |
| Max shields held | 2 (cap 2) |
| Incoming wrecks per player; blocked share | 8.38; 84.7% |
| Jackpots per player | 7.82 |
| Relic cards granted per player | 33.16 |
| Unique cards / duplicates / crafted per player | 23.51 / 9.70 / 0.04 |

## Acceptance

| Check | Result | Detail |
|---|---|---|
| tumble coin share within 60.0%-80.0% | PASS | 74.76% |
| raid coin share within 8.0%-22.0% | PASS | 14.19% |
| questsEvents coin share within 5.0%-15.0% | PASS | 7.52% |
| giftsAds coin share within 2.0%-8.0% | PASS | 3.53% |
| coin faucets minus sinks equal final balances (no unexplained coins) | PASS | delta 0 |
| no player wallet goes negative | PASS | min 0 |
| shields never exceed the cap | PASS | max 2/2 |
| raid steal never exceeds the cap | PASS | max 1000/1000 |
| first landmark upgrade within 2 pushes for all players | PASS | share 100.0%, max push 2 |
| first raid within 6 pushes | PASS | max push 3 |
| first shield within 5 pushes | PASS | max push 5 |
| first relic card within the first session | PASS | max push 4 |
| no streak longer than 3 pushes without visible progress | PASS | max 2 |
| no gap longer than 10 pushes between big moments | PASS | max 10 |
| median world completion within 14 days | PASS | 96.1% complete, median day 10.7 |

Verdict: **PASS** (15/15 checks).
<!-- g0-tumble-sim:end -->

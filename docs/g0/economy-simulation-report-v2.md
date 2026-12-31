# G0/v2 Tumble economy simulation report

Generated from `config/g0/tumble-config.v2.json` by `tools/economy/tumble-sim-v2.mjs`.
Regenerate with `powershell -ExecutionPolicy Bypass -File scripts\g0-economy-simulation-v2.ps1` (add `-Players`, `-Days`, `-Seed` to test another cohort; the default cohort is 2,000 simulated players over 14 days at seed 20261224). The simulation is deterministic and offline; the block below is replaced between its markers on every run.

Model summary: each simulated player plays three sessions per day of up to three pushes (five scripted FTUE pushes in the first session), with Chain Charge every five pushes, daily gift and 7-day streak chests, three rotating daily quests plus a weekly quest, Tumble Rush / Vault Raid event windows, the 30-tier pass free track, opt-in simulated rewarded ads (60% ad-free, no interstitials), incoming Sparring wrecks and discounted repairs, and a greedy cheapest-affordable upgrade policy across Sunny Valley (world 1) and Candy Harbor (world 2). Coins from the `questsEvents` bucket include quest, event, pass, level-up, set-completion and rebuild rewards; `giftsAds` includes streak, daily gift, opt-in ad coins and the doubled-quest ad bonus. Sinks include landmark upgrades and discounted repairs.

<!-- g0-tumble-sim-v2:begin -->
Config `g0-tumble-v2`, 2000 simulated players x 14 days, seed 20261224; 337,539 pushes (12.1 per player per day).

## Coin faucets and flow mix

| Source | Coins (total) | Coins / player | Share | Target band | Verdict |
|---|---:|---:|---:|---|---|
| tumble | 119,542,904 | 59,771.5 | 68.82% | 68.0%-76.0% | PASS |
| raid | 26,586,210 | 13,293.1 | 15.31% | 12.0%-18.0% | PASS |
| questsEvents | 17,903,662 | 8,951.8 | 10.31% | 8.0%-12.0% | PASS |
| giftsAds | 9,661,600 | 4,830.8 | 5.56% | 3.0%-6.0% | PASS |
| **Total faucets** | **173,694,376** | **86,847.2** | 100% | | |

Total sinks: 168,824,794 coins (84,412.4 per player); reconciliation delta 0; median balance 2,382; p90 balance 4,267 (p90/median 1.79x).

## Chain Charge, raids and pacing

| Metric | Value | Target | Verdict |
|---|---|---|---|
| Charged pushes | 66,293 (19.6% of pushes) | every 5 pushes (17%-23%) | PASS |
| Charged big-moment rate | 69.3% | >= 60% | PASS |
| Raid outcome flow | 12.9% of pushes | 12%-18% | PASS |
| Wreck outcome flow | 5.8% of pushes | - | |
| Big moments | 134,549 (39.9% of pushes) | - | |
| Max pushes between big moments | 8 | <= 8 | PASS |
| Max pushes between meaningful outcomes | 2 | <= 2 | PASS |
| Max pushes without visible progress | 2 | <= 2 | PASS |
| First landmark upgrade (max push) | 2 | <= 2 | PASS |
| FTUE upgrade within 2 pushes | 100.0% | 100% | PASS |
| Visible progress pushes | 64.3% | - | |

## World completion and player balance

| Metric | Value | Target | Verdict |
|---|---|---|---|
| World 1 completion | 100.0% of players; median day 7.7 | median 7.5-9 days, >= 50% | PASS |
| World 2 (Candy Harbor) completion | 0.1% of players; median day 13.4 | secondary | |
| Player balance (min / median / p90) | 128 / 2,382 / 4,267 | p90/median <= 2.2x | PASS |
| Landmark upgrades per player | 42.06 | - | |
| Max shields / max steal | 2 / 1000 | <= 2 / <= 1000 | PASS |
| Min wallet / reconcile mismatches | 0 / 0 | >= 0 / 0 | PASS |

## Meta systems exercised

| System | Per player (14 days) |
|---|---:|
| Daily + weekly quests claimed | 38.1 |
| Event milestones claimed | 19.0 |
| Pass free tiers claimed | 12.4 |
| Streak chests claimed | 14.0 |
| Opt-in rewarded ad impressions | 26.6 |
| Incoming sparring wrecks | 8.4 |
| Relic cards granted | 74.8 |

## Acceptance summary

| Check | Actual | Target | Verdict |
|---|---|---|---|
| Tumble coin share | 68.82% | 68%-76% | PASS |
| Raid coin share | 15.31% | 12%-18% | PASS |
| Quests + events coin share | 10.31% | 8%-12% | PASS |
| Gifts + ads coin share | 5.56% | 3%-6% | PASS |
| World 1 median completion day | 7.7 | 7.5-9 days | PASS |
| World 1 completion share | 100.0% | >= 50% | PASS |
| p90 / median balance | 1.79x | <=2.2x | PASS |
| Max pushes without visible progress | 2 | <=2 | PASS |
| Max pushes between meaningful outcomes | 2 | <=2 | PASS |
| Max pushes between big moments | 8 | <=8 | PASS |
| Reconciliation delta | 0 | 0 | PASS |
| Minimum wallet | 0 | >= 0 | PASS |
| Max shields held | 2 | <=2 | PASS |
| Max raid steal | 1000 | <=1000 | PASS |
| Charged pushes every 5 pushes | 19.6% of pushes | 17%-23% | PASS |
| Charged big-moment rate | 69.3% | >=60% | PASS |
| Raid outcome flow (raids / pushes) | 12.9% | 12%-18% | PASS |
| FTUE first upgrade within 2 pushes | 100.0% | 100% | PASS |

**All v2 acceptance checks pass.**
<!-- g0-tumble-sim-v2:end -->

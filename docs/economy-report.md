# Economy report (balance) — Phase 4 incentive simulation

This report closes the Phase 4 exit criterion of spec section 13.6 (incentive simulation) and the Phase 5 item
"Economy (balance) report" in `TASKS.md`. Every number below comes from the real rules: the PLACE draw
(`PlaceRules`), the TOPPLE resolver and commit (`ToppleResolver`, `ToppleCommit`, `ProgressionStage`) and the active

> Config `v7` (2026-12-09) changes only the turn ceiling (now unbounded) and the technical sequence
> cap (now 2,000). It changes no simulated reward value; the simulation starts at the starting
> capacity and never reached the old 1,000 ceiling, so the results below still apply.

installed config, run in memory by `IncentiveSimulator` (`src/DominoRush.Application/IncentiveSimulation.cs`).

## How to reproduce

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\incentive-simulation.ps1            # 100,000 cycles, seed 1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\incentive-simulation.ps1 -Cycles 2000 -NoBuild
```

The script builds the spec runner (offline), runs `DominoRush.SpecRunner.dll --incentive <cycles> --seed <seed>
--report docs\economy-report.md` with the server garbage collector, and rewrites only the block between the
`incentive:begin` and `incentive:end` markers below. The exit code is 0 only when all four acceptance criteria hold.
The dev panel (`/dev/`, "Incentive simulation") runs the same simulation on a draft config for up to 5,000 cycles,
and spec INC-01 checks the acceptance criteria on every spec run with 400 cycles.

## Model

- A cycle is one new player (starting level, no Charge, no items, empty Freeze bank, multiplier x1.00) who places
  exactly 100 stones with the real PLACE rule and topples them following one strategy:
  `1x100` (one TOPPLE of 100 stones), `2x50`, `4x25`, `10x10`, and `spam` (TOPPLEs of 1 to 4 stones, the length drawn
  uniformly from the seeded stream `incentive-spam`, until 100 stones are placed).
- Progression carries over between the TOPPLEs of one cycle exactly as in the game: Charge and the level it reaches
  (unlocks), the multiplier, the Perfect target (generated, claimed, replaced), Legacy items (dropped, auto-equipped
  into free slots, locked into the next sequence at its first PLACE) and the Freeze bank.
- Turns are not a constraint in the simulation: each player starts with exactly the 100 turns its cycle places. The
  question is how the same 100 stones pay under different TOPPLE habits, not how fast turns regenerate.
- Metrics are averages per cycle. `Value` is Coins plus every other reward type at its `valueWeight` (Gems x 20).
  `Best run` is each cycle's most valuable single TOPPLE (average and maximum). `Top-tier combos` counts Collection
  and Streak combos paid at their highest tier. `Depth >= 3` is the share of cycles with a reaction three levels deep.

## Results

<!-- incentive:begin -->
Config `v6`, 20,000 cycles per strategy (100,000 in total, 10,000,000 stones), seed 1, starting level 1; run time 64.2 s on 12 threads.

Averages per cycle of 100 placed stones (one new player per cycle):

| Strategy | Topples | Qualifying | Charge | Coins | Gems | Value | Progression Coins | Perfect claims | Multiplier gain (bp) | Levels gained | Legacy drops | Surplus Charge | Freeze bank left | Best run (avg) | Best run (max) | Top-tier combos | Depth >= 3 | Max depth |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 x 100 | 1.0 | 1.0 | 58.2 | 1,346.4 | 34.84 | 2,043.2 | 177.6 | 0.92 | 200.0 | 1.00 | 0.00 | 0.00 | 0.0 | 2,043.2 | 2,645 | 2.59 | 3.5 % | 5 |
| 2 x 50 | 2.0 | 2.0 | 82.5 | 1,345.9 | 33.31 | 2,012.0 | 212.3 | 1.73 | 400.0 | 1.00 | 1.13 | 0.00 | 0.0 | 1,111.1 | 1,561 | 0.72 | 3.0 % | 5 |
| 4 x 25 | 4.0 | 4.0 | 114.2 | 1,366.3 | 32.07 | 2,007.7 | 264.4 | 2.75 | 798.5 | 1.00 | 1.38 | 0.00 | 0.0 | 647.1 | 992 | 0.36 | 2.8 % | 5 |
| 10 x 10 | 10.0 | 10.0 | 136.0 | 1,308.6 | 29.85 | 1,905.5 | 246.3 | 0.32 | 1,631.5 | 1.06 | 1.86 | 0.00 | 0.0 | 360.4 | 664 | 0.19 | 2.1 % | 4 |
| spam of 1-4 | 40.4 | 0.0 | 0.0 | 985.3 | 24.79 | 1,481.1 | 0.0 | 0.00 | 0.0 | 0.00 | 0.00 | 0.00 | 0.0 | 103.7 | 327 | 0.02 | 0.2 % | 3 |

Best strategy per metric: Charge 10x10, Coins 4x25, Gems 1x100, Value 1x100, PerfectClaims 4x25, MultiplierGain 10x10, LegacyDrops 10x10, BestRunValue 1x100, TopTierCombos 1x100, DeepChainShare 1x100.

Acceptance (spec 13.6):

- Spam below the qualifying length is not the best way to Charge: PASS
- No single strategy wins every metric: PASS
- Long sequences give the rare potential (best run, top combo tiers): PASS
- Medium TOPPLEs give the frequent progression (Charge, Perfect claims): PASS
<!-- incentive:end -->

## Reading the results (config v6, 100,000 cycles, seed 1)

The numbers below are those of the results block above: config `v6` with the endless levels and Legacy cards of `v5`
(ADR-0015) and the level-up rewards and stone tiers of `v6` (ADR-0019). The first run of this report used `v4`; its
conclusions still hold.

- **Spam is never the best way to progress.** TOPPLEs of 1-4 stones never qualify: no Charge, no level, no level-up
  reward, no Perfect claim, no Legacy card, no multiplier step and no Freeze payout. They also lose combos: the same
  100 stones are worth 1,481 instead of 1,906-2,043 (27% less than one long sequence).
- **Medium TOPPLEs give the frequent progression.** Charge rises with the number of qualifying TOPPLEs because every
  one earns the completion term and the square root rewards length less and less: 10 x 10 earns 136 Charge, 4 x 25
  114, 2 x 50 83 and 1 x 100 58. 4 x 25 claims the most Perfect targets (2.75 per 100 stones: long enough for the
  gold-rush and gem-trio templates, frequent enough to claim often) and earns the most Coins; 10 x 10 gains the most
  multiplier (x1.16 after 100 stones), the most Legacy cards and is the only habit that sometimes reaches level 3.
- **Long sequences give the rare potential.** One TOPPLE of 100 stones has the best single run (2,043 on average,
  2,645 at best), the most top-tier combos (2.59: the Gold collector at 40 and the long streaks only happen there),
  the most chains three levels deep and the most total value and Gems. It earns less Charge and no Legacy card in this
  model, because a new player's single sequence is drawn at level 1, before Legacy stones unlock.
- **No habit dominates.** The ten metrics have three different winners: 1 x 100 (value, Gems, best run, top-tier
  combos, deep chains), 4 x 25 (Coins, Perfect claims) and 10 x 10 (Charge, multiplier, Legacy cards). Mixing long and
  medium sequences is the best way to play, which is the intent of spec 13.6.
- **Every qualifying habit reaches level 2** within its first 100 stones (40 Charge) and is paid the v6 level-up reward
  once (150 Coins and 2 Gems for level 2). Progression Coins (level-up rewards, Freeze bank, Golden and Lucky Legacy,
  Perfect reward, multiplier) are 13-19% of the Coins of a qualifying habit; without the one-off level-up reward they
  are 2-8%, so the progression layer adds goals without replacing the core rewards.
- Stone tiers (v6: +10% of the sequence's own Coins every 5 levels) do not show here because every cycle starts at
  level 1 (tier 1). ADR-0019 records the run at level 26 (tier 6), which also passes all four criteria; reproduce it
  with `-Level 26`.

Run time: 64.2 s for the 100,000-cycle run (500,000 simulated players, 50 million stones resolved with the real rules)
on the 12-thread development machine with the server garbage collector, using the `Agent` build of the spec runner.
The 400-cycle spec INC-01 takes about 2 s.

## v4 balance and the levers that matter

| Value | v4 | Effect in the simulation |
|---|---:|---|
| `sequence.minimumQualifyingLength` | 5 | Everything below earns no progression: spam is never optimal |
| `progression.charge.completion` | 5 | The per-TOPPLE term that makes medium TOPPLEs the fastest Charge |
| `progression.charge.lengthFactor` | 2 | `floor(sqrt(n) x 2)`: 4 at 5 stones, 10 at 25, 20 at 100; length still pays, with diminishing returns |
| `progression.charge.comboTierPoints` | 1, 2, 3 | Rewards high tiers, which long sequences reach |
| `progression.charge.chainDepthCap` / `capPerTopple` | 10 / 50 | A huge chain or sequence cannot earn unbounded Charge in one TOPPLE |
| `progression.levels` | 40 / 150 / 350 | Level 2 within the first 100 stones of any qualifying habit, level 3 after about 100-250 stones, level 4 (Magnet) after about 250-600 |
| `progression.capacityUpgrade` | +5 for 40, then +20 per upgrade | The first upgrade after 30-100 placed stones; 2,380 Charge for all 14 |
| `progression.multiplier` | +200 bp per qualifying TOPPLE with a combo, cap 5000 bp | x1.18 after 100 stones of 10 x 10, the cap after 25 such TOPPLEs |
| `perfectTopple` | 30 Coins + 10 Charge; six templates | Claimed about once per 35 stones at 25-stone TOPPLEs |
| `legacy` | 3 slots, ranks 1-3, surplus 8 Charge | 1.4-2.2 items per 100 stones once Legacy stones unlock |
| Freeze bank | 15 Coins per stone, cap 45 | Small, rare (weight 3 from level 3) bonus carried to the next qualifying TOPPLE |

How the values were chosen: the spec 2.4 formula with small integer constants, level thresholds that unlock one new
stone every few sessions, and the stone weights of v3 with Gold, Gem and Mystery lowered slightly (55/16/9 to
50/15/8) to make room for the three new stones (weight 3 each). They were checked with 2,000-cycle runs
during development and with the 100,000-cycle run above, and met the four criteria without further changes. The
levers, in order of effect: the completion term and the concave square root make frequent qualifying TOPPLEs the
fastest Charge, and the qualifying length stops that from extending to spam; the minimum lengths of the Perfect
templates (12-15 stones for gold-rush and gem-trio) let 25-stone TOPPLEs claim most often while 10-stone TOPPLEs
rarely can; combo tier points and the per-TOPPLE cap keep the top tiers of long sequences worth Charge without
letting one huge TOPPLE earn without bound. All values are prototype values, not final balance; change them only
through a new config version (ADR-0006) and re-run this report.

Limits of the model: every cycle is a new player, so it measures the first 100 stones of a career; it ignores turn
regeneration (all habits place the same stones) and the Legacy loadout choice (new items are equipped automatically).
Longer careers can be simulated from a later level with `-Level 2` to `-Level 4`.

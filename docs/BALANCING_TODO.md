# Balancing decisions

Decision 2026-12-10: the prototype owner accepts every default below as the prototype value. A future change is a new config version, never an edit of a released one. Each is a config value unless noted.

This table is the record for issues #14 and #15. `TASKS.md` is historical: open work moved to GitHub issues, so it is not updated per balance question. None of the accepted defaults changed a shipped config value, so the active `config/game-config.v8.json` stays as released and no new config version is needed.

| # | Question | Default chosen | Where |
|---|---|---|---|
| B-01 | Does a TOPPLE need the qualifying length (5 stones) to grant attack charges and shields? | No | `battle.requiresQualifyingTopple` |
| B-02 | How many attack charges may be stored? | 3 | `battle.maxAttackCharges` |
| B-03 | Do Wild stones count as ATTACK stones for the multiplier? | No (code) | ADR-0014 |
| B-04 | Does a Chain replay of a SHIELD stone grant another shield? | Yes, like ATTACK | `battle.shield.replaysGrant` |
| B-05 | Base attack reward by attacker level | 100, 150, 220, 300 Coins for levels 1-4, +80 per level above | `battle.baseRewardByLevel` |
| B-06 | Defender loss as a share of the attacker's base reward | 50% | `battle.defender.lossPercentOfBase` |
| B-07 | Should Gem stones still grant Gems at TOPPLE (spec 5 lists other Gem sources)? | Kept (existing rule) | `stones[Gem]` |
| B-08 | Should the Charge capacity upgrade merge into the Machine Capacity track? | Both kept; from v7 there is no ceiling (`turns.maxCapacity` is null), so both continue without end | Machine `Capacity` |
| B-09 | Gem pack exchange rates (Gems to Coins, Gems to turns) | 10 Gems -> 400 Coins; 5 Gems -> 10 turns | `economy.gemPacks` |
| B-10 | PERFECT rate that flags a player for review | Above 60% after at least 20 attempts | `battle.timing.suspiciousPerfectRateBasisPoints` (6000) and `battle.timing.suspiciousMinAttempts` (20) |
| B-11 | Practice rival count, shields and Coin balance | 6 rivals, 0-3 shields, 500-5000 Coins | `battle.rivals` |
| B-12 | Season length, quest counts and reward track thresholds | Calendar month; 3 daily, 3 weekly, 3 monthly quest slots (four monthly templates) | `seasons.questSlots` in `config/game-config.v8.json`, `config/seasons/*.json` |
| B-13 | Should Machine and Empire bonuses lock into a sequence at its first PLACE, like the Legacy loadout? | No: live, an upgrade affects the next PLACE and TOPPLE (decision 2026-12-10) | `MetaTuning` (code) |

## Questions from the feature tracks

Each track lists its own values and questions in its document:

| Area | Questions | Document |
|---|---|---|
| Daily gift and notifications | Coin, Gem and turn amounts; lost turns over capacity; grace limits; UTC only; caps; streak-at-risk hour; break reminder | [daily-and-notifications.md](daily-and-notifications.md) |
| Machine, Empire, generator | M-01..M-09: costs, growth and caps; Machine Capacity vs the Charge upgrade (shared maximum); building costs; tier caps; generated world growth; automatic prestige; Chain bonuses vs the 2-replay clamp | [machine-and-empire.md](machine-and-empire.md) |
| Seasons | Quest point pacing (about 1,700 a month) vs track (50-1,300) and completion (1,000); quest targets; unclaimed rewards at period end; missed collection days; shield quest with a full bank; rival points | [seasons.md](seasons.md) |
| Side games | Merge Island: side turns per TOPPLE (5) and per-event cap (500); starting turns (10); spawn batch (8) and per-action turn cost; dominoTurnsByTier (1..144 + 500 top bonus); 1:1 exchange; event length; whether a TOPPLE feeds every active side game | [SIDE_GAMES_AND_EVENTS.md](SIDE_GAMES_AND_EVENTS.md) |

## Wired since the first version of this list

- PLACE, TOPPLE and the preview consume the Machine and Empire bonuses through `MetaTuning` (earlier stone unlocks,
  extra Legacy slots, extra Chain replays, reaction bonuses) and `RewardEngineStage` (Reward Engine Coins). The bonuses
  are live, not locked into a sequence: an upgrade affects the next PLACE and the next TOPPLE. Shield Capacity is
  consumed by `BattleMath.MaxShields`.
- The running season's theme switches the game's environment (`applyEnvironment` in `js/app.js`, the renderer's
  `setEnvironment`); unknown themes render as the meadow.

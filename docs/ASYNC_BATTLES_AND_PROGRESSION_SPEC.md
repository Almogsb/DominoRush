# DOMINO RUSH – CONTINUATION SPEC: ASYNC BATTLES, ECONOMY & PROGRESSION

## 0. Instructions for Copilot (read first)

This document EXTENDS the existing Domino Rush project and the previously provided specs (core build spec and VISUAL_ANIMATION_REQUIREMENTS.md).

- Do NOT restart the project or rewrite working systems.
- First inspect the current codebase, map what already exists, and list the gaps against this document.
- Propose a short implementation plan, then implement incrementally, one phase at a time (see section 12).
- Preserve all existing rules: PLACE / TOPPLE, turns, stone powers, combinations, chain reactions, Legacy stones, Mystery Stone (always positive), animation modes NORMAL / FAST / SKIP.
- Development environment constraints (Elbit): work fully offline, no internet access, no new external libraries, SDKs, packages, assets or plugins unless already approved. A free or open-source license is NOT automatically an approval. If something requires an unapproved dependency, implement it with existing approved technologies or document it as a future item.
- Everything must be license-free or permissively licensed and zero-cost for development (database, tools, hosting assumptions, etc.).
- All gameplay numbers must live in configuration files (e.g. `config/*.json`), never hard-coded.

## 1. Game Vision Summary

Domino Rush is a luck-based game for Web, iOS and Android, with an original visual identity in 2.5D stylized cartoon style. Coin Master is the quality and architecture benchmark only. Do not copy its assets or designs.

Core loop: PLACE random power stones (1 turn each), then TOPPLE to realize rewards.

Rewards from TOPPLE feed three progression tracks:

| Track | Purpose | Resets? |
|---|---|---|
| Domino Machine | Permanent power and capabilities | Never |
| Domino Empire | Permanent visual achievement (buildings) | Never |
| Monthly Adventure | Seasonal competition, collections, quests | Every month |

Ultimate goal: become a "Domino Legend", shown through Machine Power, Empire Prestige and Seasonal Rank.

## 2. New Stone Types: ATTACK and SHIELD

Add two stone types to the stone catalog (configurable weights, visuals and effects):

**ATTACK Stone**
- On TOPPLE, the stones in the sequence grant attack charges.
- The attack reward multiplier depends on the number of ATTACK stones in the toppled sequence.
- Consecutive ATTACK stones give a higher multiplier than scattered ones, consistent with the existing streak and collection bonus logic.
- Example config (all values configurable):
  - 1 ATTACK stone → 1 attack, x1
  - 2 → 1 attack, x2
  - 3 → 1 attack, x3
  - 3 consecutive → 1 attack, x4
  - 5+ consecutive → 1 attack, x6 (cap via `maxAttackMultiplier`)
- Chain-reaction stones that re-trigger ATTACK stones may increase the multiplier, but always respect `maxAttackMultiplier`.

**SHIELD Stone**
- On TOPPLE, grants shields to the player.
- Shields are stored up to `maxShields` (start value e.g. 3, upgradable via the Domino Machine up to a configured cap).
- Shields beyond capacity convert to a configured small coin reward (no waste).
- Shields are acquired before and independently of any attack. This is the defender's only preparation, and no real-time interaction is required.

## 3. Asynchronous One-Sided Attack System

No synchronization between users is required. The defender never needs to be online.

### 3.1 Attack flow
1. The player has at least one attack charge (from ATTACK stones).
2. Target selection: server provides candidates (random eligible player, friend, or "revenge" target from the attack log). Selection rules are configurable (level range, cooldown per target, no self-attack).
3. When the attack starts, the server creates an `AttackSession`:
   - Snapshots the target's shield count at this moment.
   - Locks the attack charge (cannot be used twice).
   - Generates a server seed for the timing mini-game.
   - Stores the attack multiplier earned from the domino sequence.
4. The attacker plays the timing mini-game (section 4).
5. The client submits the input to the server.
6. The server validates and calculates the final result authoritatively.
7. The server applies results to the attacker, consumes the defender's shield (if any), records the event, and queues a notification for the defender.
8. The client plays the result animation based on the server result only.

### 3.2 Shield effect on the multiplier
Shields do not fully block an attack. They reduce the multiplier in a defined, configurable way:

```
shieldFactor = max(minShieldFactor, 1 - shieldReductionPerShield * targetShields)
effectiveMultiplier = max(1, attackMultiplier * shieldFactor)
```

Default config suggestion: `shieldReductionPerShield = 0.25`, `minShieldFactor = 0.25`.

- Each received attack consumes `shieldsConsumedPerAttack` shields (default 1) from the defender, using the snapshot to prevent race conditions.
- Concurrent attacks on the same defender must be handled transactionally, so the same shield can never be consumed twice.

### 3.3 Reward formula

```
attackReward = baseAttackReward(attackerLevel)
             * effectiveMultiplier
             * timingBonus
```

Round the result and clamp it to `maxAttackRewardPerAttack`.

### 3.4 Defender impact (configurable)
- `defenderLossEnabled` (default true): the defender loses a limited amount of coins.
- Loss is capped by `defenderMaxLossPercent` of balance, `defenderDailyLossCap`, and never reduces the balance below `protectedCoinFloor`.
- The defender receives an entry in the attack log with a revenge option.
- The attacker's reward is NOT required to equal the defender's loss. These values are separate.

## 4. PERFECT Timing Mini-Game (skill-based)

The main domino engine stays pure luck. The attack mini-game is skill-based, short and simple.

- Duration: one attempt, around 3 seconds (configurable).
- A marker moves along a bar with a target zone. The player taps once.
- Zones (configurable widths and bonuses):

| Result | Zone | timingBonus |
|---|---|---|
| PERFECT | narrow center | e.g. x2.0 |
| GREAT | around center | e.g. x1.5 |
| GOOD | wider | e.g. x1.2 |
| MISS | outside | x1.0 (attack still succeeds) |

- The marker speed and pattern come from the server seed, so the server can reproduce the marker position at any time.
- The client sends only the elapsed time of the tap relative to session start, never the result.
- The server computes the zone from seed and elapsed time.
- Anti-cheat:
  - Reject expired sessions.
  - Reject impossible timings (below a minimum human reaction time or after the timeout).
  - Each session ID can be used only once.
  - Record statistics so suspicious PERFECT rates can be flagged.
- PERFECT must be a real skill result. Never fake or randomize it.
- If the attacker closes the app mid-session, the session resolves as MISS after the timeout, and the charge is not lost without a result.

## 5. Economy: Strict Separation of Coins and Gems

**Coins (progression currency)**
- Main source: TOPPLE and attacks.
- Used for: Domino Machine upgrades, Empire buildings, turn capacity upgrades, Legacy upgrades, unlocking worlds.

**Gems (premium currency)**
- Sources: daily rewards, achievements, quests, events, and in-app purchases (purchase integration is a future phase, stub only).
- Used for: extra turns, cosmetic skins, TOPPLE effects, speed-ups, special packs.

Rules:
- No direct conversion from Coins to Gems.
- Gems → Coins only through defined packs (configurable).
- Money may accelerate permanent progression, but must NOT buy direct wins in monthly rankings or in the timing mini-game.
- Every currency change goes through a single server-side ledger with transaction type, amount, source and idempotency key.

## 6. Daily Gift and Login Streak

- One daily gift per calendar day (server time, configurable reset hour).
- 7-day streak cycle with escalating rewards (configurable table: coins, gems, turns, stone chest, Legacy stone, special chest).
- After day 7 the cycle restarts.
- Missing one day: configurable grace (`streakGraceDays`, default 1) instead of a full reset.
- Monthly login collection: each daily login grants a piece of the current season's collectible set. Completing the set grants a seasonal reward.

## 7. Monthly Adventure (Season Engine)

Each month a new adventure opens (e.g. Golden Temple, Frozen Kingdom, Space Invasion, Dragon Awakening), all running on the same engine.

Each season contains:
- Visual theme (asset set ID)
- Seasonal collection
- Daily, weekly and monthly quests
- Seasonal reward track (free track, with a premium track as a future stub)
- Seasonal leaderboard
- Season completion reward
- Seasonal Relic (permanent cosmetic, title or achievement, with no competitive power)

Reset rules:
- At season end, seasonal points, seasonal progress and the seasonal leaderboard reset for everyone.
- The Domino Machine, Empire, Coins, Gems, Relics and achievements are kept.
- Completing past seasons may unlock options in future seasons (linked seasons), without giving competitive power.
- Seasonal scoring must be fair. It must not scale directly with permanent machine power. Use quest-based scoring with uniform targets.

Quests are generated from templates plus parameter ranges, not written by hand. Example templates:
- Collect X {stoneType} stones
- Complete X TOPPLEs with at least Y stones
- Trigger X chain reactions
- Earn X seasonal tokens
- Perform X attacks / achieve X PERFECT hits
- Collect X shields

Seasons are defined as data files (`config/seasons/*.json`), so a new month requires configuration and assets only, without code changes.

## 8. Permanent Progression: Machine and Empire

### 8.1 Domino Machine upgrades (permanent)
Upgrade tracks:
- Capacity (max stored turns)
- Stone Discovery (unlock stone families)
- Chain Mastery (chain-reaction abilities)
- Legacy Vault (active Legacy slots)
- Reward Engine (TOPPLE reward bonus)
- Shield Capacity (max shields)

Costs are formula-based:

```
cost(level) = baseCost * growthFactor ^ level
```

Bonuses use diminishing returns. Every track has a configurable cap or soft cap to prevent runaway inflation.

### 8.2 Domino Empire (permanent)
- Building families (e.g. Palace, Lightning Tower, Legacy Temple, Chain Reactor, Bridges, Gardens, Statues).
- Each building has levels with visual layers (base → towers → statues → effects).
- Some buildings unlock gameplay features (for example, Lightning Tower unlocks new lightning effects), using small bounded bonuses.
- Prestige tiers (Empire I, II, III...): completing a set of buildings unlocks the next tier with a new visual variation, without deleting progress.

## 9. Infinite Progression Without Infinite Content (Procedural Progression Engine)

I cannot hand-build unlimited content. The system must generate progression from existing building blocks:

- Worlds, buildings, quests and upgrade levels are produced by combining templates, asset variants (color, decorations, effects) and parameter formulas.
- A `ProgressionGenerator` service takes `(playerLevel, worldIndex, seed)` and deterministically returns the next targets, costs and visual variant IDs from the existing asset pool.
- When the hand-made worlds run out, worlds continue procedurally by recombining existing themes and asset variants, with scaling numbers.
- Variety is limited to prepared assets and rules. Do not attempt to generate new art at runtime.
- All generation must be deterministic and unit-testable.

## 10. Notifications

Implement a notification queue (local and in-app first; push notifications are a future phase that requires approved services):
- Turns are full
- Daily gift available or streak at risk
- You were attacked (with revenge option)
- Shield consumed
- Season ending soon / new season started
- Quest completed

Rules:
- Per-type and per-day caps (configurable) to avoid spamming
- Quiet hours
- A session-length reminder after a configurable play time (default 2 hours) suggesting a break

## 11. Data Model and API (minimum additions)

Entities:
- `PlayerInventory`: attackCharges, shields, maxShields
- `AttackCharge`: id, multiplier, sourceToppleId, status
- `AttackSession`: id, attackerId, targetId, targetShieldSnapshot, seed, createdAt, expiresAt, status
- `AttackResult`: sessionId, timingZone, effectiveMultiplier, attackerReward, defenderLoss, shieldsConsumed
- `AttackLog`: entries for attacker and defender (revenge source)
- `CurrencyLedger`: id, playerId, currency, amount, reason, idempotencyKey, timestamp
- `DailyRewardState`: streakDay, lastClaimDate, graceUsed
- `Season`, `SeasonProgress`, `QuestInstance`, `SeasonLeaderboardEntry`, `Relic`
- `MachineUpgradeState`, `EmpireBuildingState`, `PrestigeTier`

Endpoints (or service methods if still local-only):
- `POST /attack/start` → session (seed, target info, shield snapshot, multiplier)
- `POST /attack/submit` → server-calculated result
- `GET /attack/log`
- `POST /daily/claim`
- `GET /season/current`, `POST /season/quest/claim`
- `POST /machine/upgrade`, `POST /empire/build`

All state-changing calls must be idempotent and server-authoritative. The client never decides rewards.

## 12. Implementation Phases

1. Gap analysis of the current code against this document, plus a short plan.
2. Economy ledger plus strict Coins/Gems separation.
3. ATTACK and SHIELD stones in the stone catalog, with TOPPLE granting charges and shields.
4. Attack session, shield snapshot, multiplier formula and defender impact (server logic plus tests).
5. PERFECT timing mini-game (client UI, server validation and anti-cheat).
6. Attack log, revenge flow and attack and shield animations, following VISUAL_ANIMATION_REQUIREMENTS.md.
7. Daily gift and streak.
8. Domino Machine upgrade tracks.
9. Empire buildings and prestige tiers.
10. Season engine, quest templates, seasonal leaderboard and reset job.
11. Procedural Progression Engine.
12. Notification queue with caps and break reminder.

## 13. Required Tests

- Attack charge can be used exactly once, including under concurrent requests.
- The shield snapshot is used, and the same shield is never consumed twice under concurrent attacks.
- Multiplier formula: correct values, the floor is 1, and caps are respected.
- Timing validation: correct zone from seed and elapsed time; reject expired, replayed or impossible inputs.
- Defender loss never exceeds caps and never goes below the protected floor.
- Ledger: no duplicate rewards with the same idempotency key.
- Daily streak: normal progression, grace day and cycle restart.
- Season reset keeps permanent progress and resets seasonal data.
- Procedural generator is deterministic for the same input.
- Animation modes NORMAL / FAST / SKIP never change results.
- Mystery Stone outcomes are always positive.

## 14. Definition of Done for this Phase

- All features are driven by configuration and documented in `docs/`.
- Everything builds and runs offline with approved technologies only.
- Existing functionality is unchanged, and all existing tests still pass.
- New logic is covered by unit tests.
- Open balancing questions are listed in `docs/BALANCING_TODO.md` instead of being guessed silently.

Start with step 1: analyze the existing project and report the gap list and plan before changing code.
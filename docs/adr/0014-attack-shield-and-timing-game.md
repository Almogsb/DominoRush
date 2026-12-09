# ADR-0014: ATTACK and SHIELD stones, asynchronous attacks and the timing game

Status: accepted (2026-12-08). Continuation spec sections 2-5. Specs: `BAT-01`..`BAT-08`, `TIM-01`, `TIM-02`, `ECO-01`.

## Decisions

1. **Grants at TOPPLE.** `BattleStage` runs after the progression stage. Only stones that actually activated count (a
   safety stop leaves later stones out). Wilds are not ATTACK stones. A Chain replay of an ATTACK or SHIELD stone counts
   again when `replaysCount` / `replaysGrant` say so. One charge per TOPPLE; its multiplier is the larger of the count
   step and the consecutive step, capped by `maxAttackMultiplier`. Shields fill up to `startMax` plus the Machine's
   Shield Capacity bonus (never above `cap`). A charge or shields with no room become Coins as ordinary run ledger
   entries (source type `Battle`, not guaranteed: they depend on the state at TOPPLE, which the preview does not know).
   The run records a `ToppleBattle` (run schema 5, sealed by the outcome hash). The timeline adds `AttackCharge` and
   `ShieldGain` events (version 5), which the client presents with the theme's `attackCharge` / `shieldGain` effects.
2. **Sessions.** `attack/start` locks the oldest charge, chooses the target, freezes the target's shield count, the
   multiplier, the base reward (from the attacker's level) and the timing seed. Targets are real players within
   `levelRange` and off cooldown, read without locks; practice rivals (per player and day, from config) fill in when
   none is eligible, which is always the case in the single-player mode. Revenge targets the attacker of a defender
   log line within `revengeWindowSeconds`, ignoring cooldown and level range, once.
3. **Two players, never two locks.** `attack/submit` judges the tap first (an impossible tap is refused and changes
   nothing), then commits the defender's impact under the defender's lock alone, then commits the attacker under the
   attacker's lock. The impact (shields consumed, at most those left; loss capped by share of base, share of balance,
   daily cap and protected floor) does not depend on the tap and is stored per session in `BattleState.Incoming`, so a
   retry or a concurrent submit can never hit the defender twice or consume a shield twice. The defender's commit
   carries its own idempotency record (`defend_<session>`), so the audit checks its ledger like any intent.
4. **Timing game.** The client receives the marker pattern (period, phase, direction), never the seed, and reports only
   the elapsed milliseconds of the tap. The server recomputes the marker with integer arithmetic (`BattleMath.MarkerAt`,
   mirrored in `battle.js`), and refuses taps faster than `minReactionMs`, after `durationMs` or later than it has
   itself observed plus `clockSlackMs`. An expired session resolves as MISS (x1) whatever the tap. PERFECT rates above
   the configured threshold flag the player for review without changing any result.
5. **Currency ledger.** Every Coin and Gem change goes through `Economy.Apply` (or `Economy.RecordApplied` for TOPPLE),
   with a policy table: Coins never become Gems, Gems become Coins only through configured packs, money may only ever
   credit Gems. The audit verifies, for every intent, that each wallet balance moved by exactly the ledger's net.

## Consequences

- A crash between the defender's and the attacker's commit leaves the session open; the next submit applies the stored
  impact again (no change) and resolves the attacker.
- A bot that reads the pattern can always tap PERFECT; the statistics flag is the mitigation (spec 4).
- Machine and Empire bonuses are computed by `MetaEffects.Compute`; Shield Capacity is consumed by `BattleMath.MaxShields`,
  the others by PLACE, TOPPLE and the preview through `MetaTuning` and `RewardEngineStage`.

# ADR-0033: Bonus turns may exceed capacity

Status: accepted, 2026-12-14 (product owner decision).

## Context

Turns regenerate up to `turns.startingCapacity` (30 by default), but bonuses can grant extra turns:
daily gifts, Gem packs and dev grants. The old rule treated capacity as a hard ceiling, so a gift
that offered 10 turns with only 3 free added just 3. The product owner wants those bonus turns kept:
capacity is the regeneration target, not a wallet cap.

## Decision

- `current` may be greater than `capacity`. A bonus (daily gift, Gem pack, quest or any future grant)
  adds its turns in full. `TurnMath.Add` performs the addition, bounded only by `int.MaxValue`.
- Free regeneration adds turns only while `current < capacity`, and never reduces a wallet that is
  already full or above capacity. `nextTurnAt` is null when `current >= capacity`.
- The saved-state invariant allows any non-negative `current`; `capacity` stays positive.
- PLACE, TOPPLE and capacity upgrades keep their existing rules. A capacity upgrade still adds unused
  room and does not fill it.
- No config value changes: v10 remains the active config.

## Consequences

- A player with 30/30 who receives a 200-turn quest bonus has 230 turns and can spend all of them.
  Regeneration is paused until the wallet falls below 30.
- Daily gift and Gem-pack answers report the full turns granted; the client no longer says that turns
  did not fit.
- `TURN-06`, `DAY-05`, `ECO-01` and `DEV-06` cover over-capacity wallets, full grants and paused
  regeneration.

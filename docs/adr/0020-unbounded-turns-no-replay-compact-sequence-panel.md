# ADR-0020: Unbounded turns, no replay control and a compact sequence panel

Status: accepted, 2026-12-09 (product owner decision).

## Context

Three product issues came out of live play:

1. The sandbox showed a 500-stone / 1,000-turn ceiling. The turn economy must not end: a player
   should be able to keep earning turns and keep upgrading the wallet forever. The old
   `turns.maxCapacity` of 1,000 was a technical ceiling presented as a game limit.
2. The "Replay last TOPPLE" control had no real use in the game. The server still keeps runs and
   replays them for determinism and audit (`GET /api/v1/topples/{runId}`), but the player-facing
   control is noise.
3. Hovering the placed-stones strip opened a full tooltip of every stone after a short delay, even
   when the pointer was only passing over stones that had already fallen. It gave nothing and
   interrupted play.

## Decision

### Turns (config v7)

- `turns.maxCapacity` is nullable. `null` means **no ceiling**: capacity upgrades and regeneration
  continue for as long as the player plays. Capacity is only how many turns can be banked at once;
  total turns have no end.
- The economy expresses this by making the Charge capacity upgrade an unlimited sink: step 5 turns,
  cost 40, 60, 80, ... Charge, with no maximum upgrade count.
- The per-run technical sequence cap rises from 500 to **2,000 stones** in v7. It is a safety bound
  for time and memory, not an economy limit; the caps rise with it (`maxAbilityExecutions` 4,000,
  `maxRewardEvents` 20,000).
- v6 stays frozen. v7 is a copy of v6 with only these values changed, so all earlier sequences and
  replays keep their values.

### Replay

- Remove the rail "Replay" button and the summary "Replay" button, and the client code behind them.
- Keep the server run store and `GET /api/v1/topples/{runId}`: replaying a saved run is a determinism
  and audit guarantee (TOP-04, VIS-04) and still returns the exact original result.
- A summary after a TOPPLE is still shown; it says "Granted once" and has one Continue action.

### Sequence panel

- The compact strip is always the default. It scrolls sideways with the scrollbar, a drag or the
  mouse wheel and never opens on pointer movement.
- The explicit **All stones** button (or a deliberate click on the strip) opens the full grid with
  every stone, the existing arrow-key inspection and Escape to close.
- This keeps both requested options in one design: a dedicated button to see all stones, and a small
  strip that can be scrolled to see the whole sequence.

## Consequences

- `CapacityUpgradeView.maxCapacity` is nullable; the client shows "Unbounded" only if a future
  config ever reports a maximum.
- The validator and Machine Capacity track accept `maxCapacity: null` and skip the ceiling checks.
- `TURN-03` ("a long absence never exceeds capacity") still holds: capacity is the wallet's own
  value, which grows with upgrades.
- The 500-stone fixtures and performance specs remain valid; the 2,000 cap is a new safety bound.

## Specs

- `CFG-01` accepts v7 as active.
- `PLACE-07` enforces the new technical maximum.
- `UPG-02` and `MCH-06` still cover the capped path (v1-v6) and the unbounded path (v7).
- `A11Y-02` now expects focus to return to PLACE or TOPPLE.
- `JS-SEQ-02` still covers the explicit open, keyboard inspection and close.

# ADR-0030: Machine and Empire bonuses stay live

Status: accepted, 2026-12-10 (prototype owner decision, recorded here 2026-12-14).

## Context

`docs/BALANCING_TODO.md` B-13 asks whether the Machine and Empire bonuses should lock into a
sequence at its first PLACE, like the Legacy loadout, or stay live. The Legacy loadout is frozen
when a sequence starts (`ADR-0010`), so a purchase cannot change an in-flight sequence.

Two behaviours were possible:

- **Live:** `MetaTuning.For(state, config)` is read at every PLACE and again when the TOPPLE
  resolves, so an upgrade bought during a sequence affects the next PLACE and the next TOPPLE.
- **Locked:** the effective `MetaTuning` values would be captured in the sequence snapshot and used
  by PLACE, TOPPLE and the preview, with a spec proving that an upgrade cannot change an in-flight
  sequence.

## Decision

The bonuses stay **live**. An upgrade affects the next PLACE and the next TOPPLE in the current
sequence; nothing is captured in the sequence snapshot.

Implementation already matches this decision:

- `src/DominoRush.Domain/Rules/MetaTuning.cs` states the bonuses are live.
- `src/DominoRush.Domain/Rules/PlaceRules.cs` applies `MetaTuning.For` on every PLACE.
- `src/DominoRush.Application/UseCases.cs` builds the progress snapshot at TOPPLE time, and
  `src/DominoRush.Domain/Rules/ToppleResolver.cs` applies the then-current bonuses.
- `MCH-10` covers the bonus application.

No config value changes, so the active `config/game-config.v8.json` remains as released and no new
config version is created.

## Consequences

- A player who buys an upgrade mid-sequence sees it in the next PLACE; the preview follows the
  same live values, so preview and outcome stay consistent.
- Unlike the Legacy loadout there is no "locked at first PLACE" invariant to enforce. A future
  change to lock the bonuses needs the snapshot field, the preview path and an audit/spec check,
  and it is a new config version if values change.

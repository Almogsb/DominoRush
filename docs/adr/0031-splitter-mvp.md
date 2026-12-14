# ADR-0031: Splitter MVP (forward reward split)

Status: accepted, 2026-12-14.

## Context

The deferred Splitter track (ADR-0029) needs branching, which would change the deterministic
sequence, outcome hash and renderer. A safe first slice can add the Splitter stone without branching:
it pushes a share of its own base rewards to the next stones.

## Decision

- `KnownAbilities.Splitter` is a reaction with `targets` (1..MaxReactionTargets) and `percent`.
- When a Splitter stone fires, it targets the immediately following stones (never wraps, never past
  the end) and grants `Scale(its own base amount, percent)` at each target. The target's own base is
  untouched. The grants use the existing `Reaction` ledger source and `reaction:NNNN` rule ids, so the
  audit, replay and outcome hash need no new schema.
- `config/game-config.v9.json` adds the ability and a **disabled** `splitter` stone (unlock 99,
  `stone-magnet` token). The active config stays behavior-identical; a spec enables the stone to prove
  the mechanic. No released config is edited.
- The Splitter is deterministic, bounded by `targets` and the existing reward/execution caps; it
  never fires without a forward target and never reads variation.

## Consequences

- `SPL-01` proves forward targets, the floor-scaled 2 Coins grants, the target cap, the empty-target
  refusal, run invariants and the outcome hash seal.
- Branching tracks (parallel sequences, extra draws) remain a post-v1 design and are not implied by
  this MVP.

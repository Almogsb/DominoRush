# ADR-0032: Raise the per-run sequence safety bound to 10,000 stones

Status: accepted, 2026-12-14 (product owner decision).

## Context

The product owner asked for no maximum number of turns before a TOPPLE: the run should be infinite.
v7 raised the per-run technical sequence bound from 500 to 2,000 stones (ADR-0020), and that value
still reads as a gameplay limit even though it is a safety bound.

The engine stores every stone in arrays, and a TOPPLE resolves a bounded amount of work. A literal
infinity would remove the memory and time guarantees, so the bound can only be raised to the largest
value the config schema, validator, reward caps and preview already support.

## Decision

- `sequence.maxTechnicalLength` becomes **10,000** in `config/game-config.v10.json`, the engine
  maximum (`GameConfigValidator.MaxAllowedSequenceLength`, the schema maximum and the dev-field
  maximum). This is 20 times the previous play-test ceiling and is not reachable through ordinary
  play: turns regenerate every 180 seconds and capacity must be banked first.
- The matching safety caps scale with it: `caps.maxAbilityExecutions` 20,000 and
  `caps.maxRewardEvents` 100,000. They stay within the validator's performance bound.
- v9 stays frozen. v10 is a copy of v9 with only these values changed, so earlier sequences and
  replays keep their values (ADR-0006).
- The dev sandbox keeps the same maximum and the "Place N stones" and simulation fields accept it, so
  the bound can be exercised without editing the config.

## Consequences

- No 2,000-stone wall remains. A sequence can run up to 10,000 stones, which is effectively unlimited
  for play; the value is a technical guardrail, not an economy limit.
- `CFG-01`, `PLACE-07` and `DEV-01` cover v10 as the active config and the raised maximum.
- The presentation cap (ADR-0021) is unchanged: a long TOPPLE still plays in at most 2.8 s Normal and
  1.12 s Fast.

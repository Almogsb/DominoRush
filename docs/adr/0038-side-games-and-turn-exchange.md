# ADR-0038: Side-game events with a two-way turn exchange

Status: accepted, 2026-12-15 (product owner decision).

## Context

The product owner wants many temporary side games (48 h, 72 h, a week, a month, two months) that
exchange turns with Domino Rush: playing Domino grants turns in the side game, and side-game progress
grants Domino turns. The first game is a merge board (two equal pieces become the next tier, up to
about 2^12 or 2^13) that must connect to the existing economy.

The engine already has config-versioned live event windows, a server-authoritative turn wallet and an
idempotent meta-mutation protocol. It does not have a second wallet, side-game state or a generic
side-game contract.

## Decision

- Side games are config-driven events with explicit UTC windows and their own per-event run state.
- A generic envelope owns the side wallet, earning rules, action costs, rewards, caps and milestones.
  A game kind supplies only deterministic rules (the first is `Merge`).
- Domino -> side: a qualifying TOPPLE grants side turns under the event's `earn` block, capped per
  event. Side -> Domino: actions/milestones grant Domino turns through `TurnMath.Add`; bonus turns may
  exceed capacity per ADR-0033.
- The merge board is a configurable integer grid. `spawn` costs one merge turn and adds a tier-1
  piece; `merge` is free and combines two equal pieces into the next tier; the reward table is
  config. No randomness is needed.
- Config v11 carries the first event and game. v10 stays frozen (ADR-0006). Every run is revision
  checked, idempotent and audited.
- Validation must bound the loop: earn and reward rates, side-turn balances and per-event Domino-turn
  rewards have hard caps, so a side game cannot mint unbounded main turns.

## Consequences

- The foundation is data-driven: adding a game later means a new `kind`, a pure rules class, a UI
  module and config, not a new wallet or persistence format.
- Player files gain an additive `SideGames` section; older files load without it.
- The first slice can ship without a public UI as domain/config scaffolding, then add the API and
  screen. No existing sequence, run hash or replay changes.
- Balance is prototype until the incentive simulation covers the side-game loop.

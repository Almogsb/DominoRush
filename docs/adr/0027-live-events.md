# ADR-0027: Live event windows (MVP)

Status: accepted, 2026-12-09.

## Context

Config v8 adds a lightweight live-event schedule. A full event economy (temporary reward modifiers, event
currencies, special quests) changes outcomes and needs its own audit/replay design. The first slice must
be useful without weakening determinism.

## Decision

- `config/game-config.v8.json` adds an optional `events` array. Each event has an id, a title, a
  half-open UTC window `[startsAt, endsAt)` and an optional theme name.
- Validation refuses duplicate ids, empty titles, inverted windows and overlapping events; at most one
  event is active.
- The server exposes the active event in bootstrap; the client shows a banner with the end time and
  uses the event theme when present, otherwise the season theme.
- Events do **not** change rewards, probabilities, turns or progression in this slice. The committed
  run, audit, replay and outcome hash are untouched, so an event cannot make a replay disagree.
- v7 stays frozen; v8 is a copy of v7 plus the empty events array. An operator editing v8 is refused
  once sequences have started with it, exactly like every released config.

## Consequences

- `EVT-01` proves the half-open window, inclusive start, exclusive end, active selection, overlap
  refusal, inverted-window refusal and empty-title refusal.
- A future economic event is a new config version with explicit modifiers and a run/audit field; it is
  not an edit of v8.

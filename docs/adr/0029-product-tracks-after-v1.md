# ADR-0029: Product tracks after v1

Status: accepted, 2026-12-09.

## Decision

The prototype closes at v1 with the live-event window MVP (ADR-0027). Three larger tracks remain
product decisions, not hidden engineering gaps:

- **Splitter and branching tracks (#17).** Branching changes the deterministic sequence model, the
  outcome hash, replay and the renderer. It needs a written design that proves determinism, caps the
  branch growth and defines the ledger source. It is not implemented in v1.
- **Groups and social (#16).** A friend graph needs consent, blocking, moderation, privacy and a
  cross-player data store. A one-way friend list would be a misleading shadow of the feature. It is
  not implemented in v1.
- **Economic live events.** The v1 event windows only change the banner/environment. Reward or
  probability modifiers need a new config version and a run/audit field; they are not an edit of v8.

Each track can be reopened with a spec and acceptance tests. `TASKS.md`, `docs/ROADMAP.md` and the
GitHub issues remain the record; nothing in the current game pretends these features exist.

## Consequences

- v1.0.0 is a complete, verified prototype, not a promise of every deferred feature.
- A future track starts with a spec/ADR, then code, then the same full verification.

# ADR-0043: Build/topple is the core; the server owns the chain

Status: accepted by delegation, 2026-12-17. Re-baselined from the 10/10 master roadmap.

## Context

The v15 endless line is a complete, well-tested prototype, but the 10/10 master roadmap re-baselines the product to a
**premium 3D build-and-topple** game (D6). The line becomes a hidden, feature-frozen legacy mode for existing players
(D13, D22). ADR-0042 deferred Unity and made the web line the pilot; that decision covered the previous core and does
not describe the new product.

The new core needs one unambiguous authority. If Unity ran rigid-body physics and the server trusted the result, a
device frame rate or physics version could change stars and rewards. If the server only validated placements and let
the client decide the chain, a modified client could mint rewards.

## Decision

1. **Build/topple is the core.** The player builds a guided 3D run and commits once; the server resolves the chain.
2. **The server chain solver is authoritative** (D7). Unity physics and VFX are presentation only; Unity replays the
   server's ordered `events[]` and never invents an outcome.
3. **Levels are versioned JSON content**, separate from the economy config: `config/build/levels/*.json` schema 1. A
   released `(levelId, levelVersion)` is immutable.
4. **Placements are validated server-side**: slot, budget, inventory, stone type and orientation. An invalid level or
   run is rejected with stable codes and produces no partial timeline.
5. **The outcome is hash-bound** over seed, level identity, placements, score, stars and status. A replay must
   reproduce the hash; a mismatch is P0.
6. **The web line is the hidden legacy mode** (Settings → Legacy): feature-frozen, no new content, no purchases and no
   cross-mode currency. Legacy endpoints stay for existing runs and rollback/audit; attack/tower routes are server-only.
7. **Unity 6 is the product client** (D1). Its greybox/parity gate still needs the editor, licensing and asset pipeline,
   so server and content work proceed first; ADR-0042's deferral remains an execution note, not the product direction.

## Consequences

- `BuildSolver` and `BuildLevelCodec` ship now with `BLD-01..34`; a five-stone Sunny Valley run is the proof.
- The v15 line and its configs stay untouched and replayable; no migration rewrites legacy state.
- Phase 1 added server-owned build sessions, committed-run persistence (file, SQLite and PostgreSQL), the replay read and per-player stars; the Unity scenes remain.
- Balance changes ship as a new level version and, later, a new build/topple config version. Silent edits to a released
  run are forbidden.
- A solver/visual divergence that changes score, stars, gems or rewards is a P0, not a balance tweak.

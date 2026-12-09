# ADR-0009: Perfect Topple targets — deterministic generation and guaranteed feasibility

- Status: Accepted (2026-12-09)
- Context: Spec 6.3 asks for a Perfect Topple goal that is always achievable, never expires or breaks in the middle
  of a sequence, is claimed only by a TOPPLE that meets it, and is validated so that no impossible target can ship.
  Targets must not use unseeded randomness and must not depend on the client.

## Decision

1. **Templates in config.** `perfectTopple.targets` lists templates of three kinds: `CountAtLeast` (at least N of a
   stone), `Adjacent` (N of a stone in a row) and `DistinctTypes` (N different stone types), each with a weight and an
   optional `minLength` (never below the qualifying length). `perfectTopple.rewards` (positive amounts) and
   `perfectTopple.charge` are paid on a claim; at least one of them must be positive. v4: gold-rush (8 Gold in 15+
   stones), gem-trio (3 Gems in 12+), twin-fire (2 Fire in a row), rainbow (5 types), cold-pair (2 Freeze in 10+),
   magnet-field (2 Magnet in 10+); reward 30 Coins + 10 Charge.
2. **Feasible by construction.** A template is feasible at a level when its stones are enabled, implemented and
   unlocked at that level (for `DistinctTypes`: enough drawable types), and its count and length fit the maximum
   sequence length. A target is drawn only from the templates feasible at the player's level, so the player can
   always meet it with stones they can draw.
3. **Deterministic and persisted.** The target is drawn by weight from its own random stream (purpose
   `perfect-target`, context `perfect|{playerId}|{generation}`) and saved in `PlayerState.PerfectTarget` as a frozen
   copy (template, count, minimum length, reward, Charge), with `PerfectGeneration` counting targets drawn so far
   (invariant: the target's generation is below the counter). A new player, or a save from before Phase 4, gets
   generation 0 at its first read; the same seed always gives the same target.
4. **Claim.** A TOPPLE claims the target only when it is qualifying and meets it (count reached and at least
   `minLength` stones). The claim pays the frozen reward as `Perfect` ledger entries (guaranteed, one bonus stage in
   the timeline) plus its Charge, counts in `PerfectClaims`, and draws the next target (next generation) from the
   config the next sequence starts with, at the level the TOPPLE reached. An unmet or short TOPPLE keeps the target:
   it never expires. It is replaced early only when the next config can no longer draw its stones.
5. **Validation.** The semantic validator (and therefore `POST /api/v1/admin/config/validate`) reports every
   template that is infeasible even at the highest level as "impossible Perfect target", and refuses a config whose
   templates are all impossible at the starting level.
6. **Preview and API.** The preview shows the target's progress (count, length, met, claimable); the bootstrap shows
   the target with a description; the TOPPLE response records the result (`progress.perfect`) and the next target.
   Dev tools can draw a new target for the dev player (`POST /api/v1/dev/player/new-perfect-target`, audited as Other).

## Consequences

- No player can be handed a target they cannot meet, and a config change cannot strand one mid-sequence.
- The target, its result and the next target are sealed in the run's outcome hash (DET-04).
- Specs: PFT-01 (generation, feasibility, determinism), PFT-02 (claim once, keep when unmet), PFT-03 (use cases,
  validator, admin endpoint), PRV-03 (preview), JS-PRG-01/02 (presentation of the claim).

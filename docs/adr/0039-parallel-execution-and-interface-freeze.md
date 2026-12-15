# ADR-0039: Parallel execution model, lanes and the interface freeze

Status: accepted, 2026-12-14 (program decision; the companion plan is the source).

## Context

The product needs eight workstreams at once (contracts, identity, client platform, experience,
economy, social/live ops, data/scale, assurance/release) against one small repository. The blueprint
(`docs/ROADMAP.md` and the planning companion) is the scope and critical path; it is not edited by
this decision. Today several lanes would collide on the same files: `ServerApp.cs`,
`ApiInfrastructure.cs`, `index.html`, `js/api.js`, `FileGameConfigProvider.cs` and the config files.
The current working tree already carries an uncommitted PWA/static-delivery slice, config v10 and a
deployment stack, so an unmanaged parallel start would overwrite live work.

## Decision

1. **Lanes own paths, not features.** The ownership map and collision list are in
   `docs/parallel/OWNERSHIP.md`. A lane may change only its owned paths; a cross-lane change needs a
   contract change and the contract owner's review.
2. **The contract pack freezes at G0.** `contracts/` holds the API inventory, the error registry and
   the OpenAPI draft. After G0, a contract change is a versioned event, never a quiet edit. See
   ADR-0040.
3. **No file is owned by two lanes.** Multi-purpose files are split first (PX-02) or frozen behind an
   interface. Paired editing is forbidden until the split lands.
4. **Waves, not a big bang.** W0 (truth and contracts), W1 (trust and shell), W2 (playable vertical
   slice), W3 (commercial loop), W4 (store and scale). Each wave closes through an evidence bundle
   in `docs/parallel/gates/GN.md`; no gate passes on a document alone.
5. **Five background guilds** (contract/architecture, security, performance/accessibility, economy/data,
   reliability/cost) run continuously and may fail a gate. Their checks are recorded in the same
   evidence bundles.
6. **Protect in-flight work.** The uncommitted files listed in the ownership map are owned by their
   author until committed or explicitly handed over. A lane may not rebuild the PWA/static-delivery
   slice; it audits and hardens it (PX-11/PX-12).
7. **Decisions have one record.** Open product/engineering decisions are tracked in
   `docs/parallel/DECISIONS.md` and close through an ADR. Numbers are claimed in
   `docs/parallel/OWNERSHIP.md` before an ADR file is written; this decision took 0039 (operating
   model) and 0034 (generated facts), and the contract pack is ADR-0040.
8. **Version numbers are reserved now.** Config v10 and ADR-0032 are frozen as shipped. v11 is the
   side-game event release (ADR-0038), ADR-0033 records bonus turns above capacity, and the next
   balance or commercial schema release is v12. New ADRs start at **0039** (this one).

## Consequences

- Parallel work becomes safe because boundaries, contracts and evidence are explicit.
- G0 cannot pass while the in-flight slice is uncommitted or a contract is unapproved; the gate file
  records exactly what is missing instead of pretending it is green.
- The blueprint stays the master scope; every delta is an ADR, a `docs/parallel/` record or an
  amendment entry, never an edit of the blueprint.
- Existing rules remain binding: server authority, idempotency, revision checks, audit chain, frozen
  configs, animation never changing outcomes, no secrets or player data in the repository.

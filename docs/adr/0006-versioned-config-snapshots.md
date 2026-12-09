# ADR-0006: Versioned config snapshots and immutable released versions

- Status: Accepted (2026-12-07)
- Context: A sequence must resolve with the config it was built with (spec section 5, Phase 2 "versioned config snapshots"). In Phase 1 a sequence only remembered its `configVersion` and resolved with the installed file of that version, so editing a released file in place, or removing an old version, would silently change or break sequences that were already shown to the player.

## Decision

1. **Fingerprint.** SHA-256 of the canonical config document (object keys sorted, whitespace dropped), computed from the file, not from the in-memory model. Reformatting a file never changes it; changing any value does; a newer build with new optional model members does not.
2. **Stamp and snapshot.** The first PLACE of a sequence stamps `activeSequence.configFingerprint` and writes `data/config-snapshots/{configVersion}.{fingerprint}.json` once (atomic, never overwritten) before the state that references it is committed.
3. **Which config plays.** An empty sequence uses the active (newest) version. A stamped sequence uses the installed version while its fingerprint still matches, otherwise its snapshot, which is used only after its fingerprint is re-checked and it passes schema and semantic validation. A sequence from Phase 1 (no stamp) uses the installed file of its version until its next PLACE stamps it.
4. **Released versions are immutable.** At start, an installed `game-config.vN.json` whose fingerprint differs from a snapshot already frozen for `vN` stops the server with an explanation. A balance change is a new file and version (`game-config.v3.json`); try it first in the dev sandbox, whose version `dev` is exempt because applying it restarts the dev player.
5. **Records.** Runs store the fingerprint. Player documents move to schema 2 (the stamp) and runs to schema 2 (fingerprint, Wild assignments, combos). Schema 1 files are migrated when read; schema 1 runs keep their Phase 1 hash form and replay unchanged.

## Consequences

- A started sequence finishes with exactly the values it was built with, even if its version file is later removed (SNAP-01).
- A damaged or edited snapshot is refused instead of played (SNAP-01); the request fails with a generic 500 and nothing is granted.
- Phase 1 saves keep working: SNAP-02 (migrated document) and SNAP-03 (a save written by the Phase 1 build, replayed byte-compatible next to v2).
- `data/config-snapshots/` must be backed up together with `data/players/`.

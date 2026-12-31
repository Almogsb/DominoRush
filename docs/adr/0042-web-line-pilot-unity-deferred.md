# ADR-0042: Web line pilot first; Unity parity deferred

Status: accepted by delegation, 2026-12-17. Revisit after the line pilot.

## Context

The 2.0 master plan selects Unity 6 for the long-term 3D client. The validated v15 core is the endless first-person
line, and its full reference implementation runs in the web client (Canvas 2D + server-authoritative stream). A Unity
parity build needs the Unity editor, licensing and a separate asset pipeline, none of which are available in this
repository's verification environment.

Shipping a second implementation before the line proves retention would duplicate the economy, timing and tower rules
without evidence. The plan already allows an explicit deferral rather than silently dropping Unity.

## Decision

1. The **web line is the reference client and the 2.0 pilot**. It is not frozen at v1.3; it carries the line, attack and
   tower loop with the bright 2.0 art layer.
2. **Unity 6 remains the long-term quality target, but its scope is the line**, not Build/Stoke/Raid or RunGraph.
3. The parity contract is `docs/2.0-line-parity.json` and `PAR-01`: the same seed, position and v15 config must
   reproduce the same tile type and pips in any client. Add a vector whenever a rule changes.
4. A Unity greybox/parity gate starts only after (a) the pilot shows line retention and (b) a named owner funds the
   toolchain. Until then, work on the web line is not blocked.
5. This is a **deferral, not a cancellation**. A future ADR may reverse it with pilot evidence.

## Consequences

- The pilot can start without a Unity build; the risk is that the web look is not the final 3D look.
- `PAR-01` gives a cheap, deterministic compatibility check for any future client.
- The master plan's D1 (Unity) is unchanged in intent but re-scoped to the line; D6 (web frozen) is replaced by
  "web is the reference and pilot".
- Revisit trigger: after the pilot's line-retention gate, or if a Unity toolchain becomes available.

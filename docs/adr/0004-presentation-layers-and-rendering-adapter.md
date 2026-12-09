# ADR-0004: Presentation layers, rendering adapter and the engine gate

- Status: Accepted (2026-12-07)
- Context: [VISUAL_ANIMATION_REQUIREMENTS.md](../VISUAL_ANIMATION_REQUIREMENTS.md) asks for:
  - a 2.5D presentation at the quality level of a commercial mobile game;
  - separate game logic, animation presentation and rendering adapter layers;
  - Normal/Fast/Skip modes with identical results;
  - automated proof that animations cannot change outcomes.

  Godot 4 is the preferred future engine, subject to approval. Only the .NET SDK, Edge and Windows PowerShell are `APPROVED`. The prototype drew a flat Canvas 2D track and mixed timeline logic with drawing calls.

## Decision

1. **Game logic stays on the server and is unchanged.** The committed `ToppleResponse` (ledger, Mystery reveals and the timeline built from the ledger) is the only input of the presentation. The browser still sends intents only.
2. **Animation event system in the browser (`js/presentation/cues.js`).** A pure function maps a committed run to a frozen, time-ordered cue script. It refuses any run whose timeline disagrees with its ledger, so a presentation can never show a value that was not committed. Modes only rescale time; Skip has no timed cues.
3. **Animation presentation layer (`js/presentation/`).** The director, scene, camera, effects, particle pools, wallet display and quality control are driven by an injected clock and produce one read-only frame snapshot per tick. This layer has no DOM, network, storage, timers, wall clock or unseeded randomness.
4. **Rendering adapter layer (`js/render/`).** A small contract (`attach`, `resize`, `setQuality`, `render`, `dispose`, `capabilities`). The Canvas 2D adapter draws projected 3D boxes with lighting, pre-rendered face art and effects. Web Audio generates sound. The composition root picks the adapters; the presentation layer never imports one.
5. **Visuals are configuration.** Each `visualToken` maps to a preset in `wwwroot/visual/theme.default.json`, composed from registered, reusable effect components. Unknown tokens get a generated fallback look.
6. **Engine gate.** No engine, SDK, plugin, shader package, asset or font is introduced. Godot 4 is registered as `NOT_REQUESTED`. Features that need an engine are listed in [VISUAL_ARCHITECTURE.md](../VISUAL_ARCHITECTURE.md) section 7.
7. **Browser specs run in the approved browser.** The spec runner starts the `APPROVED` Edge (exact version checked against the register) headless, with a throwaway profile and a black-hole proxy. The browser loads only a loopback host that serves `wwwroot` with the production CSP and the specs in `tests/web`.

## Consequences

- Replacing the renderer changes only `js/render/` and the composition root. A future engine client consumes the same API and cue semantics; game rules are untouched.
- VIS-02 makes a layer violation a failing spec. VIS-03 executes the presentation code for real; a mutation of the wallet display was verified to fail it.
- The spec suite now needs the approved Edge on the build machine. Without it, or with a different version, VIS-03 fails with an explicit message instead of passing silently.
- Combo and chain-reaction cues are rendered and reviewable in `/lab.html`, but appear in real runs only after Phase 2/3 add the matching timeline kinds.
- Canvas 2D limits the achievable fidelity (no real-time shadows, refraction or GPU particles). Reaching the long-term target requires the approved engine.

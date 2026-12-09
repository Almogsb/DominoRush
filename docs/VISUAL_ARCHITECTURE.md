# Visual and animation system

Implements [VISUAL_ANIMATION_REQUIREMENTS.md](VISUAL_ANIMATION_REQUIREMENTS.md) on the approved stack only: .NET SDK 10.0.403 for the host and the approved browser (Canvas 2D, ES modules, Web Audio). There is no engine, package, font, image or audio file. Every gameplay rule, the economy, PLACE/TOPPLE, the ledger, idempotency and persistence are unchanged. The Domain has no change at all.

## 1. Analysis of the starting point

| Area | Found | Verdict |
|---|---|---|
| Outcome authority | TOPPLE resolves, persists and only then returns the run, ledger and a timeline built from the ledger (`TimelineBuilder`) | Reused as is. It is already the input of an animation event system |
| Stone identity | `StoneDefinition.visualToken` (for example `stone-gold`) is copied into every placed stone | Reused as the only link from game logic to visuals |
| Modes | API accepted Normal/Fast/Skip, outcome hash excludes the mode (TOP-05, DET-03) | Reused; the UI offered only Normal/Skip |
| Rendering | `track-renderer.js` drew flat rectangles; `timeline-player.js` mixed timing logic with drawing calls | Replaced by three layers (section 2) |
| PLACE | Stone appeared instantly | Gap |
| TOPPLE | Linear tilt and text popups; no camera, powers, finale or reset | Gap |
| Effects | Colors hard-coded per token in the renderer; no per-type visuals or particles | Gap |
| Performance | Visible-only drawing existed; per-frame allocations, no pooling, budgets or quality tiers | Gap |
| Tests | No browser code was tested | Gap |

Minimum change set: no Domain change; one Application change (bootstrap reports `uiModes = Normal, Fast, Skip` and `fastAnimationUi = true`); everything else is browser code, a theme file, specs and documents.

## 2. Architecture

```text
Server (authoritative)            committed ToppleResponse / PlaceResponse (JSON)
──────────────────────────────────────────────────────────────────────────────────────
js/app.js        composition root: API intents, HUD, buttons, summary; picks the adapters
   │
   ├─ js/presentation/   ANIMATION PRESENTATION LAYER (pure, no DOM/network/clock/random)
   │    cues.js      animation event system: run → time-ordered, frozen cue script
   │    director.js  plays cues: scene, camera, effects, wallet display, sound cues → frame
   │    scene.js     stones and poses: PLACE entrance, contact-model falls, reset
   │    camera.js    first-person building pose, side TOPPLE pose, orbit between them,
   │                 follow, framing, zoom, focus, shake, roll
   │    effects.js   registry of reusable effect components + pooled primitives + budgets
   │    particles.js fixed-capacity particle pool (struct of typed arrays)
   │    theme.js     validates/normalizes the visual theme; visualToken → preset
   │    hud.js       displayed wallet: interpolates only towards the committed wallet
   │    quality.js   Low/Medium/High/Auto with graceful degradation
   │
   ├─ js/render/         RENDERING ADAPTER LAYER (the only place that touches pixels/audio)
   │    contract.js          adapter contract (attach, resize, setQuality, render, dispose)
   │    canvas2d-renderer.js Canvas 2D adapter: 3D-projected boxes from any heading, sky,
   │                         hills, track, fog, effects
   │    sequence-strip.js    placed-stones panel drawing: closed and open tiles, layout
   │    sprites.js, symbols.js  offscreen sprite cache, procedural symbols, icons, clouds
   │    webaudio-sound.js    generated tones (off by default)
   │
   ├─ js/ui/             UI COMPONENTS (DOM input; no API, network, storage, clock or random)
   │    sequence-panel.js    placed-stones panel below the track view
   │
   └─ js/shared/         neutral helpers both layers may use: projection, math, color,
                         vocabulary (symbols, finishes, patterns, particle shapes)
```

The presentation layer never imports a renderer. The composition root injects the adapter, the sound sink, the HUD anchor function and the clock. Replacing Canvas 2D therefore touches only `js/render/` and one line in `app.js`; no presentation module and no game rule changes. VIS-02 enforces the layering, and JS-DIR-05 runs the same script through Canvas 2D and a second adapter. UI components may use the DOM and timers (hover intent) but, like the other layers, never the API client.

### Animation event system (`cues.js`)

`buildToppleScript(run, { mode, fastSpeedFactor, timing })` turns a committed run into cues:

| Cue | When | Source |
|---|---|---|
| `CameraReveal` | 0 → `revealMs` | presentation |
| `StonePush` | just before the first fall | presentation |
| `StoneFall` | each `StoneFall` timeline event | timeline |
| `MysterySuspense` | shortly before a Mystery reveal | presentation |
| `StonePower` | first reward of the stone (its activation) | timeline |
| `Reward` / `MysteryReveal` | each ledger entry, exactly once | timeline + ledger |
| `ComboBonus` | each `ComboBonus` timeline event (Phase 2): one banner with exactly the combo's committed grants | timeline + combos |
| `ChainReaction` | each `ChainReaction` timeline event (Phase 3): beams from the source to its targets; two or more levels deep add a headline and a camera roll | timeline + reactions |
| `Finale`, `Summary` | after the last fall | presentation |

Rules (JS-CUE-01..07):

- Pure, deterministic and deeply frozen. The input is never mutated.
- Each committed ledger entry is presented exactly once with its committed type and amount, and nothing else is ever presented as a reward. Presented totals must equal `ledgerSummary.totals`.
- A run whose timeline disagrees with its ledger is refused with `PresentationError`. The app then shows the saved summary without animation.
- Every `ComboBonus` event must name a committed combo, and every `ChainReaction` event must use up exactly one committed firing with the same source, depth, ability and targets. Each committed combo and firing must be shown exactly once; forged, repeated or missing ones are refused (JS-CUE-06, JS-CUE-07).
- Normal = 1×, Fast = `fastSpeedFactor` (≤ 0.4) of every duration, Skip = no timed cues. All three present the same rewards.
- Unknown future timeline kinds are reported in `ignoredKinds` and never fail a run.

`buildPlaceCue(stone, …)` times a PLACE entrance: Normal 480 ms, Fast 40%, Skip instant.

### Wallet display (`hud.js`)

During a fresh TOPPLE the HUD shows `start + (committed − start) × presented / total` per reward type. Reward icons fly from the stone to the HUD and each carries an exact integer share of a ledger amount. Skip, completion and hidden tabs deliver everything at once. The display can never exceed the committed wallet, never counts a reward twice, and always ends exactly on the committed wallet (JS-DIR-01). Replays never touch the HUD (JS-DIR-02). The authoritative wallet still comes from the TOPPLE response and the next bootstrap.

## 3. PLACE and TOPPLE presentation

PLACE (spec 4) is watched in first person. The eye stands just behind the newest stone and looks straight along the row, so exactly one stone is visible and it hides every stone placed before it (JS-CAM-01). The type art is on the stone's end face (the face the player sees) as well as on its front face. After the server draws and saves the stone:

- the camera steps back one slot, so the previous stone moves ahead;
- the new stone comes in from the player's hand at the side of the view, face turned to the eye, and is set down in the front slot with a squash-and-settle, a dust ring and its preset `place` effect;
- it ends straight ahead and completely hides the previous stone (JS-CAM-02).

The row can grow without limit, because the camera only ever frames the newest stone. An empty row shows a ghost stone where the first stone goes; the first PLACE lands there without moving the camera. The preview lists pulse when they change. Entrances run in parallel and the PLACE button re-enables as soon as the server answers, so rapid placing never waits for an animation (JS-DIR-07). A theme can set `camera.firstPerson.enabled` to `false` to build in the side view instead; then stones drop in from above and a ghost marks the next slot.

TOPPLE (spec 5), after the result is saved:

1. The camera orbits out of first person to the side view (`revealMs`): it frames everything that fits, or sweeps to the start of long sequences (JS-CAM-03).
2. A push effect starts the first stone.
3. Falls follow the timeline. A geometric contact model makes each stone tip until it touches its neighbour and then lean on it, so the chain ends as a staircase with the last stone flat. Skip and Normal end in the same pose (JS-SCENE-01). The model decides how a fall looks, never whether or when a stone counts.
4. Each stone's power plays on activation. Popups show each committed amount, and Mystery faces flip from "?" to the revealed reward icon.
5. Combos and chain reactions get banners, beams, escalating intensity, camera emphasis and budgeted slow motion, driven by the committed `ComboBonus` and `ChainReaction` timeline events. One headline banner is up at a time, and reduced motion disables the camera roll (JS-DIR-08).
6. The finale shows a "TOPPLE!" banner with the committed totals, confetti, light rays and a flash.
7. The summary dialog opens. On Continue, the fallen stones sink away with sparkles, the camera orbits back to first person and the empty (or still building) sequence returns.

Camera (spec 7): one orbit camera (focus, distance, heading, elevation, field of view, roll) used by every layer through `shared/projection.js`. Building uses the first-person pose; the TOPPLE uses the side pose with damped follow of the falling front and framing that depends on length, with a minimum visible height so wide screens never over-zoom. It also has a rate-limited push-in on highlighted stones (Mystery, Chain, Lightning, Fire, Wild), deterministic shake and roll during chains. Every change between poses is a smooth tween or damped move. Geometry closer than the near plane is clipped, never projected.

### Placed-stones panel (`ui/sequence-panel.js`, `render/sequence-strip.js`)

Below the track view, every stone placed so far is a closed tile: the stone face down, coloured by its type, with the type symbol on a seal. Chips in the header count stones per type; hovering a chip dims the other types. The strip is always compact and scrolls sideways with the scrollbar, a drag or the mouse wheel; it never opens by itself. The "All stones" toggle (or a deliberate click on the strip) opens the full grid with every stone face up and its number, and the hovered or selected stone shows its name, rarity and guaranteed reward. Mystery stones say that a positive surprise is revealed at TOPPLE. In the open view, arrow keys, Home and End inspect one stone at a time, and Escape closes it.

During a TOPPLE the panel shows that run's stones and highlights the falling stone, until the summary closes. The panel is two canvases inside native scroll containers, and only visible tiles are drawn. A 2,000-stone sequence uses fewer than 80 DOM nodes (JS-SEQ-01, JS-SEQ-02). It only displays the sequence it is given and never calls the API.

## 4. Effects and theme (spec 6, 10)

`wwwroot/visual/theme.default.json` is configuration, not code. It defines:

- the environment: a bright daytime palette (sky gradient, sun, clouds, hills, meadow, track, haze, shadow, vignette and marker colours; cloud and star counts; sun direction; ambient light). The palette is fixed by the theme, never by the time of day;
- stone dimensions: width 0.42 along the fall, height 1 and depth 0.5, so the face seen in first person is 1:2;
- camera (side view and `firstPerson`), timing and the quality tiers. Adaptive quality steps down on sustained slow frames and restores the device ceiling after two quiet seconds and after every finished TOPPLE, so a heavy sequence never leaves the canvas permanently soft;
- presentation budget: a TOPPLE is capped at 2.8 s in Normal and 1.12 s in Fast no matter how many stones it holds. Every cue and fall is scaled by one factor, so a 2,000-stone wave still shows every stone and reward but finishes in the same time (ADR-0021). The committed server timeline is unchanged, so replay and audit stay exact;
- one preset per `visualToken`: material (base/light/dark/edge/rim, finish, pattern), symbol (shape, colors, single or double layout), glow, highlight flag, and effect lists `idle`, `place`, `power`, `suspense`;
- event effect lists: `land`, `push`, `comboBonus`, `chainReaction`, `finale`, `reset`.

The page (`css/app.css`) and the canvas lettering follow [UI_STYLE_GUIDE.md](UI_STYLE_GUIDE.md). The canvas uses the display font stack (`render/symbols.js` `FONT`) and outlined, drop-shadowed text for banners, popups and hints (`outlinedText` in `canvas2d-renderer.js`). Stones get a dark cartoon outline that scales with distance and fades with the haze, and the track is honey wood.

Reusable components: `burst`, `fountain`, `sparkle`, `floatingIcons`, `attract`, `swirl`, `rainbow`, `confetti`, `dust`, `rays`, `ring`, `waves`, `glow`, `flash`, `shake`, `focus`, `slowmo`, `arcs`, `chainArcs`, `beam`, `frost`, `transform`, and the idle states `pulse` and `shimmer`.

| Stone | Required look | Preset composition |
|---|---|---|
| Gold | golden particles, flying coins, sparkles | `burst` sparks, `fountain` coins, `sparkle`, metal sheen; coins fly to the HUD |
| Gem | crystal reflections, light bursts, floating gems | crystal finish with facets, multicolor `rays`, shard `burst`, `floatingIcons` |
| Lightning | arcs, blue flashes, chain lightning | `arcs`, `flash`, `chainArcs` to the next stones |
| Fire | explosions, orange particles, shockwaves | `flash`, floor and screen `ring`, ember and smoke `burst`, `shake` |
| Freeze | ice crystals, blue-white particles, frost | `frost` overlay, flake `burst`, floor `ring` |
| Magnet | magnetic waves, attraction | inward `waves`, homing `attract` particles |
| Wild | rainbow energy, transformation | `rainbow` swirl, `transform` hue overlay, `sparkle` |
| Mystery | glow, suspenseful reveal, positive reveal | idle `pulse`; `suspense` = inward swirl + glow + `focus` + `slowmo`; reveal = rays + stars; the face shows the positive reward |
| Chain | propagation, multiple activations, camera emphasis, escalation | `beam` back along the chain, `focus`; `ChainReaction` cues escalate intensity with depth |

Adding a stone type:

1. Add the stone with a new `visualToken` to a new game-config version.
2. Add a preset for that token to the theme, composed from the existing components.

New effect components are registered with `registerComponent(name, fn)`. A token without a preset still renders, with a generated, distinguishable fallback look (JS-THEME-02). New themes (seasonal, events) are additional theme files with the same schema.

Mystery stays positive end to end. The server only produces positive grants, the cue builder refuses any non-positive or mismatching amount, and the reveal always shows the committed positive reward (JS-CUE-02, JS-CUE-04).

## 5. Modes and performance (spec 8, 9)

- Normal, Fast and Skip are presentation only. The server outcome is identical (TOP-05, DET-03), the presented rewards are identical (JS-CUE-02) and the final wallet display is identical (JS-DIR-01). `prefers-reduced-motion` defaults to Skip and disables shake, focus, slow motion and flashes (JS-DIR-06).
- Typical Normal TOPPLE: about 3.5 s for 5 stones and 6.0 s for 25 stones; 500 stones take 6.1 s. The spec targets 3–6 s, and `revealMs`/`finaleMs` are theme settings. Fast takes 40% of that.
- Pooling and budgets:
  - Particles live in a fixed struct-of-arrays pool (220/650/1400 by tier).
  - Popups, flights, rings, glows, rays, arcs and beams use small fixed pools.
  - Emission scales with the tier and the current load.
  - Dense moments degrade to lite power effects (at most 3/5/8 full effects per 200 ms).
  - Slow motion has a budget of 600 ms per run.
- Visibility: only stones in the camera's view and nearer than its far limit are drawn, and off-screen stones spawn no effects. Beyond `fogStart` stones fade into the horizon haze. A 500-stone run draws at most about 60 stones per frame, both while building in first person and during the TOPPLE (JS-CAM-01, JS-DIR-04).
- Rendering cost: stone faces are pre-rendered once per preset and size. They are drawn with one affine-mapped `drawImage`, or, up close, with a second clipped triangle that follows the perspective. Glows, clouds and particles are cached sprites. Additive and normal particles are batched.
- Quality: Auto starts at High on desktop and Medium on touch or low-core devices. It steps down after sustained frames over 24 ms, ignores throttling gaps over 100 ms, and never steps above the device ceiling (JS-QUAL-01). The device pixel ratio is capped per tier (1/1.5/2). Idle scenes render at about 20 fps.
- The canvas size is responsive (`clamp(280px, 44vh, 440px)` tall, `clamp(240px, 38vh, 320px)` on phones) and the HUD is sticky. Touch input uses the same buttons.

## 6. Verification

| ID | What it proves |
|---|---|
| VIS-01 | Every `visualToken` in installed configs and all nine required stones have a preset; budgets are bounded |
| VIS-02 | `presentation/`, `render/` and `shared/` cannot reach `fetch`, XHR/WebSocket/beacons, storage, `Math.random`, clocks or timers. `ui/` has the same limits but may use the DOM and timers. Presentation and shared code cannot touch the DOM. Presentation never imports a renderer, render never imports presentation, and only `app.js` imports the API client |
| VIS-03 | 27 browser specs (`tests/web/presentation-specs.js`) run in the APPROVED Edge 158.0.4370.61, headless, behind a black-hole proxy, against TOPPLE responses produced by the real use cases (single, mixed, 500-stone, combo, reaction, short reaction and progression fixtures). The installed Edge version must equal the register row |
| VIS-04 | Watching, skipping, replaying and reloading the theme leave `state.json` byte-identical; a re-sent intent returns the stored run |
| JS-CUE-01..07 | Purity and determinism; every ledger entry presented exactly once; Fast ≤ 40%; refusal of inconsistent runs; forward compatibility; combos and reaction firings shown exactly as committed |
| JS-DIR-01..08 | Exact final wallet in every mode and after a skip at any frame; replays grant nothing visually; runs are never mutated; budgets on all tiers for 500 stones; renderer independence; reduced motion; PLACE timing; chain reactions with at most one banner and no roll under reduced motion |
| JS-CAM-01..03 | First person shows one stone straight ahead that hides the stones behind it, with bounded drawing; the new stone comes from the side and the camera steps back exactly one slot; the TOPPLE orbits to the side view and back |
| JS-SEQ-01/02 | Panel layout, hit testing and virtualization; the real `index.html` markup with 500 stones (counts, chips, keyboard, TOPPLE follow, no DOM node per stone); closed and open tiles for every stone type |
| JS-SCENE-01, JS-REND-01, JS-THEME-01/02, JS-QUAL-01 | Fall geometry and final pose; the Canvas 2D adapter covers the full vocabulary on every tier; theme validity and fallback; auto quality degrades on slow frames, restores after idle or a TOPPLE reset, and keeps a manual choice |

`/lab.html` is the visual lab, a presentation-only page with no API import (VIS-02). It shows all presets plus the fallback, first-person PLACE entrances, powers, Mystery suspense, a TOPPLE in each mode, the Combo/Chain cues and a 500-stone stress run, with a deterministic step clock for reviews.

## 7. Features that require an approved 3D engine

The architecture is ready for an engine behind the adapter contract or a native client that consumes the same API and cue semantics. The following need such an engine and cannot be delivered with Canvas 2D at the target quality:

- Fully modelled stones with real bevels, normal maps and PBR materials (true crystal refraction for Gem, subsurface ice for Freeze, emissive fire), and real-time shadow maps and reflections.
- GPU particle systems with tens of thousands of particles, soft particles, heat distortion and screen-space post-processing (bloom, depth of field, color grading, motion blur).
- Physically simulated secondary motion (debris, coins bouncing on stones), cloth or ribbons, and dynamic lights cast by effects.
- Free 3D camera paths (orbit, dolly, crane) along curved or branching tracks (Splitter), with occlusion handling.
- Authored character or mascot animation, rich 3D environments and seasonal 3D props.
- Native Android and iOS packages (store builds, haptics, native audio).

Preferred candidate: Godot 4. It is recorded in `LICENSE_AND_APPROVALS.md` as `NOT_REQUESTED`: not installed, not downloaded, not referenced by the build. Before any use, the internal workflow must establish the exact version, license and commercial terms from approved local information, an internal source, the export templates and every plugin or asset. Until then the prototype continues on the approved browser stack. A WebGL adapter, which is built into the approved browser, is a possible intermediate step and would need the same contract and specs.

## 8. Phase 4 progression cues (ADR-0010)

- **Timeline version 4** adds three kinds. `LegacyReveal` (at a Legacy stone, with the item id) becomes a `LegacyReveal` cue at the stone, never before its fall; the item must be a committed drop of exactly that stone. `BonusStage` (outcome id `{sourceType}:{sourceId}`, sources `Frozen`, `Legacy`, `Perfect`, `Multiplier`) becomes one banner at a time after the falls; its grants are ordinary ledger entries whose Reward events carry no stone and arrive at the stage's time. `ChargeAward` (the run's total) becomes one cue after the last stage, and the finale carries the Charge for the summary.
- **Refusals** (`PresentationError`, so the UI falls back to the saved summary): a progression grant on a stone or away from its stage, a stage without committed grants or announced twice, a Perfect stage without a claim or of another target, a Legacy stage of an item that is not equipped, a Charge award that differs from `progress.charge.total` or is missing, a Legacy drop that is not revealed or a reveal that is not a drop, and stages without a progress record (JS-PRG-01/02).
- **Labels** come from the committed run only (`stageLabel`): "Freeze bonus", the item's display name, "Perfect Topple!", "Multiplier x1.10". A stone's power cue is timed only by its own Stone or Mystery reward (`OWN_REWARD_SOURCES`), so progression and reaction grants never move it.
- **Theme**: `text.charge` (lettering of the Charge award) and the `stone-legacy` preset, built from the generated fallback recipe like every preset; no image files. Magnet and Freeze keep their existing presets; a Magnet firing is an ordinary `ChainReaction` cue with `abilityId: MagnetPull`.
- **Pacing**: the server's stone interval leaves `bonusStageMs` (300 ms) per stage inside the normal target duration, so a 12-stone run with every stage still plays in under 7 s in Normal and 40% of that in Fast (JS-CUE-03 runs on the progression fixture too).

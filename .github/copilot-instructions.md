# Copilot repository instructions — Domino Rush

## Non-negotiable constraints

- Read `COPILOT_BUILD_SPEC_HE.md` before changing code.
- The environment is offline. Never browse, curl, clone, fetch, install, restore from, or reference a public source.
- Never add a package, SDK, tool, CDN, font, image, audio file, telemetry service, database driver, or SaaS integration unless its exact version is marked `APPROVED` in `LICENSE_AND_APPROVALS.md` and is available from an approved internal source.
- Prefer installed framework and browser capabilities. No external JavaScript framework is required for the prototype.
- Do not invent approval status. `free`, `open source`, `Microsoft`, or `public domain` does not by itself mean internally approved.
- Game outcomes are host/server authoritative. The browser sends intents, not rewards or stone types.
- `PLACE` consumes exactly one turn and persists one stone.
- `TOPPLE` is free, precomputes and persists the complete outcome, grants rewards exactly once, and resets the active sequence only after successful commit.
- All mutations are idempotent and revision checked.
- Animation modes never affect gameplay results.
- Browser presentation code (`wwwroot/js/presentation`, `render`, `shared`) only presents committed results: no API client, network, storage, clocks or unseeded randomness, and the presentation layer never imports a renderer (VIS-02). UI components (`wwwroot/js/ui`) follow the same rules but may use the DOM and timers. Stone visuals live in the visual theme, keyed by `visualToken`.
- `Mystery` outcomes are strictly positive; config validation must reject zero or negative outcomes.
- Keep economy values in versioned config, not code.
- No real-money purchases, ads, public hosting, chat, friends graph or Splitter. Quests, seasons, the timing skill game and asynchronous attacks are in scope only as defined in `docs/ASYNC_BATTLES_AND_PROGRESSION_SPEC.md` (product owner decision, see `docs/ASYNC_BATTLES_PLAN.md`).

## Development behavior

1. Work in the phase order in `TASKS.md`.
2. Before coding, map the task to acceptance tests.
3. Keep Domain free of I/O and current-time/random globals; inject `IClock` and random streams.
4. Persist with atomic writes and return saved replays.
5. Do not leave core behavior as TODO or placeholder.
6. If blocked by an unapproved dependency, add a `PENDING` row and implement a built-in alternative if possible; otherwise stop that task.
7. Run offline build, spec tests, URL scan and approval inventory before declaring a phase complete.
8. Report exact commands, passed/failed counts and remaining approval gates. Never claim a test ran if it did not.

## Code style

- Names in code and UI are English; documentation may be Hebrew.
- Small pure functions; explicit value objects; immutable snapshots for resolution.
- Stable IDs and deterministic tie-breaks.
- Structured errors without stack traces in client responses.
- Comments explain invariants and reasons, not obvious syntax.
- UI and visual work in every phase follows `docs/UI_STYLE_GUIDE.md`: build screens from its tokens and components (outlined display lettering, raised buttons, wood and paper panels, ribbon titles). Never copy the reference game's assets or names, and never add shop, price, ad or social elements.

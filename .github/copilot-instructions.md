# Copilot repository instructions — Domino Rush

## Non-negotiable constraints

- Read `COPILOT_BUILD_SPEC_HE.md` before changing code.
- Development is open-world (product owner decision, 2026-12-09): public sources, packages, services and tools are allowed under their own licenses.
- Prefer built-in framework and browser capabilities when they are sufficient. A new dependency must justify itself, be pinned where practical and be recorded in `THIRD_PARTY_NOTICES.md`.
- Never commit secrets, keys, player data, backups or `.env` files.
- Review the license of every new dependency before shipping.
- Game outcomes are host/server authoritative. The browser sends intents, not rewards or stone types.
- `PLACE` consumes exactly one turn and persists one stone.
- `TOPPLE` is free, precomputes and persists the complete outcome, grants rewards exactly once, and resets the active sequence only after successful commit.
- All mutations are idempotent and revision checked.
- Animation modes never affect gameplay results.
- Browser presentation code (`wwwroot/js/presentation`, `render`, `shared`) only presents committed results: no API client, network, storage, clocks or unseeded randomness, and the presentation layer never imports a renderer (VIS-02). UI components (`wwwroot/js/ui`) follow the same rules but may use the DOM and timers. Stone visuals live in the visual theme, keyed by `visualToken`.
- `Mystery` outcomes are strictly positive; config validation must reject zero or negative outcomes.
- Keep economy values in versioned config, not code.
- Product scope follows `docs/ROADMAP.md` and GitHub milestones. A larger feature (groups/social, Splitter, events, engine work) needs a written spec and acceptance tests before code; it is no longer blocked by an approval.

## Development behavior

1. Work in the phase order in `TASKS.md`.
2. Before coding, map the task to acceptance tests.
3. Keep Domain free of I/O and current-time/random globals; inject `IClock` and random streams.
4. Persist with atomic writes and return saved replays.
5. Do not leave core behavior as TODO or placeholder.
6. If a dependency or external service is the simplest sound option, use it, review its license and record it.
7. Run the build, spec tests, URL scan and dependency inventory before declaring a phase complete.
8. Report exact commands, passed/failed counts and open issues. Never claim a test ran if it did not.

## Code style

- Names in code and UI are English; documentation may be Hebrew.
- Small pure functions; explicit value objects; immutable snapshots for resolution.
- Stable IDs and deterministic tie-breaks.
- Structured errors without stack traces in client responses.
- Comments explain invariants and reasons, not obvious syntax.
- UI and visual work follows `docs/UI_STYLE_GUIDE.md`: build screens from its tokens and components (outlined display lettering, raised buttons, wood and paper panels, ribbon titles). Never copy the reference game's assets or names; keep shop, price and ad elements out unless the roadmap explicitly adds them.


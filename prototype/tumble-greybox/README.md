# Domino Rush Tumble — browser greybox proxy

Status: **runnable G0 playtest proxy** (not a replacement for the Unity 6 project in `unity/DominoRushTumble`).
Purpose: external testers and the team can play the same Tumble → kingdom upgrade → Raid/Wreck loop in a browser **today**, while the Unity Editor run is blocked on Unity license activation and device access. It validates loop comprehension, first-session pacing, HUD layout, accessibility settings and the economy logic, and gives the Unity implementation a visual reference for composition and feel.

## Run it

```powershell
node tools\greybox\serve.mjs
# then open the printed 127.0.0.1 address on a phone or desktop browser (portrait is best)
# optional query flags: ?fast=1 (4x timeline for automated tests), ?mute=1, ?seed=123
```

The server serves only the repository root on `127.0.0.1` with no external requests, no CDN, no fonts and no telemetry. Press Ctrl+C to stop.

## What is implemented

- **3D scene (Three.js r160, vendored):** toy-box island, 48-stone domino course, six Sunny Valley landmarks with ruin → repaired → grand primitive states and shape emblems, Rocco stand-in, three labeled Sparring rival plots with vault stacks and shield discs, pooled coins, card visual, sun + hemisphere lighting with shadows, camera push-in and return home.
- **Core loop:** identical `g0-tumble-v1` config (`config/g0/tumble-config.v1.json`), three lanes (Fortune / Relics / Guard), seeded deterministic resolver, scripted five-push FTUE (`coinsMedium, coinsMedium, raid, relic, shield`), pity (meaningful ≤3 pushes, big moment ≤10, first raid/shield), capped raid steal, wrecks that break a shield or damage a landmark, shields, relic album with duplicate dust and crafting, daily cycle, incoming Sparring wreck.
- **UI:** four HUD chips, banner, DEV overlay, one modal at a time, four side buttons in a bottom row (Raid / Album / Events / Settings), one-tap landmark upgrade chip (only the current best affordable landmark shows a gold action button; the rest show compact state pills), three lane buttons, large PUSH button, Raid/Wreck prompt card, value-moment invite teaser, no shop before the first reward, no interstitials.
- **Settings:** Reduced Motion (no shake, same ordered timeline), High Contrast HUD, Haptics flag (G1 hook), Audio toggle, keyboard left/right lane selection, Escape closes overlays, all visible controls ≥44px at 320×568 and 390×844.
- **Audio:** WebAudio synthesized clacks with pitch ladder, coin, card, shield, raid, wreck, chain-bonanza arpeggio, upgrade and error; no audio assets; mute via Settings or `?mute=1`.
- **Debug/automation:** `window.greyboxDebug.snapshot()` exposes config version, seed, wallet, landmarks, rivals, FTUE timings, faucets, sinks, reconcile delta, renderer calls/triangles, prompt state and settings.

## Files

| Path | Role |
|---|---|
| `index.html`, `styles.css` | Portrait mobile shell, HUD, panels, responsive and high-contrast styles |
| `core.js` | Pure deterministic loop mirrored from `config/g0/tumble-config.v1.json` and the Node/C# models (no DOM/Three/Node imports) |
| `greybox.js` | Three.js scene, presentation timeline, WebAudio, UI wiring, debug API |
| `tools/greybox/serve.mjs` | Zero-dependency local static server bound to `127.0.0.1` |
| `tools/greybox/playtest-smoke.mjs` | Playwright-core + installed Edge mobile smoke (73 checks) and screenshots to the OS temp folder |
| `tools/greybox/a11y-smoke.mjs` | axe-core (existing dev dependency) WCAG 2 A/AA + 2.1 A/AA scan on home, after-push, Raid panel, high-contrast Settings and Dev overlay |
| `tools/greybox/core.test.mjs` | 6 node:test checks of the browser core (config, FTUE, determinism, raid/wreck/repair, album, 120-player × 14-day economy) |

## Verify

```powershell
node --test tools\greybox\core.test.mjs
node tools\greybox\playtest-smoke.mjs
node tools\greybox\a11y-smoke.mjs
```

Latest results are recorded in `docs/g0/greybox-web-proxy-report.md`.

## Limits (honest)

- This is a browser proxy on the existing Three.js vendor, not the Unity build, not a Unity device/performance spike and not final art/audio.
- Outcome resolution runs in the browser here as a clearly marked mock server; Unity uses the pure C# `PrototypeSession`, and G1 replaces both with the authoritative .NET server.
- Human external playtesters still have to run the 6-10 person protocol in `docs/g0/unity-greybox-prototype.md`; the automated smoke is not a substitute for tester comprehension/session evidence.
- Screenshots are written to the OS temp folder, not committed (the repository approval inventory forbids unregistered binaries).

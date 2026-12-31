# G0 browser greybox proxy — playtest and verification report

Date: 2026-12-24
Owner: product / client
Artifact: `prototype/tumble-greybox/` (Three.js r160 vendored, no external requests) + `tools/greybox/`
Status: **runnable and verified in automated mobile Edge; ready for human external playtest** while the Unity Editor run stays blocked on license activation and devices.
Related: `docs/g0/unity-greybox-prototype.md` (human playtest protocol), `docs/g0/unity-implementation-verification.md`, `docs/g0/unity6-device-spike.md`.

## 1. Why this exists

The Unity 6.3 LTS project and all Unity greybox scripts are complete and compile-verified, but the Unity Editor cannot launch without an account license (`unity license status`: none active; Editor exit 198) and no device/device-farm is available. That blocked the external playtest and any visual iteration on loop feel. The browser proxy unblocks both at the greybox level:

- It implements the same `g0-tumble-v1` rules, FTUE script, pity, caps, Sparring Raid/Wreck, kingdom states, relic album, settings and one-modal HUD in a portrait 3D scene.
- It runs in the installed Microsoft Edge with the repository's existing Playwright-core dev toolchain and vendored Three.js; no new dependency, no CDN, no URL.
- It is explicitly a **proxy**, not a substitute for the Unity build, Unity device/performance spike, final art/audio or the authoritative server.

## 2. How to run

```powershell
# 1. Start the zero-dependency local static server on 127.0.0.1 (default port 5090)
node tools\greybox\serve.mjs
# Open the printed 127.0.0.1 address in a portrait browser window.

# 2. Automated checks
node --test tools\greybox\core.test.mjs
node tools\greybox\playtest-smoke.mjs
```

Query flags: `?fast=1` compresses the ordered timeline 4x for automation, `?mute=1` disables WebAudio, `?seed=<uint>` selects the session seed (default 20261224). `window.greyboxDebug.snapshot()` exposes the state for test scripts.

## 3. Automated results

### 3.1 Browser smoke (Playwright-core + installed Edge, mobile viewport, WebGL)

Command: `node tools\greybox\playtest-smoke.mjs`
Result: **73/73 checks passed**, 0 browser console errors, 0 page errors.

| Area | Evidence |
|---|---|
| Load & scene | config `g0-tumble-v1`; initial coins 0 / pushes 5 / shields 0; WebGL rendered **150 draw calls, 12,572 triangles**; viewport 390×844 |
| Layout & targets | 3 lanes, 4 HUD chips, 4 side buttons, push button 78px; all visible buttons ≥44px at 390×844; 0 horizontal overflow; lanes fit, push button inside viewport, all visible buttons ≥44px at 320×568 |
| FTUE outcomes | `coinsMedium, coinsMedium, raid, relic, shield` on pushes 1-5 |
| FTUE pacing (fast-mode timestamps, ms after navigation; vary slightly per run) | first push ~1,000, first upgrade ~3,500, first raid ~3,700, first relic ~5,150; first upgrade occurred on push 2; first relic within first session |
| Landmark upgrade | cheapest affordable chip clicked on push 2: Farm step 0→1, spent 300 coins (554→254), HUD and pop animation updated; only the best affordable landmark shows the gold action button, other landmarks show compact state pills |
| Raid prompt | push 3 opened the Raid prompt with `Sparring Rival: sparring-1`, `SPARRING` tag, `Vault steal: 303 coins (cap 1000)`, never-wallet wording; `RAID NOW` cleared the prompt and showed `Raid committed against sparring-1 (Sparring): +303 coins` |
| Relic | push 4 granted 1 relic card (1/63) and recorded `first_relic` |
| Shield | push 5 granted 1 shield (1/2), banner `Shield up! Blocks one incoming raid or wreck`; invite teaser shown after the value moment |
| Invariants | coin ledger reconcile delta 0; no negative wallet; shield cap 2; raid steal cap 1,000; all rivals `sparring: true` |
| Panels | Raid panel lists all three Sparring rivals with vault/shield/damage; Album panel shows 9 cards with the owned count matching state |
| Settings | High Contrast toggles root class and modal; Reduced Motion toggles state; both restored; audio/haptics controls present |
| Keyboard | ArrowRight selects Relics lane, ArrowLeft returns to Fortune; Escape closes overlays |
| Dev overlay | shows seed, revision, FTUE timings, faucet/sink reconciliation and the full ordered timeline |
| Incoming wreck (shielded) | DEV incoming wreck consumed the shield (1→0) and showed `Shield blocked a Sparring wreck!` |
| Reset | restores pushes 5, coins 0, total pushes 0, clears FTUE and invite state |
| Unshielded wreck + repair | after reset, DEV incoming wreck damaged Farm (`Farm. Tap it to repair.`), repair chip cleared damage and granted the 120-coin rebuild reward from a 0-coin wallet (`Repaired Farm! Rebuild reward +120`) |

### 3.2 Accessibility scan (`node tools\greybox\a11y-smoke.mjs`)

axe-core WCAG 2 A/AA + 2.1 A/AA over five states (home, after first push, Raid panel, high-contrast Settings, Dev overlay): **0 serious/critical, 0 advisory violations, 19 passes per state**. The only initial finding was the DEV button's accessible name not containing its visible text; fixed with `aria-label="DEV — open developer overlay"` and re-verified.

### 3.3 Browser core tests (`node --test tools\greybox\core.test.mjs`)

**6/6 pass**:
- config lanes/policy/weights match the G0 contract (weights sum 100, raid/wreck/jackpot remain in every lane);
- FTUE script, first upgrade at push 2, first raid/relic/shield at pushes 3/4/5;
- same-seed determinism and different-seed divergence;
- raid/wreck/incoming damage/repair/shield block rules, Sparring labels and steal cap;
- album unique bound, duplicate dust ledger and crafting reconciliation;
- **120 players × 14 days**: 97.5% world completion, median day **10.7**, max meaningful gap 2, max big-moment gap 10, max visible gap 2, shield cap/raid cap/no negative wallet/reconciliation all clean. This matches the reference Node simulator (96.1%, day 10.7) and Unity core test (96.0%, day 10.9).

## 4. Visual review and layout fixes

Screenshots were captured to the OS temp folder (`%TEMP%\kilo\greybox-web\`) and reviewed at 390×844 and 320×568 (normal, Raid panel, high-contrast Settings, Dev overlay):

- `greybox-390-after-ftue.png` — finished first session with Farm repaired, Windmill 500c highlighted as the next actionable goal, Rocco shield ring, HUD and bottom controls.
- `greybox-390-raid-panel.png` — Sparring rival board panel.
- `greybox-390-high-contrast.png` — black/white/yellow high-contrast Settings modal.
- `greybox-320.png` — 320×568 compact layout (resting labels hidden, controls ≥44px, no overflow).
- `greybox-390-dev.png` — dev overlay with FTUE timings and timeline.

Fixes made from the visual pass:
1. Moved the four side buttons from a left vertical rail (which covered left-column landmarks and their chips) into a horizontal row above the lane selector; this also became the Unity HUD layout and touch targets were raised to ≥44pt-equivalent virtual heights.
2. Decluttered landmark chips: only the single best affordable landmark (or a damaged one) shows the gold cost button; all others show compact `Name · state/cost` pills; resting labels hide below 351px width so the actionable chip stays readable.
3. Brought the three Sparring rival plots forward (`z=-4.9`) so the board sits near the visible foreground instead of behind the bottom bar (Unity builder updated to the same positions).
4. Fixed modal close button width, added full-width prompt/close styling, ensured banner/DEV don't overlap, and kept the camera composition consistent with the Unity home/focus framing.

## 5. What testers can do now

Give testers `node tools\greybox\serve.mjs` and the printed 127.0.0.1 address, then run the protocol in `docs/g0/unity-greybox-prototype.md` (6-10 external testers, 13+, 10-15 minutes, think-aloud, survey). Record results in `docs/g0/greybox-playtest-report.md`. The proxy records FTUE timestamps in the Dev overlay and in `window.greyboxDebug.snapshot().ftue`; moderators can note comprehension, recall of the domino fantasy, "would play again" and friction points.

## 6. Honest limits

- Not a Unity run and not a device performance measurement; Unity Editor/runtime and Android build remain blocked by license activation and devices.
- Three.js `renderer.info` (150 calls / 12.5k triangles at the first-session view) is the proxy scene only and must not be compared to the Unity device budgets.
- The browser proxy commits outcomes in the browser mock; the server remains authoritative from G1.
- Automated smoke checks behavior/layout/invariants, not human comprehension or fun; human playtest evidence is still required for G0 exit.
- Screenshots stay in the OS temp folder and are not committed; the repository approval inventory rejects unregistered binary files.

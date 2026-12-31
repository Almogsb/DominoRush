# R&D Review Board - Domino Rush: Tumble Kingdoms (Wave 2)

Date: 2026-12-25
Reviewers (roles): QA Lead, UX/UI Design, Art Direction, Audio, Game Design/Economy, Performance, Accessibility, Production/Store.
Scope reviewed: `unity/DominoRushTumble/Assets` (v2 vertical slice + Wave 2 world art, VFX, UI polish, achievements), `config/g0/tumble-config.v2.json`, `tools/economy/tumble-sim-v2.mjs`, `docs/g0/ui-ux-design-system.md`.
Inputs run by the board: headless core tests (24/24), v2 economy simulator (all acceptance bands), v2 node tests (7/7), greybox node tests (6/6), Windows player screenshot captures (`-shotPath`) with clean logs, static code review of the Boot/UI/Features/Save code, Unity project verify, EditMode 8/8, PlayMode 1/1 (reported by the build owner; this board did not launch the Editor).

## 1. Department scorecard (1-10; where "10" = AAA store-ready)

| Department | Score | One-line verdict |
|---|---:|---|
| Game Design & Economy | 7.5 | Clear, fair, band-verified loop (Tumble→Kingdom→Raid/Album→meta); content volume and long-term live-ops depth still vertical-slice scale |
| UX & UI/UX craft | 7.5 | Clean UGUI HUD, 12 reachable sheets, icons/labels/focus on one-tap flow; needs localization, screen-reader semantics, more tactile micro-feedback |
| Art & Presentation | 6.0 | Huge step up from greybox: articulated Rocco, six distinct 4-tier landmarks per world, Candy Harbor theme, props, toon/water/sky shaders; still primitive-built diorama, no authored meshes/textures/animation rigs |
| Audio & Haptics | 6.5 | Fully procedural first-party audio (pooled SFX/UI, ambient, 76.8s music loop) + haptics; startup synthesis cost and lack of authored mix/mastering remain |
| Performance & Scalability | 6.5 | 60 fps target, pooled VFX/coins, HUD text refreshed at 10 Hz, SSAO removed, no per-frame list allocation in HUD; world object count and startup audio synthesis need device profiling |
| Accessibility & Inclusion | 6.0 | Reduced motion, high contrast, text size, audio/haptics, 96px targets, keyboard 1/2/3/Space/Esc/F3; missing screen-reader metadata, RTL/localization, and device/large-text audit |
| Reliability & QA | 7.0 | 24 core + 8 EditMode + 1 PlayMode tests, save checksum/corruption recovery, deterministic replay hash, economy reconcile; gaps in click-level UI tests, save migration tests, quit-time regression tests, device matrix |
| Store / Production readiness | 3.0 | Offline demo build only: real IAP/backend/analytics/crash reporting/privacy policy/store assets/localization/device validation are external blockers (see `store-readiness-review.md`) |
| **Weighted vertical-slice overall** | **6.7** | Strong, testable vertical slice; not yet a 10/10 live game |

## 2. Findings by department

### Game Design & Economy
- **P0 (resolved in Wave 2):** none open. Charge cadence (every 5 pushes, 19.6% of pushes, 69.3% big-moment rate), raid targeting/revenge, world 2 and meta faucets all sit inside the acceptance bands (`docs/g0/economy-simulation-report-v2.md`).
- **P1 - Content depth:** only two worlds (12 landmarks), 18 live cards, 20 achievements, 2 events, 1 pass, 4 quest templates. Coin-Master-class retention needs 4-6+ worlds, a larger card/album library, seasonal event rotation, collections/sets, pets/companions, and a reason to return after day 14. The config structure supports this without code changes (worlds/events/achievements are data-driven).
- **P1 - Social loop is preview-only:** Sparring/Guild/League are deterministic mocks. Real-player raids, guild requests and weekly leagues need the Phase C authoritative backend; until then keep the "Preview/Sparring" labels visible everywhere (already enforced in UI copy and target picker).
- **P2 - Offer cadence:** only the Starter Pack offer trigger exists (first social win). Add rule-based but transparent triggers after value moments (e.g., returning after 24h with unclaimed quests) with no dark-pattern pressure.

### UX & UI/UX craft
- **P0 - Resolved this wave:** rail captions were dark-on-dark (fixed to warm light), PUSH/domino/shield/gem icons were malformed due to a boolean-expression bug (rewritten), landmark buttons were 224px wide and overlapped (now 188x76, clamped x ±300 / y -520..380), top-goal text wrapped onto the level badge (now `Next: <landmark> <cost> | Big <= N`), clouds drifted behind the top HUD (moved up/far), and HUD text was rebuilt every frame (now throttled to 10 Hz; chip pops/glow/banner fade remain per frame).
- **P1 - Screen-reader/keyboard semantics:** UGUI buttons have visual labels but no accessibility metadata (no screen-reader labels/roles). Unity 6 has an accessibility module; adopt it or add a native bridge. Keyboard shortcuts exist (1/2/3 lanes, Space push, Esc close, F3 perf) but there is no visible focus ring/tab order for gamepad/keyboard-only play.
- **P1 - Localization/RTL:** every string is hard-coded English in `GameUiController`, `UiContent`, `GreyboxGame` and feature code. No string tables, no font fallback for Hebrew/Arabic/CJK, no RTL mirroring. This blocks the 10-12 launch languages on the plan.
- **P2 - Feedback depth:** no haptic on sheet open/claim; quest/event/pass/achievement claims rebuild the sheet (scroll resets to top) - keep scroll position or animate the row; the album grid has no card art variation beyond colour.
- **P2 - Number formatting:** `ToString("N0")` is culture-dependent rather than pinned to `CultureInfo.InvariantCulture` in one label; pin all UI number formatting for consistency.

### Art & Presentation
- **P1 - Authored assets:** the diorama is still built from Unity primitives and procedural shapes. It now reads as a coherent toy world (Rocco with hat/scarf/striped tail; farm/windmill/mill/town gate/orchard/cottage with 4 tiers; lighthouse/candy shop/pier/carousel/balloon dock/harbor bell for Candy Harbor; trees, clouds, sky islands, fences, lollipops, grass patches; camera pushed in ~1.4x, FOV 55). For final art, replace landmark/Rocco primitives with authored low-poly meshes, a rigged Rocco (Animation/Animator), and hand-painted/procedural-baked textures.
- **P2 - Lighting/post:** ToonDiorama + Water + SkyGradient render cleanly in the player; add a subtle post stack (bloom, vignette, colour grading) only after low-end device profiling; SSAO was removed to fix a runtime error and should not return without resources.
- **P2 - World-2 transition:** Candy Harbor is built when the player completes Sunny Valley via `GreyboxWorldBuilder.ApplyWorldTheme`; verify in a human playtest that the theme swap moment (beacon + fireworks + banner) reads clearly.

### Audio & Haptics
- **P1 - Startup cost:** `AudioDirector.Initialize` synthesizes all clips synchronously (including a 76.8 s music loop). On low-end Android this can add hundreds of ms to first frame. Move music/ambient synthesis to a coroutine or lazy on first idle frame; measure with device profiling.
- **P1 - Haptics fidelity:** Android haptics fall back to a single `Handheld.Vibrate()` pulse because the Audio assembly does not reference `UnityEngine.AndroidJNIModule` (adding the reference did not resolve the build error in the Editor compile path). Restore light/medium/heavy patterns via a small platform bridge in G1 and verify on a physical device.
- **P2 - Mix:** no adaptive music layers keyed to charge/big moments beyond the existing tension/stinger API; add ducking and a music variation for Candy Harbor.

### Performance & Scalability
- **P1 - World object count:** the diorama adds ~300-450 primitive renderers and ~35 materials; no static batching/mesh merging or LOD. Profile on a 4 GB Android device (budget: 60 fps, p95 frame <= 16.7 ms, < 300 draw calls best effort).
- **P1 - Allocations:** `GameUiController.HandleKeyboard`/`UpdateHud` are now clean per frame, but `UpdateLandmarkButtons` projects every frame and sets labels each frame (strings only change on state change - move label updates into the 10 Hz text refresh and keep only projection per frame).
- **P2 - Texture/Sprite cache:** `ProceduralTextures` caches sprites by string key; fine, but keep an eye on cache growth if more icon types are added (bounded by fixed icon set today).

### Accessibility & Inclusion
- **P0 (resolved):** live High-Contrast/Text-Size rebuild (`RebuildHudForTheme`), reduced-motion path across sheet animation, camera shake, hit-stop and VFX; 96px+ reference targets.
- **P1:** screen-reader labels, focus order, switch-access/gamepad navigation, caption for audio-only cues (floating text already mirrors rewards visually), and a large-text regression pass at TextSizeStep 2 on 320x568.
- **P2:** colour-only lane selection adds shape/icon + gold highlight; verify in grayscale.

### Reliability & QA
- **P0 (resolved):** quit-time `NullReferenceException` in `VfxDirector.ClearAll` (destroyed quads) was found by the screenshot QA run and fixed by guarding `quad != null && quad.gameObject != null` in all pool paths (`VfxDirector.cs`, `FloatingRewardText.cs`); player logs are now clean for home/push/album/world/shop/awards captures.
- **P1 - Test gaps:** add (a) a PlayMode test that opens each sheet and clicks one action per sheet, (b) a save-migration test across versions and corrupt-file quarantine, (c) a build-smoke gate that fails on any `NullReferenceException`/`Exception` in the player log (script currently checks this), (d) EditMode acceptance for achievements/validator (core covers logic), (e) screenshot regression at 540x960/1080x1920 for HUD + 12 sheets.
- **P1 - QA matrix:** physical Android/iOS device launch, thermal/battery, 320x568 and notch devices, offline/airplane, audio interruption, background/foreground resume (timers use injected clock; verify real background elapsed time), low storage.
- **P2 - Logging:** `GameLauncher: screenshot written` and `DebugSnapshot` exist; add structured run diagnostics behind a dev flag and crash reporting in Phase C.

### Store / Production readiness
- **P0 - External blockers:** real IAP + receipts, Phase C accounts/backend/ledger, privacy policy/terms/IARC, analytics consent + crash reporting, signed AAB with portrait lock/target SDK, store assets, localization, device validation. Full matrix and top-10 list: `docs/g0/store-readiness-review.md`.
- **P1:** auto-rotate flags are enabled in `ProjectSettings.asset` (runtime sets portrait; lock project settings to portrait before release); `bundleVersion` 0.1.0 and `AndroidBundleVersionCode` 1; Android build is an APK, not AAB; Unity splash remains (Personal licence).
- **P2:** remove or gate Dev sheet behind a build flag for release; ensure simulated-shop labels stay until real billing replaces them.

## 3. Top 20 backlog (impact x effort)
1. **(Done)** Fix VFX quit-time NRE + add player-log exception gate in build smoke.
2. **(Done)** HUD readability/layout/icon/camera fixes + 10 Hz text refresh.
3. **(Done)** Attach/upgrade world art, Rocco articulation, Candy Harbor theme, VFX integration hooks.
4. **(Done)** 20 achievements + Awards sheet + core test (24/24).
5. **(Done)** Live theme/text rebuild + card-grid album + Rocco emblems + XP bar + level-up feedback.
6. Real IAP abstraction + server receipt validation + restore purchases (L, blocker).
7. Phase C backend: accounts, cloud save, authoritative sink/ledger, real rival pool (L, blocker).
8. Localization framework (string tables, RTL, font coverage) + first 10 languages (L, GA blocker).
9. Screen-reader/focus/gamepad accessibility + accessibility audit (M).
10. Startup audio: lazy/coroutine synthesis + device frame-time profiling (M).
11. UI interaction PlayMode tests (click each sheet action) + screenshot regression harness (M).
12. Lock portrait, explicit target SDK, AAB + keystore, version code automation in `g0-unity-build.ps1` (S).
13. Authored low-poly meshes + rigged Rocco animation set (L, G1 art).
14. Post-processing stack + more lighting/prop variety after device profiling (M).
15. Content expansion: worlds 3-4, more cards/achievements/events/pass seasons driven by config (L).
16. Retention/offer cadence config (transparent value-moment offers) (S).
17. Privacy policy/terms + store listing kit execution + icon/feature/screenshots (M, blocker).
18. Physical-device QA matrix + thermal/battery report (`unity6-device-spike-report.md`) (M, blocker).
19. Haptics light/medium/heavy platform bridge + on-device verification (S).
20. Remove/restrict Dev/Perf overlay and simulated labels according to release flavour (S).

## 4. Definition of done - 10/10 vertical slice
- All automated gates green: core 24+/24, EditMode/PlayMode suites incl. click-through UI tests, v2 economy all bands, Windows + Android + (when macOS) iOS builds with zero exceptions in smoke logs, offline-check 11/11.
- First 10 minutes on a fresh install: FTUE pushes → first upgrade → target picker → relic → shield → invite → first offer; no text clipping at 320x568; safe areas respected; reduced-motion/high-contrast/text-size all functional and persisted.
- Device budgets met on low-end Android: 60 fps target, p95 frame < 16.7 ms (or 30 fps tier), cold start < 3 s, memory < 350 MB, thermal/battery stable over 30 min; documented in `unity6-device-spike-report.md`.
- Real money and social are either fully implemented with server authority and policy compliance, or clearly absent from the store build (no simulated purchases in a paid/live SKU).
- Privacy policy, terms, data safety, age rating, store assets, support contact and localization in place; trademark cleared.
- Human external playtest (6-10 testers) completed with no severity-1/2 usability issues.

## 5. Top 5 moves that most raise product quality now
1. **Ship the real store foundation:** billing + backend + compliance (turns the demo into a launchable product).
2. **Localization + accessibility semantics:** biggest reach and store-review risk reduction per unit of effort.
3. **Device profiling and startup audio tuning:** protects the 60 fps/low-end promise that the art/VFX wave just raised.
4. **UI automation + screenshot regression:** locks in the Wave 2 visual gains and prevents quit-time/layout regressions.
5. **Content scale via config:** more worlds, cards, achievements and event seasons without new engine code.

**Board verdict:** the v2 vertical slice is coherent, fair, testable and visually/UX-presentable; it is a strong foundation (6.7/10) but not yet a 10/10 AAA product until the store, backend, localization, device-validation and authored-art departments close their gaps.

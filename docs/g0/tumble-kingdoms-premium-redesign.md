# Tumble Kingdoms — "Royal Storybook" premium redesign (v3)

Date: 2026-12-28
Scope: implement the v3 design system plan across the Unity Tumble Kingdoms client (UI skin, HUD, sheets, Build mode, 3D world, post-processing, VFX, audio, docs), then validate with the Unity verification suite and the 37-shot UI gallery.

## What shipped

### UI skin and typography
- `Core/Boot/UI/UiTheme.cs` — v3 palette (Ink `#2A1430`, Cream/Parchment, Velvet `#2A1554`, Gold `#FFC53D`, Green `#29C666`, Blue `#3B7BFF`, Rose `#F0509E`, Amber/Orange/Plum) with ramps and high-contrast overrides.
- `Core/Boot/UI/UiSkin.cs` + `Editor/UiSkinBaker.cs` + `Resources/UiSkin/{components,components2,icons}.png` — baked 9-slice panels, buttons, chips, badges, bars and 64 icons; runtime falls back to procedural drawing when the atlas is missing or High Contrast is on.
- `Resources/Fonts/{LilitaOne-Regular,Sniglet-ExtraBold,Sniglet-Regular}.ttf` + `UiFonts` — display face for headings/buttons, body face for copy; `FloatingRewardText` now uses the display face instead of LegacyRuntime.
- `Core/Boot/UI/UiFactory.cs` / `UiMotion.cs` / `UiSheetAnimator.cs` — skin-first components with press scale 0.96, pulses, count-ups, 180 ms sheet slide, gloss, and reduced-motion guards.
- `Resources/Brand/app_icon.png` — app icon set in ProjectSettings; product name kept.

### HUD, sheets and Build mode
- `GameUiController.cs` — velvet top bar with level medallion + XP ring, coin/gem (+shield when > 0) velvet pills, hub and settings medallions; parchment goal strip with Rocco medallion and progress bar; 11 circular rail medallions (RAID, ALBUM, QUESTS, EVENTS, PASS, SHOP, GUILD, LEAGUE, BUILD, SETTINGS, AWARDS); velvet play dock with lane cards, charge capsules + label, glossy green PUSH with gold rim and charged glow, Rocco hint bubble; parchment/gold frames on all sheets, build select trail, build level HUD/result/Codex; landmark buttons clamped in x [-300, 300] now pass an automatic vertical de-overlap (186 x 82 px) so labels never stack (verified on Candy Harbor where Lighthouse/Pier previously overlapped).
- `HudFx.cs` — screen-space reward feedback: 4-9 coins fly from the stage into the coin chip along staggered bezier arcs and pulse it; big moments pop a gold glow + ring; Jackpot / CoinsLarge add 44 pastel confetti shards; `raycastTarget = false`, self-destroying, skipped under Reduced Motion (chip pulse fires immediately instead).

### 3D world and post-processing
- `Shaders/ToonDiorama.shader` — added gloss (`_SpecColor`, `_SpecPower`, `_SpecStrength`) in all three CBUFFERs; `MakeMaterial` maps metallic/smoothness to gloss so gold, candy and water catch highlights.
- `Shaders/SkyGradient.shader` — drifting 4-octave fbm clouds with horizon fade and sun tint.
- `Shaders/BlobShadow.shader` (new) + `BlobShadowMaterial()` — radial contact-shadow quads under Rocco, all six landmarks, and every Sparring rival.
- `GreyboxGame.cs` — desktop-only runtime post-processing: Neutral tonemapping, Bloom (1.18 / 0.22 / scatter 0.60, warm tint), Color Adjustments (exposure -0.12, contrast +5, saturation -8), Vignette 0.24; HDR + SMAA (medium) on desktop, disabled on mobile. `DominoRush.Core.Boot.asmdef` and the compile-check project now reference `Unity.RenderPipelines.Core.Runtime` and `Unity.RenderPipelines.Universal.Runtime`.

### VFX and audio
- `VfxPools.cs` — new `VfxStar` 4-point star texture + `StarMaterial`; sparkles >= 0.7 use it.
- `VfxDirector.cs` — floating reward text uses `UiFonts.Display` (LegacyRuntime fallback only).
- `TumblePresentationDirector.cs` / `GreyboxGame.cs` — `coins_fly` triggers `PlayHudCoinStream` from the focus point; big moments trigger `PlayHudCelebration(grand)` for Jackpot / CoinsLarge.
- `AudioDirector.cs` — new procedural `ui_open` (sheet open), `ui_redeem` (claim success, brighter for doubled/free and awards), `charge_ready` (meter reaches 5/5), with `PlayUiOpen`, `PlayRedeem(bool big)`, `PlayChargeReady`; hooked into sheet open, all claim handlers, and the HUD charge refresh.

### Docs
- `docs/g0/ui-ux-design-system.md` rewritten as v3 "Royal Storybook" (tokens, typography, skin atlas, HUD/sheets/Build mode, world/post/VFX/audio, accessibility, QA checklist, known gaps).
- `docs/g0/screenshots-v3/` — 16 curated gallery captures + `manifest.tsv`.
- `artifacts/ui-shots/` — full 37-shot gallery + `manifest.tsv` (made locally by `scripts\g0-ui-shots.ps1`; ignored by git).

## Verification

| Check | Result |
|---|---|
| `scripts\g0-unity-verify.ps1 -EditorTests` — core logic tests | **29/29 passed** |
| Unity presentation compile check (real Unity 6000.3.31f1 reference assemblies) | **0 warnings, 0 errors** |
| Unity project structure verify (Unity CLI) | **clean** |
| Unity Editor EditMode tests | **10/10 passed** |
| Unity Editor PlayMode tests | **2/2 passed** |
| `scripts\g0-ui-shots.ps1` (Windows rebuild + 37 captures) | **37/37 passed** |
| `scripts\g0-unity-build.ps1 -Target Android` | **PASS — ARM64 APK 31,023,930 bytes** |
| Player logs of all 37 captures scanned for Exception / NullReference / Shader error | **0 hits** |
| `scripts\offline-check.ps1` — all 11 stages (incl. Documentation facts, Contradiction check, 351/351 specs, build, URL scan) | **11/11 passed** |
| `scripts\roadmap-sync.ps1 -Check` | **current** — `docs/roadmap/roadmap.json` was found truncated to 0 bytes (mtime 2026-12-28 11:21); rebuilt from the last valid projection (`progress/status.json` 2026-12-24) plus the 2026-12-25..28 evidence/log entries (8 phases, 7 workstreams, 42 tasks, 16 findings, 22 decisions, 9 gates, 15 plans, 4 blockers, 31 log entries; readiness 42.9%), projected with `-Update`; contradiction check green |

## Known gaps / notes
- Physical Android device profiling, touch feel and haptics were not re-run in this pass; post-processing is intentionally desktop-only.
- The `-shotWorld 2` capture still shows the valley palette instead of Crystal Cavern (pre-existing screenshot-path palette quirk; the game's normal world switch uses `ApplyWorldTheme`).
- Coin-flight and confetti are time-limited animations (~0.6-1.5 s) and therefore not visible in the still gallery; they are covered by compile + PlayMode smoke and code review.
- `docs/roadmap/roadmap.json` recovery: the source file was 0 bytes and no intact copy existed in git, editor backups or tool output, so it was rebuilt from the 2026-12-24 projection (`progress/status.json`) and updated with the 2026-12-25..28 work (R0-07 evidence, R0-08/R1-04 done, R1-03/R2-04 active, R1-07/D14/D22/B4 mojibake fixed, 3 new log entries). Older detail that existed only in the lost file (e.g., extra task evidence between 12/24 and the loss, original phase weights) may differ from what was there before; the dashboard readiness moved 38.6% -> 42.9%.

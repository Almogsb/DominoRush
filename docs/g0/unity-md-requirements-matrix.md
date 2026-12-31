# Markdown-driven requirements -> Unity implementation matrix

Date: 2026-12-27
Prompt: "Go over all the .md files in our folder and start making adjustments to Unity and implement everything - everything is approved."
Scope of this pass: every `.md` in the repo (151 files) was grouped and reviewed for Unity-facing requirements. This matrix records what was implemented in this pass (Wave 4) and what remains for later waves.

## 1. Implemented in Wave 4 - Domino Rush 2.0 "Build & Topple" in Unity

Source docs: `docs/2.0-core-design.md` (section 8 "Next steps (Phase 1): Build the Unity Build/Topple scenes against the server events[]"), `docs/2.0-art-bible.md` (stones, snap slots, shape language, build path), `docs/VISUAL_ANIMATION_REQUIREMENTS.md` (PLACE/TOPPLE presentation, camera, speed), `docs/adr/0002-topple-commit-protocol.md` (commit once, animation never changes outcomes), `docs/adr/0009-perfect-topple-targets.md`, `config/build/levels/*.json`, `docs/2.0-build-golden.json`.

- **Pure C# solver parity port** in `unity/DominoRushTumble/Assets/Features/Build/` (assembly `DominoRush.Features.Build`, no engine references):
  - `BuildModels.cs` - schema 1 models: `BuildLevel`/`BuildNode`/`BuildEdge`/`BuildStarGoal`/`BuildLimits`, the ten approved stones (Gold, Gem, Wild, Fire, Chain, Key, Shield, Heavy, Bouncer, Mystery), placements, validation errors, timeline events, stalls, `BuildToppleResult`, golden vector DTO.
  - `BuildJson.cs` - dependency-free JSON reader (no System.Text.Json in Unity netstandard2.1), `BuildLevelCodec` (level + catalog), `BuildGoldenCodec`.
  - `BuildSolver.cs` - faithful port of `src/DominoRush.Domain/Rules/BuildSolver.cs`: level lint and run validation (stable codes `schema`, `slot`, `slot-duplicate`, `stone`, `inventory`, `budget`, `orientation`, `empty`, `gem-slot`, `goal-*`, `connectivity`...), fixed rule order (gate/hazard before activation, Fire ignite next two, Chain replay previous three, Heavy impulse 3, Wild bridge, Bouncer redirect, Mystery seeded from `Mix(seed, activationIndex)`), caps, stall reasons (`gap`, `gate-locked`, `hazard`, `dead-end`, `cap`), star goals in ascending order, FNV-1a 64 hash over seed|levelVersion|score|stars|status|placements.
  - `BuildCampaign.cs` - catalog, six-world ordering (Sunny Valley, Candy Harbor, Crystal Cavern, Sky Garden, Toy Factory, Moon Festival), star persistence encoding, world/level unlock rules (clear a level for the next; clear a world's finale for the next world), best-star merge; plus `BuildAutoPlanner` (greedy planner with Key/Shield placement before gates/hazards, Wild gap bridging when budget < path length, Fire early, Chain late, Gem on gem slots) used by the AUTO button and QA.
- **Content**: all 60 approved levels from `config/build/levels/*.json` (10 per world x 6 worlds) shipped in `Assets/Resources/build-levels.json` (59 KB); validated at load.
- **Unity Build mode** (`Assets/Core/Boot/BuildModeController.cs` + `BuildStage.cs`, wired via `GreyboxGame.BuildMode` and the new **BUILD** rail tile; HOW moved into Settings):
  - Level select sheet: six world ribbons (locked state explained), 60 level buttons with best stars and unlock gating, total stars /180.
  - 3D build stage on the valley board: node markers (Start flag, gold Finish star, branch pads), slot pads with Gold rim colored by type (normal, gate posts, hazard spikes, branch purple, gem cyan + spinning floating gem), ten distinct 3D stone models with shape + emblem + edge studs (colourblind-safe silhouettes), selected ring, idle gem bob/rotation.
  - Build HUD: LEVELS/Back, level title, placed/budget + gems, goal strip ("1-star: topple all | 2-star: score | 3-star: gems"), stone tray built from the level inventory with remaining counts and selected highlight, CLEAR / AUTO / TOPPLE! (green when ready), toast messages, SKIP during the replay, 96px+ virtual targets.
  - Slots are tapped via projected UGUI chips positioned over the 3D slots (place selected stone, tap a placed stone to remove it); placement enforces budget and inventory; slots hide during the replay so the 3D topple is visible.
  - TOPPLE commits once: `BuildSolver.Resolve` is called, the ordered `events[]` timeline is replayed with falling stones (impulse-scaled), dust-free clacks by stone material, VFX bursts/floating text (+score, GEM, BRIDGE, UNLOCK, MYSTERY, FIRE), gem collection, SKIP fast-forward; the result is the solver's committed result (presentation never changes it).
  - Result sheet: TOPPLE COMPLETE / CHAIN STALLED, earned stars (proper 5-point star icons), score, gems, stones/events/bridges/replays, stall explanation with guidance, RETRY (free, no energy), LEVELS, NEXT LEVEL (unlocked by >=1 star). Best stars persist in the save (`PrototypeSession.BuildStars`, key `buildStars`).
  - Deterministic screenshot CLI: `-shotBuildSelect`, `-shotBuildLevel <id>`, `-shotBuildAuto`, `-shotBuildTopple`.
- **Screenshot flow**: a small HUD-visibility fix was required (`GreyboxHud.SetVisible` / `GameUiController.SetCanvasVisible`) because toggling the HUD GameObject also deactivated the GameRoot; Build mode now only hides the HUD canvas and pauses its Update.
- **Tests**: core **29/29** (adds BLD-CATALOG-UNITY-01 all 60 levels parse/validate/match config; BLD-GOLDEN-UNITY-01 **13/13 golden replays match the server hash, score, stars, gems, bridges, replays and every event field**; BLD-RUN-UNITY-01 validation/ determinism / seed-sensitive Mystery / explicit stalls; BLD-PLAN-UNITY-01 auto planner **60/60 levels toppled**, avg 2.75 stars; BLD-CAMPAIGN-UNITY-01 stars/unlock/next-level), EditMode 8/8, PlayMode **2/2** (new `BuildModePlacesAutoAndTopples`: open -> level select -> sv-01 -> manual place/remove -> AUTO -> TOPPLE -> result with >=1 star -> stars saved -> save/load -> close -> HUD restored).
- **Evidence**: Unity verify all checks passed; Windows player rebuilt + 10 s smoke clean; Android ARM64 APK 30,061,248 bytes; fresh Build-mode captures (`build-select3.png`, `build-level3.png`, `build-topple.png`, `build-result3.png`) with 0 exception lines.

## 2. Grouped review of every markdown file

### 2.0 product docs (Unity-facing)
| Doc | Unity requirement | Status |
|---|---|---|
| `docs/2.0-core-design.md` | Unity Build/Topple scenes against server `events[]`, level schema 1, ten stones, solver rules, score/stars/gems, free retries | **Implemented in Wave 4** (port + 60 levels + 3D Build mode + parity tests). Server/web `/preview`, crown shop, build pass/goals/ads/league remain server-side features not mirrored in Unity yet. |
| `docs/2.0-art-bible.md` | Bright 3D diorama, painted/ceramic/gem/metal stones, Rocco production rig + 5 outfits, six worlds (Sunny Valley, Candy Harbor, Crystal Cavern, Sky Garden, Toy Factory, Moon Festival), budgets (draw calls, triangles, 60/30 fps tiers), gold-framed UI, layered clacks | **Partially implemented**: bright diorama + toon/water/sky shaders + ten 3D stone models + Rocco articulation + six worlds in Build levels; **pending**: authored meshes/textures/fur cards/rig + outfits, Tumble worlds 3-6, bloom/ACES tier, device budget profiling. |
| `docs/2.0-art-direction.md` | Palette tokens (sky/grass/board/gold/cream/ink/red/green/blue/violet/pink), ability-first stone emblems, pips as side studs, Rocco outfits (explorer/pirate/builder/chef/astro), one-hand layout with STRIKE at bottom | **Mostly aligned**: Wave 3 UI palette is close to the 2.0 tokens (gold/cream/green/orange/plum/sky/pink); Build stones use emblems + edge studs; portrait bottom action; **pending**: exact token swap, Rocco outfit system, full-screen pages pattern. |
| `docs/2.0-preview.md`, `docs/2.0-pilot-readiness.md` | Web preview and pilot readiness | Web/server track (already implemented there); Unity Build mode is the Phase 1 counterpart. |

### Line / lane game docs (web core; Unity equivalent is the Tumble vertical slice)
| Doc | Unity equivalent | Status |
|---|---|---|
| `docs/game-rules.md`, `docs/adr/0001..0046`, `docs/architecture.md`, `docs/API*`, `contracts/*` | Tumble 3-lane model, charge, raids, shields, album, quests, events, pass, levels | Implemented as the Unity v2 Tumble slice (config v2, pure C# services, tests); line-stone mechanics (Echo, Bomb, Skip, Wild match, bet ladder, sequence panel) belong to the legacy web line core and are not ported to Unity. |
| `docs/daily-and-notifications.md` | Daily gift + login streak; local notifications | Daily gift + 7-day streak implemented; **local notifications not implemented**. |
| `docs/seasons.md` | Monthly adventure / season pass | Tumble Pass (30 tiers) exists; **monthly season adventure engine pending**. |
| `docs/machine-and-empire.md` | Domino Machine and Domino Empire permanent upgrades | **Pending** (not in Unity). |
| `docs/SIDE_GAMES_AND_EVENTS.md` | Generic side-game envelope + merge mini-game + turn exchange | Tumble Rush / Vault Raid events exist; **merge side-game pending**. |
| `docs/ASYNC_BATTLES_AND_PROGRESSION_SPEC.md` | Attack/Shield stones, async raid, PERFECT timing mini-game, strict coins/gems separation, daily gift, season, Machine/Empire, notifications | Raid/wreck target choice + 12h 20% revenge + shields implemented; arms/gems separated (gems only via config/DEV/shop in Tumble); **PERFECT timing mini-game and Machine/Empire pending**. |
| `docs/adr/0047-3d-tower-and-rocco.md` | 3D tower + 3D Rocco with outfits and click zones | Rocco 3D model + land/tower blurbs in Unity; **Tower page with clickable tiers pending** (web has it). |
| `docs/VISUAL_ANIMATION_REQUIREMENTS.md`, `docs/VISUAL_ARCHITECTURE.md` | Game logic separate from animation/presentation; PLACE/TOPPLE timelines; camera system; speed modes; 60 fps, no per-frame managed allocations | Separation implemented (BuildSolver -> events[] -> BuildModeController replay; Tumble resolver -> timeline -> Director/VFX); SKIP/speed; pooled VFX; camera shots; **instant/fast/normal speed toggle for Build replay not yet exposed** (SKIP covers fast-forward). |
| `docs/UI_STYLE_GUIDE.md`, `docs/accessibility.md`, `docs/visual/*` | Colour tokens, typography, motion, WCAG/axe, 44 px targets, reduced motion | Unity UI has candy palette, bold shadow labels, reduced motion, high contrast, text size, 96 px virtual targets, keyboard shortcuts; **screen-reader semantics, gamepad focus, RTL/localization pending**. |

### G0 business / production / review docs
| Doc | Unity requirement | Status |
|---|---|---|
| `docs/g0/competitor-teardown.md`, `kpi-tree.md` | Coin Master-style feel, retention/KPI instrumentation events | Visual/UX restyle done (Waves 2-3); **analytics event instrumentation pending** (offline). |
| `docs/g0/economy-model.md`, `economy-simulation-report-v2.md`, `config/g0/*` | v2 economy, bands, Charge, raids, worlds, meta | Implemented and green (all bands PASS, 2000x14d). |
| `docs/g0/legal-privacy-risk-memo.md`, `funding-staffing-envelope.md`, `soft-launch-market-recommendation.md`, `backend-gap-assessment.md` | Compliance, staffing, markets, Phase C backend | Documented; **external** (counsel, funding, backend). |
| `docs/g0/unity6-device-spike.md`, `unity-implementation-verification.md`, `unity-v2-vertical-slice-report.md`, `unity-greybox-prototype.md`, `greybox-web-proxy-report.md` | Device tiers, verification evidence, prototype brief | Evidence kept current through Wave 4; **physical-device measurements still external**. |
| `docs/g0/ui-ux-design-system.md`, `rnd-review-2026-12-25.md`, `store-readiness-review.md` | Design system, R&D department scorecard, store checklist | Updated by waves; Store readiness external blockers unchanged (IAP, backend, legal, store assets, localization, device QA). |
| `PRIVACY.md`, `TERMS.md`, `LICENSE_AND_APPROVALS.md`, `THIRD_PARTY_NOTICES.md`, `README.md`, `AGENTS.md`, `STATUS.md`, `TASKS.md`, `COPILOT_BUILD_SPEC_HE.md`, `.github/*` | Product policy, approvals, tracking rules | Respected: no new dependencies, no binaries, no URLs, config versioned, STATUS updated per wave, offline-check gates kept green. |
| `docs/adr/0027-live-events.md`, `0017-season-engine.md`, `0018-daily-gift-and-notifications.md`, `0019-level-up-rewards-and-stone-tiers.md`, `0008-progression-charge-levels-upgrades-multiplier.md`, `0005-combos-and-wild-maximization.md`, `0038-side-games-and-turn-exchange.md`, `0044..0046` | Events, season, streak, level rewards, charge, combos/bets | Events/pass/levels/charge/streak implemented in Tumble; bets/combos/wild match belong to web line core; season/machine/empire/merge/timing mini-game listed as pending above. |

## 3. Remaining Unity backlog after Wave 4 (in priority order)
1. **Local device validation** (physical Android launch, fps/thermal/battery, audio startup, Build-mode replay fps).
2. **Tumble worlds 3-6** in `config/g0/tumble-config.v2.json` + themed `GreyboxWorldBuilder` worlds + Rocco outfits (art bible D17), or unify Tumble progress with the 60 Build levels.
3. **Authored art**: replace primitive landmark/Rocco/stone models with low-poly meshes, rig, textures, fur cards, animation sets; adopt the 2.0 token palette exactly.
4. **Season adventure, Machine/Empire permanent upgrades, merge side game, PERFECT timing mini-game, local notifications, Build speed modes (normal/fast/instant), crown shop/season pass/weekly goals mirrored from the 2.0 build loop** (remaining gameplay features from the md set).
5. **Analytics/consent pipeline, crash reporting, localization/RTL, screen-reader/gamepad accessibility**.
6. **Store**: real IAP + Phase C backend, privacy policy/terms/IARC, signed AAB, store assets, human playtest.

## 4. What is needed from you to reach a true 10/10 production result
- **Art**: an art pack or artist for authored 3D meshes/textures (Rocco rig + 5 outfits, 6 world kits, 13 line stones + 10 build stones, UI icon set) and license/ownership confirmation. Procedural primitives have hit their ceiling.
- **Audio**: final music/SFX/animation assets (or budget for a composer/sound designer), and a licence for your chosen audio middleware if any.
- **Unity/licences**: Unity Pro seat (remove splash, team services), any paid Asset Store packages you want (e.g., DOTween, TextMeshPro font assets, Addressables cloud), and a paid font licence with Hebrew/Arabic/CJK coverage.
- **Devices & accounts**: 1 low-end Android + 1 flagship Android (+ iPhone/Mac for iOS), Google Play Console + Apple Developer accounts, a staging backend host + domain for Phase C, and store/legal contacts for privacy policy, terms, IARC rating and trademark clearance of "Tumble Kingdoms"/branding.
- **Decisions**: target soft-launch markets/languages, real-money catalogue approval (or ship as free demo with no IAP), and access to your real ad/billing accounts when we wire them.


## 5. Wave 5 status update (2026-12-27)

- Implemented from the remaining backlog: Tumble worlds 3-6 (Crystal Cavern, Sky Garden, Toy Factory, Moon Festival) in config v2 with themed palettes, themed procedural landmark builders and world lore; Rocco outfits explorer/pirate/miner/floralkit/builder/astro mapped per world + builder outfit in Build mode; Build replay SPEED x1/x2/INSTANT; STONE CODEX sheet for the ten build stones; `-shotWorld` / `-shotBuildCodex` screenshot args.
- Still pending from the backlog: authored art meshes/rigs/textures, exact 2.0 token swap, season adventure, Machine/Empire, merge side-game, PERFECT timing mini-game, local notifications, analytics/consent pipeline, localization/RTL, screen-reader/gamepad accessibility, device profiling, real IAP + Phase C backend + store compliance.
- Verification after Wave 5: core 29/29, EditMode 8/8, PlayMode 2/2, Node v2 7/7, compile 0 warnings/0 errors, project verify clean, Windows player smoke clean, Android ARM64 APK rebuilt, offline-check 11/11.
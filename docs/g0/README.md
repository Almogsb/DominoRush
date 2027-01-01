# G0 — Prove the loop and the business case

Date opened: 2026-12-24
Plan source of truth: `C:/Users/almog/.local/share/kilo/plans/1798103480328-domino-rush-unity6-aaa-plan.md` (**Domino Rush — Unity 6 Top-Chart Rebuild Plan**)
Product: **Domino Rush: Tumble Kingdoms** (working subtitle; trademark clearance pending)
Status: **G0 in progress - v2 vertical slice complete (Deliverable 0 + P0-P5): v2 economy with Chain Charge / raid target choice + revenge / world 2 / quests-streak-events-pass-league-guild-shop-ads; UGUI HUD + sheets; procedural audio + URP shaders; core 23/23, EditMode 8/8, PlayMode 1/1, compile check 0 warnings, Windows build smoke clean, Android ARM64 APK built; v2 simulation all bands PASS; remaining open items are physical-device measurements, human external playtest, legal/trademark and funding sign-off**
Gate: G0 (product plan §6)

### Release 1 rules - 2027-01-01

Active config: `config/g0/tumble-config.v3.json`. See `unity/README.md` and the release 1 addendum in `economy-model.md`.

### v2 vertical slice (P0-P5) - 2026-12-25

Plan source: `C:/Users/almog/.local/share/kilo/plans/1798105530645-domino-rush-unity-aaa-upgrade.md`. Config `config/g0/tumble-config.v2.json` (`g0-tumble-v2`; v1 frozen). Implemented: Deliverable 0 (`TumbleKingdoms.unity`, `GameLauncher.cs`, `Play Domino Rush.cmd`), P0 (Chain Charge, raid target choice + 12h 20% revenge, world 2, injected-clock regen/daily gift, checksummed `LocalSaveStore`, compressed timeline + 0.55s skip + camera shots), P1 (quests, 7-day streak, Tumble Rush/Vault Raid events, 30-tier pass, levels, league/guild previews, deterministic shop + simulated ads with caps/no interstitials, settings), P2 (runtime UGUI HUD, all sheets reachable, safe area, 96px+ targets, F3 perf overlay, DEV sheet), P3 (procedural `AudioDirector` with 76.8s music loop + Android haptics, URP ToonDiorama/Water/SkyGradient/AdditiveBeam shaders, SSAO removed), P4 (`tools/economy/tumble-sim-v2.mjs` + 7 tests + `scripts/g0-economy-simulation-v2.ps1` + `docs/g0/economy-simulation-report-v2.md`: 2,000x14d mix 68.82/15.31/10.31/5.56%, world 1 median 7.7 days, p90/median 1.79x, charged 19.6% with 69.3% big moments, raid flow 12.9%, gaps 2/8/2, reconcile 0, all bands PASS), P5 (`scripts/g0-unity-build.ps1 -Target Windows -Smoke` built 101,658,229 bytes and ran 10s with no exceptions; `scripts/g0-unity-verify.ps1 -EditorTests`: core 23/23, compile check 0/0, project verify clean, EditMode 8/8, PlayMode 1/1). Full report: `docs/g0/unity-v2-vertical-slice-report.md`. Still external: physical-device measurements, human playtest, trademark/legal/funding, final art/audio/localization, Phase C backend.

### Wave 2 (art, VFX, UI/UX, achievements, R&D review) - 2026-12-25

- World art: articulated Rocco, 6 distinct 4-tier landmarks for Sunny Valley and 6 for Candy Harbor, theme swap, props, animated spinners, closer camera; VFX layer with dust/rings/sparkles/floating text/fireworks and fixed quit-time NRE; UI/UX wave 2 (icon rail, glows, chip pops, XP bar, Rocco coaching, card-grid album, sectioned settings, live theme/text rebuild, 10 Hz HUD text refresh, screenshot CLI); 20 achievements + Awards sheet; core **24/24**, EditMode 8/8, PlayMode 1/1 (12 sheets), Windows screenshots clean. Reports: `docs/g0/rnd-review-2026-12-25.md` (vertical slice 6.7/10; R&D department scores and backlog), `docs/g0/store-readiness-review.md` (store listing kit, data safety, policy risks, top-10 blockers), `docs/g0/ui-ux-design-system.md`. Still external: real IAP/Phase C backend, localization/RTL, screen-reader semantics, device profiling, store assets/privacy policy, human playtest.

### Wave 3 (vibrant Coin-Master-style redesign) - 2026-12-25

- Saturated sunny world (rainbow, blossom trees, mushrooms, flowers, butterflies, floating balloons, smoke, drifting clouds, colored stepping tiles, foam ring, warm toon lighting) + face-to-camera bigger Rocco; complete candy-colored UGUI restyle (gold-framed glossy green PUSH, indigo top bar, cream/gold chips, color-coded rail, framed modals/target tag chips, all 13 sheets restyled, fixed settings stepper). Evidence: compile 0/0, core 24/24, EditMode 8/8, PlayMode 1/1, Windows smoke clean, fresh screenshots clean, Android APK 29,954,878 bytes. Details in `docs/g0/unity-v2-vertical-slice-report.md` section 6.

### Wave 4 (Domino Rush 2.0 Build & Topple in Unity) - 2026-12-27

- Audited all 151 markdown files -> `docs/g0/unity-md-requirements-matrix.md`; ported the server BuildSolver to pure C# (`Assets/Features/Build`) with 13/13 golden replay parity; shipped 60 levels (6 worlds) and a full Unity Build mode (level select, 3D stage, ten stone models, slot placement, AUTO planner, committed events replay, results/stars, saved progress, screenshot CLI). Evidence: core **29/29**, EditMode 8/8, PlayMode **2/2**, compile 0/0, Windows smoke clean, Android APK 30,061,248 bytes; details in `unity-v2-vertical-slice-report.md` section 7. Remaining md-driven backlog listed in the matrix (Tumble worlds 3-6 + outfits, season adventure, Machine/Empire, merge side-game, timing mini-game, notifications, authored art, localization, analytics, Phase C, store compliance).

### Wave 5 (six Tumble worlds, Rocco outfits, Build speed modes, Stone Codex) - 2026-12-27

- Tumble config v2 extended to all six art-bible worlds with themed ground/water palettes and themed landmark builders; six Rocco outfits mapped per world and builder outfit in Build mode; Build SPEED x1/x2/INSTANT; STONE CODEX sheet; screenshot CLI `-shotWorld` / `-shotBuildCodex`. Evidence: core 29/29, EditMode 8/8, PlayMode 2/2, Node v2 7/7, Windows smoke clean, Android APK rebuilt; details in `unity-v2-vertical-slice-report.md` section 8.

## 1. Sign-off recorded

On 2026-12-24 the product owner approved the plan's recommended defaults for the G0 clarifying questions and authorized starting G0:

| Decision | Status | Note |
|---|---|---|
| **KD-01** Core product is Tumble + Kingdom + Raid + Album/Guild/League; build/topple demoted to optional post-launch event | **Approved** | Product-owner approval via interactive G0 sign-off, 2026-12-24 |
| **KD-04** Real-player-first social; labeled Sparring only for empty pools; no fabricated social proof; guilds/trading by soft launch | **Approved** | Same sign-off |
| **KD-05** Deterministic paid bundles, passes, cosmetics, opt-in rewarded ads; no paid random pulls, no forced interstitials, no pay-to-win raid dominance | **Approved** | Same sign-off |
| **KD-09** Two or three mixed soft-launch markets, then separate global-readiness gate; no global launch before G3 | **Approved** | Same sign-off |
| KD-02 Domino Rush + Rocco branding; "Tumble Kingdoms" subtitle | Approved with plan default | Trademark/trade-dress clearance remains a G0→G1 action |
| KD-03 One-tap, three-lane, fixed-cost Tumble; server-committed outcomes | Approved with plan default | Reflected in config and simulator |
| KD-06 Unity 6 LTS + URP + UGUI/TMP + Addressables + audio middleware; client is presentation/input only | Approved with plan default | Unity 6000.3.31f1 + Android modules installed; project created at `unity/DominoRushTumble` with URP + code-first greybox prototype, licensed, imported, tested and built; Addressables/Localization/FMOD deferred to G1 |
| KD-07 Evolve existing .NET server into modular monolith with PostgreSQL, Redis, queue, ledger | Approved with plan default | See `backend-gap-assessment.md` |
| KD-08 Six worlds / 36 landmarks / 63 cards global target, two-world buffer | Approved with plan default | G0 simulator models world one only |
| KD-10 Privacy-first analytics, consent, event contract, feature flags, server-trusted purchases | Approved with plan default | See `kpi-tree.md` and `legal-privacy-risk-memo.md` |
| KD-11 Final-art vertical slice, 60/30 fps, accessibility, 10-12 launch languages | Approved with plan default | See `unity6-device-spike.md` and `legal-privacy-risk-memo.md` |
| KD-12 Existing web line and build/topple lab stay as internal tools/marketing demos | Approved with plan default | No change made to existing lab |

All other §11 clarifying questions are accepted at the recommended defaults: studio funding staged through gates with a 10-14 person G1 core and 40-55 live team path; "top-chart" defined as top 100 grossing in two named Tier-1 markets plus one or two Tier-2 markets with the §8 KPI targets; Android + iOS launch, web frozen as lab with optional pilot-account linking; 13+/Teen audience; .NET retained as authority with managed commodity services; named LiveOps lead before G2 and on-call/support/moderation before real money; no fixed global date before G3.

## 2. G0 deliverables

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| G0-1 | Greybox Unity prototype of Tumble + kingdom upgrade + Raid/Wreck | **Implemented + verified in Unity Editor (EditMode 8/8, PlayMode 1/1), Windows player run and Android debug APK; browser proxy verified; human external playtest pending** | `unity/DominoRushTumble` (Unity 6000.3.31f1), `unity/README.md`, `docs/g0/unity-implementation-verification.md`; browser proxy `prototype/tumble-greybox/` + `docs/g0/greybox-web-proxy-report.md` (73/73 smoke, 6/6 core tests, axe clean); brief/playtest protocol: `docs/g0/unity-greybox-prototype.md` |
| G0-2 | Lane/reward simulator | **Done** | `tools/economy/tumble-sim.mjs`, tests `tools/economy/tumble-sim.test.mjs` (9 passing), wrapper `scripts/g0-economy-simulation.ps1`, report `docs/g0/economy-simulation-report.md` |
| G0-3 | 3-lane economy model | **Done** | `config/g0/tumble-config.v1.json` (`g0-tumble-v1`), `docs/g0/economy-model.md`, generated report |
| G0-4 | Competitor teardown and positioning | **Done** | `docs/g0/competitor-teardown.md` |
| G0-5 | KPI tree | **Done** | `docs/g0/kpi-tree.md` |
| G0-6 | Unity 6 device/performance spike | **Editor unblocked and builds/tests green; mobile device measurements pending on missing hardware** | Plan/budgets: `docs/g0/unity6-device-spike.md`; Editor tests/builds/APK evidence: `docs/g0/unity-implementation-verification.md`; device report pending |
| G0-7 | Backend gap assessment | **Done** | `docs/g0/backend-gap-assessment.md` |
| G0-8 | Legal/privacy risk memo | **Done** (internal planning memo; not legal advice) | `docs/g0/legal-privacy-risk-memo.md`; counsel review tasks listed |
| G0-9 | Funding and staffing envelope | **Done** (planning ranges; funding approval pending) | `docs/g0/funding-staffing-envelope.md` |
| G0-10 | Soft-launch market recommendation | **Done** | `docs/g0/soft-launch-market-recommendation.md` (recommends Canada + Philippines + Mexico) |

## 3. G0 exit gate status

Product plan §6 requires: owner signs KD-01, KD-04, KD-05 and KD-09; external testers can explain the loop unprompted and want another session; device targets are reachable; no legal blocker; vertical slice is funded.

| Exit criterion | Status | Evidence / remaining work |
|---|---|---|
| Owner signs KD-01, KD-04, KD-05, KD-09 | **Met** | §1 above, 2026-12-24 |
| External testers explain the loop and want another session | **Open — playable proxy + Unity Windows build ready** | Run `node tools\greybox\serve.mjs` or `C:\UnityWork\Builds\Windows\DominoRushTumble.exe` and the 6-10 tester protocol in `unity-greybox-prototype.md`; automated smoke 73/73, core tests 6/6, axe clean and Unity PlayMode 1/1 pass. Human tester sessions and `greybox-playtest-report.md` still required |
| Device targets reachable | **Open / blocked on hardware** | Editor licensed and Android debug APK built; measurements require a flagship + 4 GB Android device or device farm (`adb devices` empty). Plan in `unity6-device-spike.md`; Editor/build evidence in `unity-implementation-verification.md` |
| No legal blocker | **Open (preliminary memo only)** | Memo finds no design-level blocker if no-wager/no-paid-random/no-chat-before-moderation defaults hold; trademark search and counsel memos still needed before G1 art lock |
| Vertical slice funded | **Open** | Envelope and staged tranches ready in `funding-staffing-envelope.md`; product-owner funding decision requested |

**Verdict: G0 not yet passed.** The business/design/technical evidence is ready, the economy simulator is executable and green, and the Unity greybox prototype is implemented and verified at the logic/compile level; G0 passes only after the Unity Editor can launch (license), the device spike captures real measurements, and the external playtest is completed, or the product owner explicitly accepts a narrower G0 definition with those items tracked as G1 blockers.

## 4. Economy simulator evidence

Run locally:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\g0-economy-simulation.ps1
```

Baseline result (2,000 players × 14 days, seed 20261224):

- 9 tests pass; 15/15 acceptance checks pass.
- Coin mix: tumble 74.76%, raid 14.19%, quests/events 7.52%, gifts/ads 3.53% (all inside configured bands).
- Reconciliation delta 0; no negative wallet; shields capped at 2; raid steal capped at 1,000.
- FTUE: 100% first landmark upgrade within two pushes (median push 1); first raid push 3; first shield push 5; first relic push 4.
- Max pushes without visible progress: 2 (limit 3); max pushes between big moments: 10 (limit 10).
- Sunny Valley completion: 96.1% of players; median day 10.7 (limit 14).

Determinism: same seed produces identical metrics; the simulator uses a 32-bit integer PRNG and has no wall-clock, network or filesystem dependency beyond reading the config and writing the optional report.

## 4b. Unity greybox prototype evidence

Toolchain installed on 2026-12-24: Unity Hub 4.0.4, Unity CLI 1.4.0, Unity Editor **6000.3.31f1** (Unity 6.3 LTS) at `D:\Unity\Hub\Editor\6000.3.31f1` with Android Build Support, OpenJDK 17.0.21.1+2, NDK r27c, CMake 3.22.1, Android SDK platforms 34/35/36/37, build-tools 36.0.0, platform-tools 37.0.1. Project: `unity/DominoRushTumble` (URP 3D template, portrait 540×960, package id `com.dominorush.tumblekingdoms`), pinned in `ProjectSettings/ProjectVersion.txt`.

Run the license-free verification:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\g0-unity-verify.ps1
```

Results:
- **Core logic tests: 11/11 pass** (`unity/tests/DominoRushTumble.CoreTests` links the actual pure C# sources under `Assets/Core` and `Assets/Features`). Headless economy parity: 300 players × 14 days → 96.0% world completion, median day 10.9, max meaningful gap 2, max big-moment gap 10, max visible gap 2, first raid/shield/relic max push 3/5/4, zero reconciliation delta.
- **Unity compile check: 0 warnings, 0 errors** — every Unity presentation script compiles against the real Unity 6000.3.31f1 `UnityEngine` reference assemblies.
- **Unity project structure verify: no errors** — all assets/folders have committed `.meta` files; `scripts/scan-urls.ps1` 0 violations after removing template registry/telemetry metadata.

The prototype is code-first (`GreyboxGame` builds the scene at runtime on `SampleScene.unity`), so no Editor-generated prefabs/scenes are needed. Implemented: three-lane Tumble with ordered committed timelines, scripted 5-push FTUE, kingdom upgrades/repair, Sparring Raid/Wreck/shields, relic album, procedural audio, camera push-in, reduced-motion/high-contrast/audio settings, single-modal HUD and dev overlay. Details and file map: `unity/README.md` and `docs/g0/unity-implementation-verification.md`.

**Editor unblocked (update):** the account owner signed in and activated Unity Personal. `Input System 1.12.0` failed under 6000.3 and was upgraded to **1.20.2**; after that the project compiled. Real Editor results: **EditMode 8/8**, **PlayMode 1/1**, Windows standalone player built and run with no log exceptions after fixing an IMGUI style-init bug (`GUI.skin` must be read inside `OnGUI`), and Android debug APK built at `C:\UnityWork\Builds\DominoRushTumble.apk` (`com.dominorush.tumblekingdoms` 0.1.0, targetSdk 36, armeabi-v7a Mono, debug-signed ~30.8 MB, `aapt2`/`apksigner` verified). **Still pending:** no Android/iOS device or device farm is attached (`adb devices` empty), so mobile performance/thermal numbers and on-device launch are unmeasured; iOS needs macOS/signing; human external playtest is still to run. Full evidence: `unity-implementation-verification.md` §4b.

## 4c. Browser greybox proxy (playtest-ready now)

Because the Unity Editor cannot launch without a license, a runnable browser proxy of the same loop exists at `prototype/tumble-greybox/` using the vendored Three.js r160 and the existing Playwright-core/Edge dev toolchain (no external requests, no new dependency):

```powershell
node tools\greybox\serve.mjs                    # local 127.0.0.1 static server, prints the address
node --test tools\greybox\core.test.mjs         # 6/6 pass
node tools\greybox\playtest-smoke.mjs           # 73/73 checks pass in mobile Edge (390x844 and 320x568)
node tools\greybox\a11y-smoke.mjs               # axe WCAG A/AA: 0 serious/critical across 5 UI states
```

It mirrors the `g0-tumble-v1` config, scripted FTUE, pity, caps, Sparring Raid/Wreck, kingdom upgrade/repair, relic album, settings (reduced motion, high contrast, haptics flag, audio), single-modal HUD, keyboard lane selection, DEV overlay and synthesized audio. Visual review screenshots (390×844 normal/Raid/high-contrast/Dev and 320×568) were captured in the OS temp folder and drove layout fixes (side buttons moved to a bottom row, only the best affordable landmark shows the gold chip, rival plots brought into the foreground, modal/close sizing, 44px+ targets). Full evidence: `docs/g0/greybox-web-proxy-report.md`.

Human external playtest can proceed now with the proxy per `docs/g0/unity-greybox-prototype.md`; the Unity runtime/device measurements still need the license and devices.

## 5. What was not changed

- No existing server module or web lab code was modified for G0. The simulator is a standalone Node tool under `tools/economy`; the versioned G0 config lives under `config/g0/`; the Unity greybox is a new project under `unity/DominoRushTumble`.
- No new runtime dependency was added to the shipped web/server product; Node.js is already used by `tools/web`, and the Unity project uses Unity template packages.
- No config version in `config/game-config.*.json` was changed.
- No secrets, player data, external URLs or downloaded art/audio assets were added; the Unity template's registry and disabled Unity-services URLs were sanitized to keep the URL scan green.

## 6. Next actions (ordered)

1. **Run the external playtest now** (6-10 testers, 13+, 10-15 minutes) on the browser proxy (`node tools\greybox\serve.mjs`) or the Windows Unity build (`C:\UnityWork\Builds\Windows\DominoRushTumble.exe`); use the protocol in `unity-greybox-prototype.md`, write `docs/g0/greybox-playtest-report.md`, decide iterate vs pass.
2. **Attach devices and run the mobile spike:** obtain one flagship and one 4 GB Android device or device-farm access, install `C:\UnityWork\Builds\DominoRushTumble.apk` (or a new build), run the protocol in `unity6-device-spike.md`, write `docs/g0/unity6-device-spike-report.md`.
3. **Harden Unity build for G1:** switch Android to IL2CPP + ARM64 release signing, add Addressables/Localization/FMOD, run the external playtest findings back into camera/HUD/feel polish.
4. **Legal/trademark pre-checks:** trademark search for product names/logo, asset ownership audit, counsel review of Tumble presentation and FTUE marketing; record memos.
5. **Funding decision:** approve Tranche 0/1 per `funding-staffing-envelope.md`; write the G1/G3 stop rules into the funding charter; name producer/GM and LiveOps lead.
6. **If moving to G1:** promote `config/g0/tumble-config.v1.json` to the server's versioned config after tuning; implement the Tumble + ledger + Kingdom modules per `backend-gap-assessment.md §9`; lock the G1 art and audio direction.

## 7. Document map

| File | Purpose |
|---|---|
| `README.md` | This G0 charter, sign-off, deliverables, gate status |
| `competitor-teardown.md` | Category analysis, comparative matrix, positioning, UA angles, anti-patterns |
| `kpi-tree.md` | North Star WEB, KPI tree, gate targets, event contract, experiment rules, dashboards |
| `economy-model.md` | Three-lane economy, progression, raids/wrecks/shields, album, simulated results, tuning levers |
| `economy-simulation-report.md` | Generated simulator output (do not hand-edit the block between markers) |
| `backend-gap-assessment.md` | Reuse inventory, module gaps, target architecture, data model, API contract, sequencing |
| `legal-privacy-risk-memo.md` | Risk register, gambling/loot-box position, platform/privacy/UGC/IP action plan |
| `funding-staffing-envelope.md` | Stage-gated funding tranches, team envelope, budgets, hiring sequence, cost levers |
| `soft-launch-market-recommendation.md` | Canada + Philippines + Mexico rationale, sample sizes, operating plan, gate rules |
| `unity6-device-spike.md` | Spike plan + status: pinned 6000.3.31f1, scenes, device matrix, budgets, protocol, unblock checklist |
| `unity-greybox-prototype.md` | Prototype brief + status: scope, camera/input feel, mock timeline contract, playtest protocol |
| `unity-implementation-verification.md` | Evidence: installed toolchain, project pin, implemented modules, 11/11 headless core tests + Editor EditMode 8/8 + PlayMode 1/1, Windows player run, Android APK, honest unverified gaps |
| `greybox-web-proxy-report.md` | Runnable browser proxy evidence: 68/68 mobile Edge smoke, 6/6 core tests, parity numbers, visual fixes, limits |
| `../../unity/README.md` | Unity project quick start, layout, verification and Editor/license next steps |
| `../../prototype/tumble-greybox/README.md` | Browser greybox proxy: run instructions, features, verification, limits |

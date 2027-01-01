# Domino Rush Tumble — Unity 6 LTS (Tumble Kingdoms)

## Robot players

- **On the real screen:** `DominoRushTumble.exe -force-device-index 1 -robot <new folder> [-robotSeed 1] [-robotSkill 0..1] [-robotSeconds 120]` presses only buttons a finger could reach, catches the beats as well as its skill allows, and writes `robot.txt` and pictures. Exit code 1 means it found a problem. It is silent and keeps its own save in that folder.
- **On the rules:** `dotnet run -c Release -- --robot` in `unity/tests/DominoRushTumble.CoreTests` plays six kinds of players for 90 days and tries every full board of every puzzle. It prints facts for balancing and takes about 30 seconds.

## Open the game

Four ways to play, fastest first:

1. **Double-click `Play Domino Rush.cmd`** in the repository root. It launches `Builds\Windows\DominoRushTumble.exe` if present, then `C:\UnityWork\Builds\Windows\DominoRushTumble.exe`, then the Unity Editor on `unity\DominoRushTumble` (or the main scene as a last resort).
2. **Unity Editor:** open `Assets/Scenes/TumbleKingdoms.unity` in **Unity 6000.3.31f1** and press **Play**, or use the menu **Domino Rush → Play Tumble Kingdoms**.
3. **Windows build:** **Domino Rush → Build Windows Player** writes `Builds/Windows/DominoRushTumble.exe`; **Domino Rush → Build Android ARM64** writes `Builds/Android/DominoRushTumble-arm64.apk`.
4. **Browser proxy fallback:** `node tools\greybox\serve.mjs` serves the G0 Three.js proxy at `prototype/tumble-greybox`.

The main scene (`Assets/Scenes/TumbleKingdoms.unity`) contains a camera, a directional light and a `GameRoot` marker; `GreyboxGame` still runtime-bootstraps the world, so no scene wiring is required. `SampleScene.unity` remains as a fallback and the config loads from `Resources/tumble-config.v2.json` (kept byte-identical to `config/g0/tumble-config.v2.json` by tests).

Pinned editor: **Unity 6000.3.31f1** (Unity 6.3 LTS, changeset `52445af23368`), x86_64, URP 3D template (`com.unity.template.3d-cross-platform-17.0.14`), portrait 540x960 default, Android build support installed (SDK/NDK/OpenJDK/CMake).
Project path: `unity/DominoRushTumble` (this folder). Product plan ֲ§4.1ג€“4.2 layout: `Assets/Core` shared services and `Assets/Features` vertical modules, each with its own `.asmdef`.
Status: **licensed (Unity Personal), imported and compiled in the real Editor; EditMode 8/8, PlayMode 1/1, Windows standalone player run and screenshot-reviewed, Android APKs built (ARM64 IL2CPP primary, x86_64 IL2CPP for emulator, ARMv7 Mono debug), Android Studio installed and emulator launch attempted**. The emulator cannot initialize Unity graphics (only GLES 2.0) so a physical device or an admin-enabled WHPX/AEHD emulator is still required for mobile measurements; human external playtest is still pending. See `docs/g0/unity-implementation-verification.md` for full evidence.

## What is implemented in G0

This is the runnable greybox prototype from `docs/g0/unity-greybox-prototype.md`, built code-first so it needs no hand-authored scene assets:

- **Runtime bootstrap:** `Assets/Core/Boot/GreyboxGame.cs` uses `[RuntimeInitializeOnLoadMethod]` to build the whole greybox scene at runtime from `SampleScene.unity` (or any loaded scene), loads `Resources/tumble-config.v5.json`, and creates camera, lights, island, 48-stone domino course, six landmarks, Rocco stand-in, three Sparring rival plots, coin pool and HUD.
- **Tumble:** three lanes (Fortune / Relics / Guard), one-tap Push, server-style committed result + ordered timeline (`TumbleResult`, `TumbleTimelineBuilder`, `TumbleOutcomeResolver`), scripted five-push FTUE, pity (meaningful ג‰₪3 pushes, big moment ג‰₪10, early raid/shield), capped raids, labeled Sparring rivals, shields, relic cards, chain bonanza.
- **Kingdom:** Sunny Valley, six landmarks ֳ— four steps, ruin ג†’ repaired ג†’ grand visual states via primitive stacks plus shape emblem and state text, one-tap upgrade cost chips anchored to each landmark, damage and discounted repair, world completion banner.
- **Raid/Wreck:** labeled **Sparring** rivals only, capped 15% / 1,000-coin vault steal (never a wallet), vault stack, rival shields, wreck breaks a shield first else damages a landmark, Raid/Wreck action cards after a Tumble result.
- **Collection:** first relic album set (nine cards), duplicates to Relic Dust, guaranteed missing-card craft at 240 dust, album panel.
- **Presentation:** camera push-in on Push and return home, sequential domino topple with rising pitch ladder, pooled coin burst, card flip, procedural audio clips (no audio assets needed), Rocco stand-in idle/hop, reduced-motion path (no shake/slow-motion, ordered timeline preserved).
- **HUD:** coins/pushes/shields/relics chips, side buttons Raid / Album / Events / Settings (four max), one modal at a time, no shop before the first reward, no interstitials, value-moment invite teaser after first session, Settings with Reduced Motion, High Contrast, Haptics flag, Audio and Reset, DEV overlay with seed/config/outcome/timeline/FTUE timings/faucet reconciliation and dev actions (Incoming Wreck, Daily Cycle, Reset).
- **FTUE instrumentation:** `FtueTimeline` records first push / first upgrade / first raid / first relic timings, shown in the DEV overlay and logged in the summary.

## Layout

| Path | Contents |
|

## Release 1 rules (config v4, 2027-01-01)

- The game loads `tumble-config.v5.json`. v1 to v3 in `config/g0` are frozen history.
- Rivals have their own vault, income, shield chance and strike difficulty. While the player is away they may damage a landmark; a shield stops one attack and pays coins.
- Gems are earned in play (quests, puzzles, landmarks, levels, streak, pass) and buy only fixed items. There is no money, no ads and no guild (`guild.enabled` is false).
- A new puzzle star pays coins and gems. HINT puts one stone of a three-star board in place: the first is free, each further one costs a star, down to one.
- The puzzles are in `config/g0/build-levels.v2.json` with a byte-identical copy in `Assets/Resources/build-levels.json`. `dotnet run -c Release -- --puzzles` in `unity/tests/DominoRushTumble.CoreTests` writes both from the 60 levels in `config/build/levels` (shared with the server, never changed). It tries every board of every puzzle, replaces copies and puzzles that cannot be lost, and sets goals and order by what the boards score.
- A combo raises the coins of its push. From world 2 on landmarks also take shields and relic dust (`materials` in the config).
- The camera looks over the kingdom between pushes, runs beside the stones during a push and rises for the finale.
- Every world has its own scenery, sky, light and water (`GreyboxWorldBuilder.BuildScenery`, `GreyboxGame.ApplyAtmosphere`).

## v2 vertical slice (P0-P5)

Implemented in 2026-12-25 from the Unity upgrade plan (see `docs/g0/unity-v2-vertical-slice-report.md`):

- Config `Resources/tumble-config.v2.json` (byte-identical to `config/g0/tumble-config.v2.json`): Chain Charge every 5 pushes with per-lane charged tables, raid target choice (3 labeled Sparring rivals) + 12h 20% Revenge, world 2 Candy Harbor, quests/streak/events/pass/levels/league/guild/shop/ads.
- Runtime UGUI HUD in `Assets/Core/Boot/UI/` (charge meter, push timer, next-goal pill, lane cards, PUSH/SKIP, world-anchored landmark buttons, side rail with Raid/Album/Quests/Events/Pass/Shop/Guild/League/How/Settings, 3-target picker, FTUE bubbles, invite + Starter Pack value-modals, sheets, DEV sheet, F3 perf overlay). Keyboard: 1/2/3 lane, Space push, Esc close, F3 perf.
- Saves to `Application.persistentDataPath/DominoRush/profile.json` (versioned + checksummed, atomic write, corrupt file quarantined with a fresh-profile warning). A save that cannot be read or comes from a newer version stays in place and is never overwritten; that session is not saved. PlayMode tests use a temporary save folder.
- Procedural audio `AudioDirector` (no binary assets: SFX/UI pools, ambient, 76.8s music loop, Android haptics) and first-party URP shaders `ToonDiorama`, `Water`, `SkyGradient`, `AdditiveBeam`.
- Scripts: `scripts\g0-unity-verify.ps1 [-EditorTests]`, `scripts\g0-unity-build.ps1 [-Target Windows|Android|All] [-Smoke]`, `scripts\g0-economy-simulation-v2.ps1`.
- Tests: core 23/23, EditMode 8/8, PlayMode 1/1, compile check 0 warnings/0 errors, Windows player smoke (10s, no exceptions), Android ARM64 APK built (29,815,690 bytes); v2 simulation all acceptance bands PASS.

External gates still open: physical-device performance/thermal measurements, human external playtest, legal/trademark/funding sign-off, final art/audio/localization, Phase C backend.

## Wave 2 (art, VFX, UI/UX, achievements)

- Procedural world art: articulated Rocco, six 4-tier landmarks per world (Sunny Valley + Candy Harbor), theme swap, trees/clouds/sky islands/lollipops, spinning windmill/wheel/carousel, animated Rocco idle, FOV 55 closer camera.
- VFX: pooled dust, impact rings, sparkles, flash, floating reward text, card aura, shield ripple, upgrade bursts and fireworks with reduced-motion + skip cleanup.
- UI/UX: icon rail (11 tiles), glossy PUSH with FTUE/charged glow, chip value pops, XP bar, Rocco coaching + tips, card-grid album (18 named cards), sectioned settings, live High-Contrast/Text-Size rebuild, Awards sheet (20 achievements), screenshot CLI args `-shotPath <file> [-shotSheet <sheet>] [-shotPush] [-shotDelay <sec>]`.
- QA docs: `docs/g0/rnd-review-2026-12-25.md`, `docs/g0/store-readiness-review.md`, `docs/g0/ui-ux-design-system.md`.
- Tests: core 24/24, EditMode 8/8, PlayMode 1/1, compile check 0 warnings/0 errors, Windows player screenshots with clean logs, Windows smoke 10s clean, Android ARM64 APK rebuilt (29,929,534 bytes).

---|---|
| `Assets/Core/Config` | `TumbleConfig` serializable DTOs + `TumbleConfigValidator` (pure C#, no engine refs) |
| `Assets/Core/State` | `PrototypeSession` ג€” the deterministic mock-server commit loop (pure C#) |
| `Assets/Core/Accessibility` | reduced motion / high contrast / haptics / audio flags |
| `Assets/Core/Analytics` | `FtueTimeline` |
| `Assets/Core/Audio` | `AudioDirector` procedural clips + pooled sources (Unity) |
| `Assets/Core/Boot` | `GreyboxGame`, `GreyboxHud`, `GreyboxWorldBuilder`, `TumblePresentationDirector`, `CameraRig`, `TumbleConfigLoader` (Unity) |
| `Assets/Features/Tumble` | seeded RNG, outcomes, resolver, timeline builder, result models (pure C#) |
| `Assets/Features/Kingdom` | landmark state, upgrades, damage/repair (pure C#) |
| `Assets/Features/Raid` | Sparring rivals, vault steal, shields, wrecks (pure C#) |
| `Assets/Features/Album` | cards, duplicates, dust, crafting (pure C#) |
| `Assets/Features/Progression` | quests, streak, events, pass, league, achievements (pure C#) |
| `Assets/Features/Guild`, `Assets/Features/Shop` | guild sample (switched off in config v3); shop items and gem spend cap (pure C#) |
| `Assets/Features/Build` | Build & Topple levels, solver and campaign (pure C#) |
| `Assets/Resources/tumble-config.v5.json` | runtime copy of `config/g0/tumble-config.v5.json`, the only config the game loads (must stay byte-identical; a test enforces it) |
| `Assets/StreamingAssets/tumble-config.v5.json` | same config, not loaded at runtime; also test-locked |
| `Assets/Scenes/SampleScene.unity` | URP template scene; code bootstrap builds the greybox on load |
| `Assets/Tests/EditMode` | NUnit EditMode tests (`DominoRush.Tests.EditMode`, 8 tests): JsonUtility config load, repo/Resources parity, FTUE, determinism, Raid/Wreck/Sparring, timeline ordering, accessibility, 80-player ֳ— 14-day economy |
| `Assets/Tests/PlayMode` | PlayMode test (`DominoRush.Tests.PlayMode`, 1 test): real runtime bootstrap, world/camera/HUD creation, scripted 5-push FTUE, upgrade, Raid prompt, shield, ledger reconcile, incoming wreck, reset |
| `Assets/Editor/G0Build.cs` | Editor build entry points: `BuildAndroidArm64` (default project setting now ARM64 + IL2CPP), `BuildAndroidEmulatorX64` (x86_64 + IL2CPP for emulator) |

Each module has one `.asmdef`; pure logic assemblies set `noEngineReferences: true`, only `Core.Audio` and `Core.Boot` reference `UnityEngine`. `Core.State` uses every feature module except `Build`, which `Core.Boot` drives directly.

## Verification without a Unity license (kept as a fast pre-check)

```powershell
powershell -ExecutionPolicy Bypass -File scripts\g0-unity-verify.ps1
```

Runs three checks:

1. **Core logic tests** ג€” `unity/tests/DominoRushTumble.CoreTests` links the actual pure C# files from `Assets/Core` and `Assets/Features` and runs 11 tests (config validity + Unity copy identity, invalid config, FTUE script, determinism, lane bias, timeline invariants, kingdom, raid/wreck, album, a 300-player ֳ— 14-day headless economy with pity/caps/reconciliation/world completion, accessibility + FTUE tracker). Result: 11/11 pass; economy parity with the Node simulator: ~96% world completion, median ~10.9 days, max meaningful gap 2, max big-moment gap 10, max visible gap 2, first raid/shield/relic max push 3/5/4, zero reconciliation delta.
2. **Unity presentation compile check** ג€” `unity/tests/DominoRushTumble.UnityCompileCheck` compiles every Unity script (`Core/Audio`, `Core/Boot`) plus all pure logic against the installed Unity `6000.3.31f1` `UnityEngine` reference assemblies (`CoreModule`, `IMGUIModule`, `AudioModule`, `PhysicsModule`, `JSONSerializeModule`, `TextRenderingModule`). Result: 0 warnings, 0 errors.
3. **Project structure verify** ג€” `unity projects verify unity\DominoRushTumble` via the Unity CLI (does not launch the Editor). Result: no errors; every asset/folder has a committed `.meta`, asmdef references are consistent.

## Real Editor verification (license active)

`unity auth status`: signed in; `unity license status`: `Unity Personal ג€” Assigned`. The project imported and compiled with Unity 6000.3.31f1. The template's Input System 1.12.0 failed to compile under 6000.3 (`BuildTarget.ReservedCFE` missing) and was upgraded to **1.20.2** in `Packages/manifest.json`; no other package issues occurred.

```powershell
# EditMode tests: 8/8 pass
unity test unity\DominoRushTumble --mode EditMode --output $env:TEMP\kilo\editmode.xml

# PlayMode test: 1/1 passes (real runtime bootstrap, FTUE, upgrade, Raid, shield, wreck, reset)
unity test unity\DominoRushTumble --mode PlayMode --output $env:TEMP\kilo\playmode.xml

# Windows standalone build (artifact outside the repo)
unity build unity\DominoRushTumble --target StandaloneWindows64 --output C:\UnityWork\Builds\Windows\DominoRushTumble.exe --allow-dirty-build

# Android debug APK via the generated build profile
unity build unity\DominoRushTumble --profile "Assets\Settings\Build Profiles\Android.asset" --output C:\UnityWork\Builds\DominoRushTumble.apk --android-debug-key --allow-dirty-build
```

Results:
- **EditMode 8/8**, **PlayMode 1/1**.
- **Windows standalone:** built and run on this machine (GTX 1050, D3D12); player log has no exceptions after fixing a real runtime bug found by the first run (IMGUI styles were built in `Awake` before `GUI.skin` was valid ג€” styles are now built lazily inside `OnGUI`). Screenshot reviewed; Unity primitive scales were corrected for Unity's half-extent primitives (island, landmark base, sphere/cylinder emblems, coins, shield ring, vault stack) and Rocco/rival placement adjusted.
- **Android artifacts:**
  - `C:\UnityWork\Builds\DominoRushTumble-arm64.apk` (**primary**, 29,638,808 bytes): ARM64 + **IL2CPP**, package `com.dominorush.tumblekingdoms`, versionName `0.1.0` (versionCode 1), minSdk 25, targetSdk 36, native `lib/arm64-v8a/{libil2cpp,libunity,libmain,lib_burst_generated}.so`, debug-signed. Project settings now default to `AndroidTargetArchitectures: 2` (ARM64) and `scriptingBackend Android: 1` (IL2CPP).
  - `C:\UnityWork\Builds\DominoRushTumble-x86_64.apk` (30,814,412 bytes): x86_64 + IL2CPP for the local emulator (same package/version, `lib/x86_64/...`).
  - `C:\UnityWork\Builds\DominoRushTumble.apk` (30,772,190 bytes): earlier ARMv7 + Mono debug APK from the build profile.
  - All pass `aapt2 dump badging` and `apksigner verify` (Android Debug certificate `C=US, O=Android, CN=Android Debug`).
- The Editor also generated `.csproj`/`.sln`/`.vsconfig` and `Library/`; all are gitignored and excluded from the URL scan and dependency inventory. Generated `Packages/packages-lock.json` is treated like other dependency locks by the URL scan.

## Toolchain installed on this machine

- Unity Hub 4.0.4 (`winget install --id Unity.UnityHub --scope user`) and Unity CLI 1.4.0 (`winget install --id Unity.CLI --scope user`).
- Unity Editor **6000.3.31f1** at `D:\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe` with Android Build Support, OpenJDK 17.0.21.1+2, Android NDK r27c, CMake 3.22.1, Android SDK build-tools 36.0.0, platform-tools 37.0.1, platforms 34/35/36/37 and command-line tools 21.0 (installed with `unity install 6000.3.31f1 --yes --accept-eula --module android --child-modules`).
- **Android Studio 2026.2.3.7** installed (`winget install --id Google.AndroidStudio`), user SDK at `C:\Users\almog\AppData\Local\Android\Sdk`, modern cmdline-tools 13114758 added, emulator 37.3.10 installed, plus legacy emulator 27.2.9 at `Sdk\emulator-legacy` for HAXM-capable API 25 x86_64 AVDs.
- Resolved project packages: URP 17.0.1, **Input System 1.20.2** (upgraded from template 1.12.0), uGUI 2.0.0, Test Framework 1.4.2, Timeline 1.8.6, Visual Scripting 1.9.1, AI Navigation 2.0.0, Collab Proxy 2.2.0, Rider 3.0.27, Visual Studio 2.0.22. Addressables, Localization and FMOD/Wwise are added at G1.

## Android emulator attempt (honest result)

The Android Studio SDK was used to create AVDs and run the x86_64 APK:
- Legacy emulator 27.2.9 with HAXM booted an **Android 7.1.1 API 25 x86_64** AVD; `adb install` succeeded, `UnityPlayerActivity` launched, and logcat showed Unity 6000.3.31f1 IL2CPP x86_64 starting (`Device Model unknown Android SDK built for x86_64`, `OS Android 7.1.1 API 25`).
- Unity then stopped at the hardware warning and, after Continue, at **"Unable to initialize the Unity Engine Graphics API."** The emulator's graphics translator reports only **OpenGL ES 2.0** (`GLES: Android Emulator OpenGL ES Translator (NVIDIA GeForce GTX 1050/PCIe/SSE2), OpenGL ES 2.0`), while Unity 6 URP requires OpenGL ES 3.0+/Vulkan; Vulkan HAL is absent in this image.
- Modern emulator 37.3.10 can expose SwiftShader GLES 3.1, but refuses to start on this machine: HAXM is no longer supported and the non-admin user cannot remove the HAXM driver or enable WHPX/AEHD. Scenes are captured in `adb` screenshots (`%TEMP%\kilo\greybox-web\android-emulator*-small.png`).

So on-device launch is **not yet verified**; it needs a physical Android device (recommended for the spike anyway) or an admin-enabled WHPX/AEHD modern emulator. No frame-time, memory or thermal numbers are claimed.

## Remaining gap: mobile device measurements and human playtest

No physical Android/iOS device or cloud device farm is attached (`adb devices` shows only the emulator), and iOS builds require macOS/signing. So the G0 device/performance/thermal spike in `docs/g0/unity6-device-spike.md` still has no measured results and `docs/g0/unity6-device-spike-report.md` is not written. External playtest can run now on the browser proxy (`prototype/tumble-greybox/`) or the Windows standalone build (`C:\UnityWork\Builds\Windows\DominoRushTumble.exe`); the ARM64 APK is ready for a physical Android device.

## Known G0 limitations (by design)

- No real server, accounts, IAP, ads, live events, guilds, trading, leagues or final art/audio; outcomes are committed by the mock `PrototypeSession` inside the client.
- `JsonUtility` loads the config from `Resources`; the config DTO uses only fields/arrays (no dictionaries) to stay `JsonUtility`-compatible. The Resources/StreamingAssets copies are test-locked to `config/g0/tumble-config.v5.json`.
- Greybox UI strings use the legacy built-in font; final UI uses TextMeshPro with localization at G1.
- Haptics is a Settings flag only in G0; final haptics wiring lands with G1 polish.
- The Sparring rival plots exist in the world and in the Raid panel/prompt, but are mostly outside the startup camera frame in the current Windows window; the Raid panel and prompt carry the Sparring flow.
- `Library/` caches and build outputs are not committed; Windows and Android artifacts live under `C:\UnityWork\Builds\...`.
- No secrets, external URLs or downloaded art/audio assets are included; procedural audio and primitive geometry only.


## Wave 3 (vibrant Coin-Master-style redesign)

- World: saturated sunny palette (rainbow, blossom trees, mushrooms, flowers, butterflies, balloons, smoke, drifting clouds, colored stepping tiles, foam ring, warm toon lighting + brighter sky), Rocco enlarged and turned to face the camera with a yellow explorer hat and teal scarf.
- UI: new candy palette (plum/indigo/gold/green/orange/pink/teal), gold-framed glossy buttons with bold shadowed labels, indigo top bar + cream/gold chip pills, color-coded 11-tile rail with round count badges, cream lane cards with badge circles + gold selected glow, framed FTUE/invite/offer/target modals with tag chips, all 13 sheets restyled (album per-set gradient cards, quest progress bars, shop ribbons, green/coral settings toggles, side-by-side +/- steppers), rose circular close button.
- Evidence: compile 0 warnings/0 errors, core 24/24, EditMode 8/8, PlayMode 1/1, Windows smoke 10s clean, fresh screenshots clean, Android ARM64 APK 29,954,878 bytes.

## Wave 5 (six Tumble worlds, Rocco outfits, Build speed modes, Stone Codex)

- Tumble config v2 now ships all six art-bible worlds: Sunny Valley, Candy Harbor, Crystal Cavern, Sky Garden, Toy Factory, Moon Festival (6 landmarks x 4 steps each, 1.35x cost progression, `design.worlds = 6`, new `all-worlds` achievement; economy bands still PASS).
- Themed world visuals: six ground/beach/water palettes and themed ruin/landmark builders (crystals + glowing cores, marble sky-garden columns/waterfalls/planters, toy-factory gears/conveyors/blocks, moon-festival pagodas/lanterns/torii).
- Rocco outfits: explorer, pirate, miner, floralkit, builder, astro - mapped per world; Build mode uses the builder outfit and restores the world outfit on exit.
- Build mode: SPEED x1 / x2 / INSTANT toggle in the top bar; STONE CODEX sheet (ten stones with colour badge, build role, topple effect) from the level select.
- Screenshot CLI: `-shotWorld <index>`, `-shotBuildCodex`; reviewed captures copied to `docs/g0/screenshots/`.
- Evidence: core 29/29, EditMode 8/8, PlayMode 2/2, Node v2 7/7, compile 0/0, Windows smoke clean, Android ARM64 APK rebuilt.

## Wave 4 (Domino Rush 2.0 Build & Topple)

- Full md audit and requirements matrix: `docs/g0/unity-md-requirements-matrix.md`.
- Pure C# Build & Topple core in `Assets/Features/Build/` (assembly `DominoRush.Features.Build`, no engine refs): schema-1 models, dependency-free JSON codec, faithful `BuildSolver` port (validation codes, ten stones, stalls, stars, FNV-1a hash), `BuildCampaign` (6 worlds, unlock rules, best-star encoding) and `BuildAutoPlanner`.
- 60 approved levels (10 per world x 6 worlds) shipped in `Assets/Resources/build-levels.json`.
- New **BUILD** rail tile opens Build mode: level select (60 gated cards with best stars), 3D board with slot pads/gate/hazard/branch/gem markers, ten 3D stone models, tap-to-place/remove projected slot chips, inventory tray, CLEAR/AUTO/TOPPLE, committed `events[]` replay with SKIP, VFX and floating scores, result sheet with stars/score/gems/stall guidance, RETRY/LEVELS/NEXT LEVEL; best stars persist in the save (`buildStars`). `HOW` moved into Settings.
- Screenshot CLI additions: `-shotBuildSelect`, `-shotBuildLevel <id>`, `-shotBuildAuto`, `-shotBuildTopple`.
- Tests: core 29/29 (incl. 13/13 server golden replay parity and 60/60 levels toppled by the auto planner), EditMode 8/8, PlayMode 2/2, compile 0 warnings/0 errors; Windows build + 10 s smoke clean; Android ARM64 APK 30,061,248 bytes.

---
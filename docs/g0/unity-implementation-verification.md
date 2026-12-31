# G0 Unity greybox implementation verification

Date: 2026-12-24
Scope: evidence that the Unity 6.3 LTS toolchain is installed, the greybox prototype is implemented, and what could be verified **without** launching the licensed Editor.
Status: **Editor licensed (Unity Personal), project imported, EditMode 8/8, PlayMode 1/1, Windows standalone built/run/screenshot-reviewed, Android debug APK built**. Remaining gaps: mobile device performance/thermal measurements, iOS build, and human external playtest. (See `docs/g0/unity6-device-spike.md` and §4b below.)

## 1. Installed toolchain

| Component | Version | Location / evidence |
|---|---|---|
| Unity Hub | 4.0.4.65535 | Installed per-user with `winget install --id Unity.UnityHub --scope user` |
| Unity CLI | 1.4.0.65535 | Installed per-user with `winget install --id Unity.CLI --scope user`; `unity --no-banner --version` works |
| Unity Editor | **6000.3.31f1** (Unity 6.3 LTS, x86_64) | `D:\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe`; `unity editors` lists it at that location |
| Android Build Support | 6000.3.31f1 module | Installed with `unity install 6000.3.31f1 --yes --accept-eula --module android --child-modules` |
| Android dependencies | OpenJDK 17.0.21.1+2, Android NDK r27c, CMake 3.22.1, build-tools 36.0.0, platform-tools 37.0.1, platforms 34/35/36/37, command-line tools 21.0 | `unity editors` shows modules `Android, Android SDK & NDK Tools, OpenJDK`; install log `D:\Unity\logs\install-editor.log` |
| Console IDEs | Visual Studio 2022 Community 17.14, JetBrains Rider (winget available, not required) | Not installed for G0 |
| .NET SDK | 10.0.403 (pinned by `global.json`) | `C:\Users\almog\.dotnet403` |

`unity license status` reports `License: none active`; `unity auth status` reports `You are not signed in`. Activating Unity Personal requires the account owner to run `unity auth login` then `unity license activate --personal --accept-eula`. The Editor exits with code 198 before importing or opening a project while unlicensed, so this report does not claim any Editor run, build or device capture.

## 2. Installed project

- Path: `unity/DominoRushTumble`
- Pinned version: `ProjectSettings/ProjectVersion.txt` → `m_EditorVersion: 6000.3.31f1`
- Template: Unity 6.3 LTS URP 3D cross-platform (`com.unity.template.3d-cross-platform-17.0.14`), portrait 540×960 default, orientation Portrait, package IDs `com.dominorush.tumblekingdoms`, `activeInputHandler: 2` (Both), Input System + URP + UGUI + Test Framework + Timeline + Visual Scripting retained from the template.
- Code-first greybox: no hand-edited scene/prefab YAML; `SampleScene.unity` is kept and `GreyboxGame` builds the greybox at runtime through `[RuntimeInitializeOnLoadMethod]`. This avoids Editor-generated scene GUID drift while the license is unavailable.
- Unity-generated metadata sanitized for the repository URL scan: deleted template `Packages/packages-lock.json` and `ProjectSettings/PackageManagerSettings.asset` (Unity regenerates both on first open), and blanked the disabled Unity Connect/Performance URLs in `ProjectSettings/UnityConnectSettings.asset` (services stay disabled). `scripts/scan-urls.ps1` reports 0 violations.
- Every new asset and folder has a committed `.meta` with a deterministic GUID derived from its path; `unity projects verify` reports zero issues.

## 3. Implemented modules (G0)

| Layer | Files | Notes |
|---|---|---|
| Pure logic (`noEngineReferences: true`) | `Core/Config/*`, `Core/Accessibility/*`, `Core/Analytics/*`, `Core/State/PrototypeSession.cs`, `Features/Tumble/*`, `Features/Kingdom/*`, `Features/Raid/*`, `Features/Album/*` | Deterministic mock-server commit loop, config validator, resolver, timeline, kingdom, Sparring raid/wreck/shields, album/dust/craft, FTUE tracker |
| Unity presentation | `Core/Audio/PrototypeAudio.cs`, `Core/Boot/*` | Runtime scene builder, camera rig, timeline director, procedural audio, IMGUI HUD and dev overlay, config loader |
| Module placeholders | `Features/{Guild,League,Events,Shop,Pass}` | Empty-scope asmdefs and placeholder constants for G1/G2 |
| Config copies | `Assets/Resources/tumble-config.v1.json`, `Assets/StreamingAssets/tumble-config.v1.json` | Byte-identical to `config/g0/tumble-config.v1.json`; enforced by a test |

## 4. Verification commands and results

```powershell
powershell -ExecutionPolicy Bypass -File scripts\g0-unity-verify.ps1
```

| Check | Command | Result |
|---|---|---|
| Core logic tests | `dotnet run --project unity\tests\DominoRushTumble.CoreTests\... -c Release -- --repo <root>` | **11/11 passed** |
| Unity compile check | `dotnet build unity\tests\DominoRushTumble.UnityCompileCheck\... -c Release -p:UnityManagedDir=<Editor\Data\Managed>` | **Succeeded, 0 warnings, 0 errors** |
| Project structure | `unity --no-banner projects verify unity\DominoRushTumble` | **No errors** |
| URL/CDN/font scan | `scripts\scan-urls.ps1` | **Pass, 0 violations** |

Core logic tests (actual source files under `Assets/`):
- `CFG-UNITY-01` config loads, validator passes, Resources/StreamingAssets copies equal `config/g0/tumble-config.v1.json`.
- `CFG-UNITY-02` validator rejects broken lane totals, policy totals, missing raid weight and non-rising step costs.
- `FTUE-UNITY-01` first five pushes are `coinsMedium, coinsMedium, raid, relic, shield`; first landmark upgrade occurs within two pushes; first raid/shield/relic at pushes 3/5/4.
- `DET-UNITY-01` same seed reproduces outcomes, coins and outcome ids; a different seed differs.
- `PITY-UNITY-01` every lane keeps raid/wreck/jackpot; Relics yields more relic cards and Guard yields more shields than Fortune.
- `TIMELINE-UNITY-01` all eight outcomes build ordered timelines with `lineup`, `chain`, `settled` and the correct Sparring prompt.
- `KINGDOM-UNITY-01` 300-coin first step, unaffordable refusal, 24-step world completion, damage targeting and discounted repair.
- `RAID-UNITY-01` Sparring labels, steal cap and share, vault never increases, shield break before landmark damage.
- `ALBUM-UNITY-01` unique card bound, duplicates, dust ledger reconciliation and crafting.
- `ECONOMY-UNITY-01` 300 headless players × 14 days: **96.0% world completion, median day 10.9**, max meaningful gap 2, max big-moment gap 10, max visible-progress gap 2, first raid/shield/relic max push 3/5/4, shield cap 2, raid steal ≤1,000, no negative wallet, 0 reconciliation delta. This closely matches the Node reference simulator (96.1%, day 10.7).
- `ACCESS-UNITY-01` accessibility defaults/toggles/reset and FTUE timeline tracker.

Compile check coverage: all 18 Unity-dependent scripts compile against the real Unity 6000.3.31f1 `UnityEngine.CoreModule`, `IMGUIModule`, `AudioModule`, `PhysicsModule`, `JSONSerializeModule` and `TextRenderingModule` reference assemblies, targeting `netstandard2.1` with C# 9 (matching Unity 6.3). The compile-check project links the same pure source files, so namespace, asmdef-boundary and API mismatches are caught.

## 4b. Real Editor and build evidence (after license activation)

1. **License:** account owner signed in via `unity auth login`; `unity license activate --personal --accept-eula` returned `activated=true` / `Unity Personal`; `unity license status` shows `Unity Personal — Assigned`.
2. **Import/compile:** first headless import failed only in the template's `com.unity.inputsystem@1.12.0` (`CS0117 BuildTarget.ReservedCFE` under Unity 6000.3). Upgraded the manifest to **com.unity.inputsystem 1.20.2** (registry metadata says Unity 6000.0+); removed two `CS0618 FindObjectOfType` warnings; re-import compiled clean and exited 0. The generated project `.csproj`/`.sln`/`.vsconfig` and `Library/` are gitignored and excluded from URL scan and inventory scans; `Packages/packages-lock.json` is treated as a dependency lock by the URL scan.
3. **Unity EditMode tests** (`unity test ... --mode EditMode`): **8/8 passed** in 0.31s. They exercise the real `JsonUtility` config load from `Resources`, repo-copy parity, FTUE, determinism, Raid/Wreck/Sparring, timeline ordering, accessibility and an 80-player × 14-day headless economy.
4. **Unity PlayMode test** (`unity test ... --mode PlayMode`): **1/1 passed** in 5.5s. It boots the actual `GreyboxGame`, verifies world/camera/HUD creation, commits the scripted 5-push FTUE via `RequestPush` coroutines (time-scaled), upgrades a landmark, confirms the Raid prompt, verifies shield/reconcile, triggers a blocked incoming wreck and resets.
5. **Windows standalone build and run:** built `C:\UnityWork\Builds\Windows\DominoRushTumble.exe` (Unity 6000.3.31f1, Mono) and ran it on the local GTX 1050/D3D12 machine at 540×960 windowed. The first run surfaced a real bug: IMGUI styles were constructed in `Awake` before `GUI.skin` was valid (`Copied style is null` / `NullReferenceException` in `DrawChip`). Fixed by building styles lazily inside `OnGUI`; the rebuilt player log has **no exceptions**. Screenshot (`%TEMP%\kilo\greybox-web\unity-player4.png`) reviewed: HUD chips, 6 ruin landmarks + state/cost pills, domino course, Rocco, bottom side-button row, gold selected lane, PUSH button and full hint render; no overlaps at this window. The visual pass corrected Unity primitive half-extent scaling (island, landmark base, sphere/cylinder emblems, coins, shield ring, vault stack) and moved Rocco into frame.
6. **Android builds:** built three APKs, all verified with `aapt2 dump badging`, `apksigner verify` (Android Debug cert) and zip inspection:
   - **Primary `C:\UnityWork\Builds\DominoRushTumble-arm64.apk`** (29,638,808 bytes): ARM64 + IL2CPP, `lib/arm64-v8a/{libil2cpp,libunity,libmain,lib_burst_generated}.so`, package `com.dominorush.tumblekingdoms` 0.1.0 (versionCode 1), minSdk 25, targetSdk 36. Built via `Assets/Editor/G0Build.cs` `BuildAndroidArm64`; project settings now default to ARM64 + IL2CPP.
   - `C:\UnityWork\Builds\DominoRushTumble-x86_64.apk` (30,814,412 bytes): x86_64 + IL2CPP for the emulator, same package/version.
   - `C:\UnityWork\Builds\DominoRushTumble.apk` (30,772,190 bytes): earlier ARMv7 + Mono debug build from the Android build profile.
7. **Android Studio + emulator attempt:** installed Android Studio 2026.2.3.7 (winget), modern cmdline-tools 13114758 and emulator 37.3.10 into the user SDK, plus legacy emulator 27.2.9 for HAXM. Booted an Android 7.1.1 API 25 x86_64 AVD with legacy emulator/HAXM, installed the x86_64 IL2CPP APK (`adb install` Success), launched `UnityPlayerActivity`, and confirmed from logcat that Unity 6000.3.31f1 IL2CPP x86_64 started on the emulated device. Unity then stopped with **"Unable to initialize the Unity Engine Graphics API."** after the hardware warning: the emulator translator reports only **OpenGL ES 2.0** (no Vulkan HAL), while Unity 6 URP requires GLES 3.0+/Vulkan. Modern emulator 37.3.10 with SwiftShader GLES 3.1 refuses to start because HAXM is unsupported and the non-admin user cannot remove HAXM or enable WHPX/AEHD. Emulator screenshots are in `%TEMP%\kilo\greybox-web\android-emulator*-small.png`. This is real evidence of the launch attempt, not a successful on-device run.

## 5. What is still unverified (honest gaps)

1. **Mobile device targets:** frame time, draw calls, memory, thermal soak and cold start on flagship and 4 GB Android devices are unmeasured; no physical device or device farm is attached. `docs/g0/unity6-device-spike-report.md` is not written.
2. **Android on-device launch:** ARM64 and x86_64 IL2CPP APKs are built, signed and metadata-verified; the x86_64 APK launched on the emulator but Unity could not initialize the emulator's GLES 2.0-only graphics API. Needs a physical device or an admin-enabled WHPX/AEHD modern emulator.
3. **iOS build:** requires macOS and signing credentials; not attempted.
4. **Human external playtest:** 6-10 testers have not run the protocol; `docs/g0/greybox-playtest-report.md` does not exist yet. The browser proxy (`prototype/tumble-greybox/`) and the Windows standalone player are ready for testers.
5. **Performance polish:** the Windows build is a functional greybox; frame budget, batching, pooling audit and mobile quality tiers remain G0/G1 work.
6. **Final art/audio/TMP/localization, Addressables, Localization, FMOD/Wwise:** out of G0 scope and not included.

## 6. Next steps

1. Attach a flagship and a 4 GB Android device (or cloud device farm); run the spike protocol in `docs/g0/unity6-device-spike.md`, record evidence and write `docs/g0/unity6-device-spike-report.md`.
2. Run the human external playtest on the browser proxy (`node tools\greybox\serve.mjs`) or the Windows standalone player; write `docs/g0/greybox-playtest-report.md`.
3. Switch Android to IL2CPP + ARM64 release signing before G1/G3; add Addressables, Localization and the chosen audio middleware.
4. Record the pinned version/packages and device budgets in G1 technical art and client onboarding docs.


## v2 vertical slice verification (2026-12-25)

- `powershell -ExecutionPolicy Bypass -File scripts\g0-unity-verify.ps1 -EditorTests`: core logic **23/23**, compile check **0 warnings / 0 errors**, project structure verify clean, Editor **EditMode 8/8**, **PlayMode 1/1** (FTUE, raid target pick, skip under 1s, save reload, all 11 sheets reachable, charged push).
- `powershell -ExecutionPolicy Bypass -File scripts\g0-unity-build.ps1 -Target Windows -Smoke`: built `Builds\Windows\DominoRushTumble.exe` (101,658,229 bytes total) and ran for 10s with no exceptions in the player log (URP SSAO feature removed to clear the missing-resources error).
- `powershell -ExecutionPolicy Bypass -File scripts\g0-economy-simulation-v2.ps1`: 7/7 node tests, all v2 acceptance bands PASS (2,000x14d: 68.82% tumble / 15.31% raid / 10.31% quests+events / 5.56% gifts+ads, world 1 median 7.7 days, p90/median 1.79x, charged 19.6% with 69.3% big moments, raid flow 12.9%, gaps 2/8/2, reconcile 0); report `docs/g0/economy-simulation-report-v2.md`.
- `powershell -ExecutionPolicy Bypass -File scripts\offline-check.ps1`: **11/11 stages**, server/web **351/351 specs**.
- `powershell -ExecutionPolicy Bypass -File scripts\g0-unity-build.ps1 -Target Android`: **Android ARM64 APK built** at `Builds\Android\DominoRushTumble-arm64.apk` (29,815,690 bytes, IL2CPP ARM64, minSdk 25) after replacing the AndroidJNI vibrator with the `Handheld.Vibrate()` fallback; Windows smoke was re-run clean after the change.
- Still open: Android/iOS physical-device launch + perf/thermal measurements, human external playtest, legal/trademark/funding sign-off.
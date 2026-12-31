# G0 Unity 6 device and performance spike

Date: 2026-12-24
Owner: client / technical art
Status: **UNBLOCKED FOR EDITOR — licensed, imported, tested, Windows player run and Android debug APK built; device performance/thermal measurements still blocked on missing hardware.**
Update 2026-12-24: Unity Hub 4.0.4, Unity CLI 1.4.0 and **Unity 6000.3.31f1 (Unity 6.3 LTS, changeset `52445af23368`)** with Android Build Support, OpenJDK 17.0.21.1+2, NDK r27c, CMake 3.22.1, SDK platforms 34/35/36/37, build-tools 36.0.0 and platform-tools 37.0.1 were installed. The project `unity/DominoRushTumble` is pinned to `6000.3.31f1` with `ProjectSettings/ProjectVersion.txt`, the URP 3D template manifest (URP 17.0.1, **Input System 1.20.2** after fixing the 1.12.0 `BuildTarget.ReservedCFE` compile error under 6000.3, UGUI 2.0.0, Test Framework 1.4.2, Timeline 1.8.6, Visual Scripting 1.9.1, AI Navigation 2.0.0), portrait settings and package id `com.dominorush.tumblekingdoms`.
Update 2026-12-24 (2): the account owner signed in and activated **Unity Personal** (`unity license status`: `Unity Personal — Assigned`). The Editor imported/compiled the project, **EditMode 8/8** and **PlayMode 1/1** tests passed, the **Windows standalone** player was built/run with no log exceptions after fixing a real IMGUI style-init bug, and the **Android debug APK** (`com.dominorush.tumblekingdoms` 0.1.0, targetSdk 36, armeabi-v7a Mono, debug-signed, ~30.8 MB) was built and verified with `aapt2`/`apksigner`. See `docs/g0/unity-implementation-verification.md` §4b.

Update 2026-12-24 (3): installed Android Studio 2026.2.3.7, modern cmdline-tools, emulator 37.3.10 and legacy emulator 27.2.9; built **ARM64 + IL2CPP** (`C:\UnityWork\Builds\DominoRushTumble-arm64.apk`, now the project default) and **x86_64 + IL2CPP** (`DominoRushTumble-x86_64.apk`) APKs. Booted an Android 7.1.1 API 25 x86_64 AVD with legacy emulator/HAXM, installed and launched the x86_64 APK, and confirmed Unity 6000.3.31f1 IL2CPP started; Unity then stopped at "Unable to initialize the Unity Engine Graphics API" because the emulator exposes only OpenGL ES 2.0 (no Vulkan), below Unity 6 URP's requirement. Modern emulator 37.3.10 (SwiftShader GLES 3.1) will not start without admin removal of HAXM and WHPX/AEHD. Emulator screenshots: `%TEMP%\kilo\greybox-web\android-emulator*-small.png`. A physical Android device is still required for the device matrix.

Remaining blocker: no physical Android/iOS device or cloud device-farm is attached (`adb devices` shows only the emulator), so frame time, draw calls, memory, thermal soak and cold-start numbers are still unmeasured; iOS build needs macOS/signing. Addressables, Localization and FMOD/Wwise remain deferred to G1.

This document remains the executable plan for the mobile device measurements. The existing measured results are desktop/Windows and Editor tests only; they are not a substitute for the device matrix in §4.

## 1. Objectives

1. Pin the **exact Unity 6 LTS version** used by the project (Editor version, packages, URP version, scripting backend, IL2CPP, Android/iOS toolchain) and record it in the repository.
2. Prove the greybox **Tumble + kingdom + Raid/Wreck** scene runs on the minimum and flagship device tiers at the target frame rates and budgets.
3. Measure real device behavior for a representative domino chain cascade, kingdom scene with six landmarks, and VFX/audio load; identify thermal throttling and memory ceilings early.
4. Produce evidence: captured profiles, frame-time distributions, memory, draw calls, triangle counts, texture budget, cold start, and a written pass/fail per tier.
5. Establish the asset validation and profiling workflow that CI and the art team will use at G1.

## 2. Candidate Unity 6 configuration (to confirm at install time)

- **Editor:** latest Unity 6 LTS patch available to the team, pinned in `ProjectSettings/ProjectVersion.txt`; do not upgrade mid-G1 without a re-run of this spike.
- **Render pipeline:** URP with per-tier quality assets; one real-time directional light; cascaded shadows on flagship only; baked lighting for the kingdom where possible.
- **Packages:** Addressables, Input System, Localization, UGUI + TextMeshPro, Unity Test Framework, FMOD (or Wwise if license/expertise is already in place), URP. No DOTS/ECS for the meta/UI.
- **Platforms:** Android IL2CPP (ARM64 + ARMv7 as required by store policy at submission), iOS IL2CPP; portrait orientation; minimum Android API level and iOS version set by the store-requirements review at G2.
- **Scripting backend:** IL2CPP; managed stripping level set per tier; verify crash symbolication at G1.

## 3. Spike scenes

| Scene | What it contains | What it measures |
|---|---|---|
| **S1 — Tumble chain** | Greybox domino course of 150-250 stones (straight, curved, bridge and pile-up segments), 3 lanes of lighting, 4 material types, pooled VFX and pooled audio sources, camera at final framing | Frame rate during cascade, physics step cost, GC allocations, draw calls, visible triangles, audio source count, thermal behavior over 10 repeated pushes |
| **S2 — Kingdom** | Six greybox landmarks in three visual states, one world tile set, Rocco stand-in, HUD placeholders at 320-430 px widths | Frame rate at rest and during landmark transform, draw calls, texture memory, shadow/light cost |
| **S3 — Raid/Wreck** | Rival kingdom board, shield/landmark target highlight, steal fly-in, damage/repair transition, revenge prompt | Frame rate during raid/wreck presentation, UI overdraw, memory spikes |
| **S4 — Cold start + memory soak** | Boot to first interactive home, then 20 minutes of mixed Tumble/Kingdom/Raid | Cold start time, peak RSS/wired memory, leak/GC behavior, device temperature and throttle point |

Use the same greybox scripts as the prototype where possible so the spike tests the real presentation pipeline rather than a benchmark toy.

## 4. Device matrix

| Tier | Example device class | Requirement |
|---|---|---|
| Flagship (iOS) | Recent iPhone Pro / standard iPhone (2 generations back or newer) | 60 fps target; ≤150 draw calls; ≤1.2M visible triangles; ≤500 MB resident textures; cascaded shadows on |
| Flagship (Android) | Snapdragon 8-series / flagship Exynos or Tensor, 8 GB+ RAM | 60 fps target; same budgets; thermal check over 20 minutes |
| Mid (Android) | 4-6 GB RAM mainstream 2020-2022 Android phone | 60 fps target where feasible, 30 fps floor; ≤90 draw calls; ≤450k triangles; ≤350 MB textures; ≤1.2 GB memory ceiling; no cascaded shadows |
| Minimum supported (Android) | 4 GB RAM, older mid-range GPU, 720p-class screen | 30 fps floor; same reduced draw/triangle/texture budget; thermal stability; cold start <5 s or documented exception with mitigation |
| Tablet (optional) | Mid tablet | Layout and safe-area spot check only at G0; full QA at G2 |

If the exact devices are not yet owned, use a cloud device farm for the first pass and purchase/borrow at least one minimum-tier Android device before G1 art lock.

## 5. Budgets and pass/fail

From the product plan §4.3:

| Target | Flagship | Minimum supported |
|---|---|---|
| Frame rate in Tumble and kingdom | 60 fps | 30 fps |
| Draw calls | ≤150 | ≤90 |
| Visible triangles | ≤1.2M | ≤450k |
| Resident texture budget | ≤500 MB | ≤350 MB |
| Initial download | ≤200 MB | ≤200 MB |
| Total streamed content | ≤1.2 GB | ≤1.2 GB |
| Memory ceiling on 4 GB devices | — | ≤1.2 GB |

**Spike pass criteria (G0 exit evidence):**
- S1-S3 meet frame rate and budget targets on at least one flagship and one minimum-tier device; results recorded per device and scene.
- Cold start <5 s on flagship; on minimum-tier devices either <5 s or a documented plan (download split, shader warmup, first-session asset trim) reviewed by tech art and client leads.
- 20-minute soak shows no sustained frame-rate collapse; if the device throttles, the quality scaler reduces effects before the frame rate drops below the tier floor.
- No per-frame managed allocations in the Tumble cascade steady state (verified in the profiler).
- Peak memory stays under the tier ceiling on a 4 GB device.
- A written recommendation names the pinned Unity version, quality-tier settings and any asset-budget adjustments for G1.

## 6. Measurement protocol

For each device × scene:

1. Fresh install; clear caches; set device to a repeatable thermal state (unplugged or charging state recorded; note ambient temperature if available).
2. Record: device model, OS, chipset, RAM, screen resolution/refresh rate, Unity version, build type (Development vs Release), config/quality tier.
3. Capture:
   - Frame time: profiler or `FrameTimingManager` (p50, p90, p99, worst frame); report both fps and ms.
   - CPU main thread, render thread and GPU time; GC allocations per frame.
   - Memory: reserved/used/peak; texture memory via Memory Profiler or platform tools.
   - Rendering: draw calls, SetPass calls, visible triangles, batches, overdraw estimate.
   - Audio: active sources, DSP load.
   - Thermal: device temperature, throttle state, frame-rate delta over 20 minutes.
   - Cold start: stopwatch from app process launch to first interactive home screen; first Push availability; asset download time separately.
4. Repeat each measurement at least three times; keep the median and worst run.
5. Store raw captures under an evidence folder (not committed if large; record paths and hashes in the G0 evidence log) and summarize in a table in this document or a linked spike report.

## 7. Risk and mitigation

| Risk | Mitigation |
|---|---|
| Unity LTS patch changes mid-spike | Pin exact version before measurement; re-run spike after any editor/URP upgrade |
| Package version incompatibility (Addressables/Localization/FMOD/Input System) | Lock package versions in `manifest.json`; smoke-test import before scene work |
| Device availability | Use cloud device farm for first pass; acquire at least one 4 GB Android device for sustained local testing |
| Thermal throttling | Define effect quality tiers and a dynamic scaler; test 20-minute soak and record throttle point early |
| Overdraw from VFX/UI | Pool VFX and audio; cap simultaneous particle layers and screen-filling effects; profile with GPU timing |
| Large initial download | Split Addressables groups by world and only download before the relevant screen; measure install size per store format |
| iOS profiling access | Confirm provisioning/signing device and Instruments access before the spike; fall back to Xcode Instruments/OSSignpost |

## 8. Unblock checklist

- [x] Install Unity Hub and the chosen Unity 6 LTS Editor on the build machine; record version in `ProjectSettings/ProjectVersion.txt`. (Unity Hub 4.0.4, Unity CLI 1.4.0, Editor 6000.3.31f1 pinned.)
- [x] Provision Android SDK/NDK and iOS toolchain/certificates for the build machine. (Android SDK/NDK/OpenJDK installed; iOS build requires macOS and is pending.)
- [x] Activate a Unity license on the build machine (`unity auth login` + `unity license activate --personal --accept-eula`). (Unity Personal assigned and active; project imported and compiled.)
- [ ] Acquire/borrow one flagship and one 4 GB Android device, or provision a device-farm account. **Blocks all device measurements.**
- [ ] Install FMOD (or confirm Wwise license) and decide the audio middleware. (G0 uses procedural audio only.)
- [x] Create the Unity project skeleton with the approved package manifest and greybox scenes S1-S4. (Code-first bootstrap implements greybox Tumble/Kingdom/Raid/Sparring; S1-S4 profiling scenes are the same runtime scene with DEV controls; EditMode/PlayMode tests added and passing.)
- [ ] Add Addressables, Localization (and FMOD/Wwise if chosen) to the manifest and resolve packages on first licensed open.
- [ ] Run the protocol above, write `docs/g0/unity6-device-spike-report.md` with the evidence table, and update the G0 exit gate in `docs/g0/README.md`.
- [ ] Switch Android to IL2CPP + ARM64 release signing (debug APK is Mono/armeabi-v7a for smoke only).
- [ ] Record the pinned version and budgets in the G1 technical art and client onboarding docs.

## 9. Cost and schedule impact if unblocked

- Editor install and project skeleton: 2-4 days.
- Greybox scenes and profiling harness: 1-2 weeks with one Unity engineer plus art direction.
- Device matrices and captures: 1 week; thermal soak can run unattended.
- Total: roughly 3-4 weeks for a credible spike, overlapping with G0 external playtest preparation once the prototype is playable.

Until completed, the G0 exit gate remains open on "device targets are reachable" even though the decisions, economy model, business analysis and legal risk inputs are ready.

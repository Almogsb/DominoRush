# Unity 6 device spike report — x86_64 emulator path (GLES 3.1)

Date: 2026-12-27
Scope: first on-device-path run of the Domino Rush Unity client (`unity/DominoRushTumble`, Unity 6000.3.31f1 URP 17.0.1).
Status: **emulator device-path validated for launch, UI render and touch input; 3D URP scene rendering on this
emulator is still not validated; no physical device was attached.**

## 1. Environment

| Item | Value |
|---|---|
| AVD | `DominoRushG0X64API25` — Android 7.1.1 (API 25), `x86_64` |
| Emulator | `%LOCALAPPDATA%\Android\Sdk\emulator-legacy\emulator.exe` (27.2.9, HAXM) |
| Emulator flags | `-avd DominoRushG0X64API25 -no-boot-anim -no-snapshot -gpu host -feature GLESDynamicVersion -no-window` |
| Reported GLES | `ro.opengles.version=196609` (3.1). The same AVD without `-feature GLESDynamicVersion` reports `131072` (2.0), which is why earlier attempts failed at graphics init. |
| Vulkan | none — logcat: `no Vulkan HAL present, using stub HAL` |
| APK | `C:\UnityWork\Builds\DominoRushTumble-x86_64.apk` (31,425,492 bytes, built 2026-12-27 19:10, IL2CPP, x86_64, Release) |
| Package | `com.dominorush.tumblekingdoms` 0.1.0 (versionCode 1), minSdk 25, targetSdk 36 |
| Host | Windows, non-admin user (`IsAdmin: False`); WHPX/AEHD cannot be enabled and HAXM cannot be removed. |

Reproduce:

```powershell
& "$env:LOCALAPPDATA\Android\Sdk\emulator-legacy\emulator.exe" -avd DominoRushG0X64API25 -no-boot-anim -no-snapshot -gpu host -feature GLESDynamicVersion -no-window
adb -s emulator-5554 install -r C:\UnityWork\Builds\DominoRushTumble-x86_64.apk
adb -s emulator-5554 shell am start -n com.dominorush.tumblekingdoms/com.unity3d.player.UnityPlayerActivity
adb -s emulator-5554 shell screencap -p /sdcard/home.png
adb -s emulator-5554 shell input tap 480 1735   # PUSH
adb -s emulator-5554 shell input tap 1022 940   # SHOP rail tile
adb -s emulator-5554 shell input tap 1022 580   # ALBUM rail tile
```

Build the APK with `C:\UnityWork` batchmode `-executeMethod G0Build.BuildAndroidX64` (writes
`C:\UnityWork\Builds\DominoRushTumble-x86_64.apk`).

## 2. What was confirmed on the emulator

1. **Install and launch.** `adb install -r` → `Success`. `am start` focused
   `com.dominorush.tumblekingdoms/com.unity3d.player.UnityPlayerActivity`; process stayed alive.
2. **Unity and player metadata** (logcat, `I Unity`):
   - `SystemInfo CPU = x86-64 SSE3 SSE4.1 SSE4.2, Cores = 4, Memory = 995mb`
   - `ApplicationInfo 'com.dominorush.tumblekingdoms', Version '0.1.0', Min API Level '25', Target API Level '36'`
   - `Built from '6000.3/staging' branch, Version '6000.3.31f1 (52445af23368)', Build type 'Release', Scripting Backend 'il2cpp', CPU 'x86_64'`
   - `Device Model 'unknown Android SDK built for x86_64', OS 'Android OS 7.1.1 (API 25)'`
3. **UGUI HUD renders** with the current UI (Lilita One / Sniglet fonts, rich icons, gold panels): resource chips,
   goal board, 11-tile rail, lane cards, PUSH button, hint pill, FTUE bubble (screenshot `ad2-home.png`).
4. **Touch input works**: tapping `PUSH` committed a push — pushes `5/5 → 4/5`, coins `0 → 216`, charge `0 → 1`,
   goal text updated, charge segment filled and the next FTUE stage appeared (`ad2-push-done.png`). Tapping the
   `SHOP` rail tile showed its locked banner (`ad3-shop.png`). Tapping `ALBUM` opened the Relic Album sheet and the
   close button dismissed it (`ad4-album.png`, `ad4-closed.png`).
5. **No error lines** from `Unity` in logcat after the fixes below (`E Unity` count: 0).

## 3. Bugs found by the device run (all fixed)

| # | Symptom | Root cause | Fix |
|---|---|---|---|
| 1 | No UGUI control reacted to taps (also on desktop players) | There was no `EventSystem` / input module anywhere in the project; only tests invoking `onClick` directly exercised buttons | `UiFactory` creates `EventSystem` + `StandaloneInputModule` when `EventSystem.current == null` (activeInputHandler is `Both`). PlayMode test now asserts `EventSystem.current != null`. |
| 2 | Custom shaders absent from player data (`ToonDiorama`, `SkyGradient`, `Water`, `AdditiveBeam`); world used URP/Lit fallback and a missing skybox | Runtime `Shader.Find("DominoRush/...")` shaders were not referenced by any scene/material, so Unity stripped them from builds | Added the four shaders to `ProjectSettings/GraphicsSettings.asset` → `m_AlwaysIncludedShaders` (by GUID). Also fixed the Windows player, which had been falling back too. |
| 3 | `Can't add component because class 'SphereCollider'/'CapsuleCollider' doesn't exist!` spam on Android; Physics module stripped | `GameObject.CreatePrimitive` always attaches a collider | `GreyboxWorldBuilder.AddPrimitive` now builds `MeshFilter` + `MeshRenderer` from `Resources.GetBuiltinResource<Mesh>("Cube.fbx" / "Sphere.fbx" / "Cylinder.fbx" / ...)` with no collider; identical geometry, zero error lines. |
| 4 | Variable fonts (Baloo 2 / Nunito) risky on Android font loader | Variable TTF default instance differs by platform | Replaced with static `Sniglet-ExtraBold.ttf` + `Sniglet-Regular.ttf` (SIL OFL, license bundled). |
| 5 | Lane card subtitle overlapped the title | `CreateLaneCard` used `offsetMax.y = +46` on stretched anchors, which puts the top edge 46 px *above* the card instead of 46 px from the bottom | `offsetMax = (-8, -62)`; verified at 390×844, 540×960 and 1080×1080. |

## 4. What is NOT validated on the emulator

- **3D URP scene rendering.** The dimmed/stippled black background on the emulator screenshots is the 3D scene not
  drawing under the legacy emulator's GLES 3.1 translator (`-gpu host`, NVIDIA GeForce GTX 1050 via the Android
  emulator translator). The same build renders the 3D diorama on the Windows standalone player, and logcat shows no
  Unity errors, so this is treated as an emulator graphics limitation, not a game defect. Confirming 3D on a real GLES
  3.1 device (or a WHPX/AEHD + SwiftShader modern emulator) remains open.
- **Physical Android device / ARM64 APK** performance, cold start, memory and thermal soak. Frame stats from
  `dumpsys gfxinfo` are unavailable on API 25 for GLSurfaceView apps; `C:\DominoRush\DominoRush_Copilot_Pack\Builds\Android\DominoRushTumble-arm64.apk`
  is rebuilt with the same code but not installed on hardware.
- **Modern emulator 37.3.10** (SwiftShader GLES 3.1) still cannot start without admin rights (HAXM conflict,
  no WHPX/AEHD).

## 5. Evidence files

`C:\Users\almog\AppData\Local\Temp\kilo\` (not committed): `ad2-home.png`, `ad2-shop.png`, `ad2-push-mid.png`,
`ad2-push-done.png`, `ad3-shop.png`, `ad4-album.png`, `ad4-closed.png`, `ad2-logcat.txt`; Windows captures
`w4-home.png`, `w3-world2.png`, `w3-world5.png`, `small-390-*.png`, `small-320-*.png`.

## 6. Next steps for hardware validation

1. Attach any Android 10+ physical device (arm64) via USB debugging; install
   `Builds\Android\DominoRushTumble-arm64.apk` and repeat the tap flow above.
2. Record `dumpsys gfxinfo <pkg> framestats`, cold start (`adb shell am start -W`), `dumpsys meminfo`, and a 15-minute
   soak; compare against the performance budgets in `docs/g0/unity-v2-vertical-slice-report.md`.

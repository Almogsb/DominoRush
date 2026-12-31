# Third-party notices

Third-party packages are included in the build and redistributed in the release package. Everything else is a
platform prerequisite of the target machine (not redistributed here).

| Component | Exact version | Role | License |
|---|---|---|---|
| Microsoft.Data.Sqlite | 10.0.16 | SQLite ADO.NET provider (`--store sqlite`) | MIT |
| Microsoft.Data.Sqlite.Core | 10.0.16 | Provider core | MIT |
| SQLitePCLRaw.bundle_e_sqlite3 | 2.1.14 | Native SQLite bundle | Apache-2.0 |
| SQLitePCLRaw.core | 2.1.14 | SQLitePCLRaw core | Apache-2.0 |
| SQLitePCLRaw.lib.e_sqlite3 | 2.1.14 | SQLite native library | Apache-2.0; SQLite itself is public domain |
| SQLitePCLRaw.provider.e_sqlite3 | 2.1.14 | SQLite provider | Apache-2.0 |
| Npgsql | 10.0.4 | PostgreSQL ADO.NET provider (`--store postgres`) | PostgreSQL License |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.0 | Npgsql dependency | MIT |
| Microsoft.Extensions.Logging.Abstractions | 10.0.0 | Npgsql dependency | MIT |
| System.Security.Cryptography.ProtectedData | 10.0.16 | DPAPI key protection | MIT |
| three | 0.160.0 | Bundled client-side 3D engine (WebGL2) for the Tower and Rocco scenes (`wwwroot/visual/vendor/three.module.min.js`) | MIT |

The licenses are bundled with each NuGet package in the local package cache; the release package carries
`runtimes/win-x64/native/e_sqlite3.dll` for the optional SQLite store. PostgreSQL itself is an external service
and is not redistributed. The bundled Three.js MIT license is carried in
`src/DominoRush.Server/wwwroot/visual/vendor/three.LICENSE.txt`; the minified build was copied from the official
npm tarball and one console warning URL string was replaced with plain text so the runtime URL scan stays clean.

Development-only toolchain (`tools/web`, PX-13). Not part of the runtime or the release package; installed
with `npm ci --prefix tools/web` and recorded here for license review:

| Component | Exact version | Role | License |
|---|---|---|---|
| eslint | 10.17.0 | Client lint gate | MIT |
| globals | 17.15.0 | Browser/worker global definitions for ESLint | MIT |
| typescript | 5.9.3 | `checkJs` type gate for opted-in modules | Apache-2.0 |
| @axe-core/playwright | 4.14.1 | Runs axe-core against the real page in Edge | MPL-2.0 |
| axe-core | 4.14.1 | Accessibility rule engine | MPL-2.0 |
| playwright-core | 1.66.0 | Drives the installed Edge for the a11y gate | Apache-2.0 |
| embedded-postgres | 16.16.0-beta.19 | Starts a throwaway PostgreSQL for the DB spec gate | MIT |
| @embedded-postgres/windows-x64 | 16.16.0-beta.19 | PostgreSQL 16.16 Windows binaries for the dev gate | MIT; PostgreSQL binaries under the PostgreSQL License |

Transitive dev packages are pinned in `tools/web/package-lock.json`; their licenses are available in
`tools/web/node_modules/<package>/LICENSE` after install and are not redistributed.

Unity G0 greybox project (`unity/DominoRushTumble`, development-only; not part of the web/server runtime
or release package). The project is created from the Unity 6.3 LTS URP 3D template and references Unity
packages under the Unity Companion License / Unity Personal license terms; no Unity runtime binaries are
committed or redistributed here. The installed toolchain (Unity Hub 4.0.4, Unity CLI 1.4.0, Unity Editor
6000.3.31f1 with Android modules) is a platform prerequisite on this build machine, not source.

| Component | Exact version | Role | License |
|---|---|---|---|
| com.unity.render-pipelines.universal | 17.0.1 | URP 3D template render pipeline | Unity Companion License |
| com.unity.inputsystem | 1.20.2 | Unity input backend (template package upgraded from 1.12.0 for Unity 6000.3 compatibility; greybox uses IMGUI for buttons) | Unity Companion License |
| com.unity.ugui | 2.0.0 | Unity UI package (template; greybox HUD uses IMGUI) | Unity Companion License |
| com.unity.test-framework | 1.4.2 | Unity test framework package (template) | Unity Companion License |
| com.unity.timeline | 1.8.6 | Unity timeline package (template) | Unity Companion License |
| com.unity.visualscripting | 1.9.1 | Unity visual scripting package (template) | Unity Companion License |
| com.unity.ai.navigation | 2.0.0 | Unity navigation package (template) | Unity Companion License |
| com.unity.collab-proxy | 2.2.0 | Unity version-control package (template) | Unity Companion License |
| com.unity.ide.rider | 3.0.27 | Rider integration (template) | Unity Companion License |
| com.unity.ide.visualstudio | 2.0.22 | Visual Studio integration (template) | Unity Companion License |

The Unity Editor and its Android SDK/NDK/OpenJDK toolchain are external prerequisites; FMOD/Wwise,
Addressables and Localization are not added for G0 and must be reviewed here when added at G1. The Node
simulator adds no dependencies; the core test and compile-check projects reference only the installed
Unity reference assemblies and .NET SDK.

Unity HUD fonts (bundled under `unity/DominoRushTumble/Assets/Resources/Fonts`, SIL Open Font License 1.1,
license texts shipped beside the fonts):

| Component | Exact version | Role | License |
|---|---|---|---|
| Poppins (SemiBold / Medium) | google/fonts main @ 2026-12-31 | Main HUD and menu font | SIL OFL 1.1 (`OFL-Poppins.txt`) |
| Lilita One (Regular) | google/fonts main @ 2026-12-27 | Display font for titles, buttons, numerals | SIL OFL 1.1 (`OFL-LilitaOne.txt`) |
| Sniglet (ExtraBold / Regular) | google/fonts main @ 2026-12-27 | Rounded body/label font | SIL OFL 1.1 (`OFL-Sniglet.txt`) |

Unity TextMeshPro essential resources (unpacked from the `com.unity.ugui` package that ships with the Editor into
`unity/DominoRushTumble/Assets/TextMesh Pro`; no network download; the EmojiOne sprite sheet in that package is not included):

| Component | Exact version | Role | License |
|---|---|---|---|
| TextMeshPro shaders, settings and default font asset | com.unity.ugui bundled with Unity 6000.3.31f1 | SDF text rendering for the HUD and menus | Unity Companion License |
| Liberation Sans (Regular) | as bundled in TMP Essential Resources | Fallback glyphs for the TMP default font asset | SIL OFL 1.1 (`Fonts/LiberationSans - OFL.txt`) |
| Poly Haven textures `aerial_grass_rock`, `marble_01`, `wood_table_001`, `coast_sand_rocks_02` (1k diffuse and normal) and HDRI `kloofendal_48d_partly_cloudy_puresky` (1k) | downloaded 2026-12-31 | Ground, domino, path and sky of the realistic look (`Assets/Art/PolyHaven`) | CC0 1.0 |
| KayKit Medieval Hexagon Pack 1.0 by Kay Lousberg (73 FBX models and one texture atlas) | 1.0, downloaded 2026-12-31 | Trees, rocks, landmark buildings and construction stages of the realistic look (`Assets/Resources/KayKit`) | CC0 1.0 (`Assets/Art/KayKit/LICENSE.txt`) |

Platform prerequisites:

| Component | Exact version | Role | License location |
|---|---|---|---|
| .NET SDK, including the `NETCore.App` and `AspNetCore.App` shared frameworks | 10.0.403 | Build and runtime | `C:\Program Files\dotnet\LICENSE.txt`, `C:\Program Files\dotnet\ThirdPartyNotices.txt` |
| Microsoft Edge | 158.0.4370.61 | Browser runtime for the local UI | Installed image |
| Windows PowerShell | 5.1.26100.9711 | Local scripts | Installed OS image |
| Node.js and npm | 20 LTS on CI, 26.13.1 local | Dev-only lint/typecheck gate and G0 Tumble simulator | Installed image |
| Unity Editor + Hub + CLI | 6000.3.31f1 / 4.0.4 / 1.4.0 | Dev-only G0 Unity greybox project and verification | Installed on build machine; Unity license terms |
| Android Studio + Android SDK/emulator | 2026.2.3.7 / cmdline-tools 13114758 / emulator 37.3.10 + legacy 27.2.9 | Dev-only Android build/emulator validation | Installed on build machine; Android SDK license terms |

Last reviewed: 2026-12-31 (TextMeshPro essential resources added; Unity G0 greybox template packages added; Node.js also runs the G0 Tumble simulator). Keep this table in step with
`scripts\approval-inventory.ps1` and `tools/web/package-lock.json`.
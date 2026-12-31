# Deployment runbook: package, install, upgrade, rollback (Phase 6)

Status: prepared for the Phase 6 Internal Shared Pilot (spec 14, "deployment package and rollback"), 2026-12-08. The release mechanics work the same on this machine and on a later network host; the host itself (internal DNS, certificate, authentication, database) is a separate, approval-gated track. Decision record: [ADR-0012](adr/0012-deployment-package-and-rollback.md).

Everything here is offline and uses only the approved components: the .NET SDK 10.0.403 (to package) or its shared runtime `Microsoft.AspNetCore.App` 10.0.x (to run), and Windows PowerShell 5.1 built-ins. No package, service, scheduler entry or network source is involved.

## 1. Overview

```text
build machine (repository)                         target machine (deployment root, e.g. D:\DominoRush)
scripts\package-release.ps1                        scripts\install-release.ps1 -Package <zip> -DeployRoot <dir>
  dotnet publish -> releases\.artifacts               verify -> unpack -> stop -> backup -> switch -> start -> health
  releases\DominoRush-<version>\  (+ .zip)          scripts\rollback-release.ps1 [-RestoreData]
  release-manifest.json: SHA-256 of every file     scripts\start-release.ps1, scripts\stop-release.ps1
```

| Script | Purpose |
|---|---|
| `scripts\package-release.ps1 [-Version x.y.z] [-Output releases] [-Force]` | Offline publish and package with a SHA-256 manifest and a zip |
| `scripts\install-release.ps1 -Package <zip or folder> -DeployRoot <dir> [-Port 5080] [-DataDirectory <dir>] [-HealthTimeoutSeconds 30] [-ExpectedManifestSha256 <sha256>]` | First install and upgrade, with automatic rollback |
| `scripts\rollback-release.ps1 -DeployRoot <dir> [-RestoreData] [-HealthTimeoutSeconds 30]` | Back to the version before the last install |
| `scripts\start-release.ps1 -DeployRoot <dir> [-HealthTimeoutSeconds 30]` | Start the current version (idempotent) |
| `scripts\stop-release.ps1 -DeployRoot <dir>` | Stop the managed server (idempotent, verified PID only) |
| `scripts\release-launch.ps1`, `scripts\release-common.ps1` | Internal helpers of the scripts above |

The package, install, rollback, start and stop scripts print one final `PASS` or `FAIL` line and exit 0 or 1. The install, rollback, start and stop scripts take `<DeployRoot>\.deploy.lock`, so two of them never change one deployment at the same time.

## 2. Package (build machine)

```powershell
# Version from <Version> in Directory.Build.props (the single source of truth), or -Version to override it.
powershell -ExecutionPolicy Bypass -File scripts\package-release.ps1 [-Version 1.2.0] [-Output releases]
```

- `dotnet publish -c Release -p:Version=<version> -p:UseAppHost=false --artifacts-path releases\.artifacts`, framework-dependent, offline (`scripts\offline-env.ps1`). It never writes `src\*\bin\Release` or `bin\Debug`, so it runs next to a running local server.
- `releases\DominoRush-<version>\` and `releases\DominoRush-<version>.zip` contain:

  | Path | Content |
  |---|---|
  | `app\` | `DominoRush.Server.dll` and the project assemblies (`.dll`, `.pdb`), `deps.json`, `runtimeconfig.json`. No apphost `.exe`, no `web.config` |
  | `config\` | `game-config.v*.json` and `game-config.schema.json`, never `config\dev` |
  | `wwwroot\` | The web client, never `wwwroot\dev` (a deployment never runs the dev sandbox) |
  | `scripts\` | install, rollback, start, stop, `release-launch.ps1`, `release-common.ps1`, `backup-data.ps1`, `restore-data.ps1` |
  | `deployment.md`, `THIRD_PARTY_NOTICES.md` | This runbook and the notices |
  | `release-manifest.json` | `product`, `version`, `createdAt` (UTC), `sdkVersion`, `source`, `entryPoint`, `runtimeFrameworks`, `dataFormats` (newest player and run schema the build reads) and every file with `bytes` and `sha256` |

- The script runs `DominoRush.Server.dll --version` and refuses the package unless the binary reports exactly the package version. The same version string comes back from `GET /api/v1/health` after every start.
- One version number names one build: packaging an existing version is refused unless `-Force` is given, and an install refuses a version whose folder exists with other files.
- The output prints `Manifest SHA-256: <hash>`. Record it with the release (ticket, mail, change record) and pass it to the install as `-ExpectedManifestSha256`: the manifest has no signature, so this out-of-band value is what detects a package whose files and manifest were both replaced.
- `-AppDirectory <built server folder>` packages an existing build instead of publishing (the deployment specs use it). `-Version` must then equal the version that binary reports.
- `releases\` is gitignored and excluded from the URL scan and the approval inventory (it holds published binaries).

## 3. Deployment root (target machine)

```text
<DeployRoot>\
  current.json                       current version, previous version, pre-upgrade backup, port, data directory, history
  server.pid.json                    PID file: PID, process start time, version, port, app path, log files
  .deploy.lock                       held while a release script changes the deployment
  versions\<version>\                unpacked packages (app, config, wwwroot, scripts, release-manifest.json)
  backups\pre-<version>-<timestamp>\ backup-data.ps1 copies taken before each install (backup-manifest.json)
  logs\deploy.log                    every step of every release script, UTC timestamps
  logs\server-<version>-<timestamp>.out.log / .err.log   output of each server start
  data\                              player data (default; -DataDirectory at the first install)
  data.before-restore-<timestamp>\   data replaced by a restore (never deleted automatically)
```

The scripts can be run from the repository or from any unpacked package (`<DeployRoot>\versions\<version>\scripts\`); they always take `-DeployRoot`. The data directory and the port are recorded in `current.json` at the first install and reused afterwards.

The server is `dotnet.exe <DeployRoot>\versions\<version>\app\DominoRush.Server.dll --port <port> --data <data> --config <version>\config --webroot <version>\wwwroot`. It runs in host mode `LocalPrototype`: Kestrel on loopback only, so it serves the game at `http://localhost:5080/` (or the `-Port` given) on the machine itself. Serving other machines needs the `InternalShared` approvals (spec 8.5, 11.4) and is not configured by these scripts.

## 4. First install and upgrade

```powershell
powershell -ExecutionPolicy Bypass -File scripts\install-release.ps1 -Package releases\DominoRush-1.2.0.zip -DeployRoot D:\DominoRush -ExpectedManifestSha256 <sha256>
```

1. **Verify.** Nothing is written before the whole package verified: the zip entries are compared with the manifest inside the archive (missing, extra or resized files, absolute or `..` paths) and every entry's SHA-256 is computed from the archive; a folder package is hashed in place before it is copied. Any problem refuses the package; nothing changes.
2. **Unpack** to `versions\<version>`. A copy already installed with exactly the manifest's files is reused after its files are verified; another build with the same version is refused. The data formats in the manifest are checked against the data: a version older than the data's player or run schema is refused here (downgrade protection).
3. **Stop** the running server of this deployment, only after the PID is verified (section 7).
4. **Back up** the data with `backup-data.ps1` to `backups\pre-<version>-<timestamp>`, with the server stopped, so the copy is quiescent and is exactly the data the previous version left. A first install backs up the empty data directory, which keeps the rule below uniform.
5. **Switch** `current.json`: `current` = new version, `previous` = the old one, `preUpgradeBackup` = the backup.
6. **Start** the new version in the background and **health-check** it (section 5); its files are verified against the manifest right before the start. `PASS` means `GET /api/v1/health` answered `status: ok` with exactly the package version within `-HealthTimeoutSeconds`.

If step 6 fails, the install rolls itself back and exits 1:

- the new version is stopped and `current.json` switched back;
- the data rule of section 8 decides whether the pre-upgrade backup is restored;
- the previous version is started again if it was running before the install (a stopped deployment stays stopped);
- the output names the reason (with the last lines of the server output), what happened to the data and which version is running.

The failed version stays in `versions\` for diagnosis; installing the same package again reuses it.

## 5. Health check

`GET /api/v1/health` (every host mode, also the dev sandbox), for example `http://localhost:5080/api/v1/health`:

```json
{ "status": "ok", "version": "1.2.0", "configVersion": "v11", "startedAt": "2026-12-08T10:15:00.1234567+00:00" }
```

- `version` is the product version (`AssemblyInformationalVersion`, from `Directory.Build.props` or `-p:Version`); `configVersion` the active game config; `startedAt` the server start in UTC.
- No player data, no paths, no host details. `Cache-Control: no-store` and every security header of the API; any other method is `405` with `Allow: GET`.
- By hand: `Invoke-RestMethod http://localhost:5080/api/v1/health`.

## 6. Start and stop

```powershell
powershell -ExecutionPolicy Bypass -File scripts\stop-release.ps1  -DeployRoot D:\DominoRush
powershell -ExecutionPolicy Bypass -File scripts\start-release.ps1 -DeployRoot D:\DominoRush
```

- **Start** verifies `versions\<current>` against its manifest (a changed, missing or extra file refuses the start), checks the data formats, that no other server holds the data directory's `.server.lock` and that the port is free, then starts and health-checks. A healthy server of the current version is left running (`PASS ... already running`).
- **Stop** ends only a verified server (section 7) and removes the PID file. Nothing running, or a PID file whose process has exited, is success.
- The server is ended with `Stop-Process`. Its writes are crash-safe by design (atomic replace of `state.json`, immutable runs, delete-on-close `.server.lock`, torn audit lines tolerated: ADR-0002, REPO-01, AUD-04), so a stop never leaves a half-written player file; an in-flight request is retried by the client with its idempotency key.
- The server is started through `release-launch.ps1`, which the Windows shell starts without handle inheritance; the server's output goes to `logs\`, and a caller whose output is piped (a log file, `Tee-Object`, a build job) is never kept waiting.

## 7. Process identity (never stopping a foreign process)

A PID file alone is never trusted. Before a stop the scripts require all of:

1. the process still exists and its start time equals the one recorded in `server.pid.json` when it was started (a reused PID belongs to another process: the PID file is then stale and removed, the process is left alone);
2. its executable is `dotnet.exe`, and its first argument is the recorded `DominoRush.Server.dll` inside `<DeployRoot>\versions\` (command line read with `Get-CimInstance Win32_Process`).

Anything else (another program, a server of another deployment or of the repository, a process whose command line cannot be read) is **refused**: the script exits 1, names the PID and the reason, and keeps the PID file for the operator. Install, rollback and start refuse to continue in that case.

## 8. Data rule (schema migrations are one-way)

A build reads every older player and run schema and migrates a file when it next writes it; an older build refuses newer files (`UnsupportedSchemaVersionException`, never overwritten). Therefore:

| Situation | What happens to `data\` |
|---|---|
| Upgrade | Kept; the new version migrates files as it writes them. The pre-upgrade backup holds the data as the previous version left it. |
| Automatic rollback (install health check failed) | Compared with the pre-upgrade backup (`backup-manifest.json`; the lock and `*.tmp` skipped). **Unchanged: kept as it is. Changed in any way: the backup is restored**, because the failed version may have written files in a format the previous version cannot read. The replaced data is kept as `data.before-restore-<timestamp>`. |
| Manual rollback without `-RestoreData` | Kept, with the progress made since the upgrade, if the previous version can read it. If the newer version already migrated the player files or runs to a schema the previous version does not read (checked against `dataFormats` in its manifest), the rollback is **refused, nothing changes**, and the output says that `-RestoreData` is required. A warning names config versions that started sequences use but the previous version does not ship. |
| Manual rollback with `-RestoreData` | The pre-upgrade backup is restored (verified against its SHA-256 manifest by `restore-data.ps1`). Progress made with the newer version is not in it; the replaced data is kept as `data.before-restore-<timestamp>`, never deleted. |
| Install of an older version (downgrade) | Refused when the data's schemas are newer than the package reads. |

## 9. Rollback

```powershell
powershell -ExecutionPolicy Bypass -File scripts\rollback-release.ps1 -DeployRoot D:\DominoRush [-RestoreData]
```

- Switches `current` back to `previous`, verifies its files, stops the running server (verified), optionally restores the pre-upgrade backup, starts the previous version and health-checks it.
- One rollback per install: afterwards `previous` is empty. To go forward again, install the newer package again (its folder in `versions\` is reused).
- If the previous version fails its health check, the newer version is made current and started again, and the script exits 1.

## 10. Logs and records

- `logs\deploy.log`: every step of every release script with a UTC timestamp and the action (`install`, `rollback`, `start`, `stop`).
- `logs\server-<version>-<timestamp>.out.log` and `.err.log`: the server output of one start (the console log of ASP.NET Core and the storage warnings).
- `current.json`: the last 100 installs and rollbacks in `history` (time, action, version, from, result, detail).
- Nothing is pruned automatically. Remove old `logs\`, `backups\pre-*` and `data.before-restore-*` by hand when they are no longer needed; backups contain the random key and all player files, so keep them like `data\`.

## 11. Unattended operation

- A per-user Startup shortcut starts the release at logon without admin rights:
  `powershell -ExecutionPolicy Bypass -File scripts\install-autostart.ps1 -DeployRoot D:\DominoRush` (or `-Source`).
  It runs `start-release.ps1` from the version folder that is current when you install the shortcut; run the command
  again before you delete that folder. Remove it with `scripts\uninstall-autostart.ps1`. It runs in the user session, so a reboot or logoff still stops it.
- A real Windows Service or a Task Scheduler task at boot needs admin rights, a locked service account and a choice of
  service host. Those remain external operational choices; the Startup shortcut is the tested no-admin path.

## 11a. Signed packages

`scripts\package-release.ps1 -SignThumbprint <40 hex>` signs every app DLL before the manifest is built.
The package carries `scripts\verify-signatures.ps1`; run it against `versions\<version>\app`
to check the publisher, or pass `-ExpectedPublisherThumbprint <40 hex>` to `install-release.ps1` and
the install verifies every managed file's signer before anything is written: a foreign or unsigned
file refuses the package and nothing changes. The manifest SHA-256 still pins the package. A real
code-signing certificate and timestamp service are external, so the publisher check stays optional
until a certificate is approved.

## 12. Troubleshooting

| Message | Meaning and action |
|---|---|
| `package refused: ... does not match its release manifest` | The zip or folder was changed, truncated or extended after packaging. Copy it again from the release location and compare its `Manifest SHA-256`. |
| `versions\X already exists with other content` | Another build was packaged with the same version. Package the new build with a new `-Version`. |
| `refusing to stop PID N: ...` | The PID file names a process that is not this deployment's server. Check the process; delete `server.pid.json` only if it is stale. |
| `another server is using the data directory` | A server outside these scripts (for example `run-server.cmd` with the same `-DataDirectory`) holds `.server.lock`. Stop it first. |
| `port N is in use` | Another program listens on the port. Stop it, or install again with `-Port`. |
| `restoring the data is required` | The newer version migrated the player files. Rerun the rollback with `-RestoreData`. |
| `the server reports version 'A' instead of 'B'` | The binary is not the build the manifest names. Repackage. |
| `the server process exited during start-up` | See the `.err.log`/`.out.log` lines printed with it (for example an invalid config or an unreadable player file). |

## 13. Specs

| Spec | Proves |
|---|---|
| API-10 | Health response fields, no player data, start time from the server clock, `no-store`, security headers, `405` with `Allow: GET`, in every host mode; the version is `<Version>` of `Directory.Build.props` |
| DEP-01 | A package of a built server: manifest complete and correct, zip equal to the folder, no `config\dev` or `wwwroot\dev`, the release scripts, binary version and data formats; changed, extra, missing, unsafe and unreadable packages, a folder without its files and a wrong `-ExpectedManifestSha256` are refused before anything is written |
| DEP-02 | First install with the expected manifest hash: health on the package version, PID file, logs, history, PLACE/TOPPLE/replay over HTTP; stop and start idempotent; a changed installed file refuses the start |
| DEP-03 | A failed health check rolls back automatically: unchanged data kept byte for byte, data the failed version wrote restored from the pre-upgrade backup and kept aside, the previous version healthy |
| DEP-04 | Stop and start refuse foreign PIDs (another program, another deployment's server, a server outside the deployment root) and leave them running; PID files of exited or reused processes are removed |
| DEP-05 | Upgrade from a package folder keeps the data and takes a quiescent pre-upgrade backup; rollback without `-RestoreData` keeps the progress; reinstalling rolls forward; a rollback onto migrated player files is refused with the `-RestoreData` explanation; `-RestoreData` restores the backup and keeps the replaced data |
| DEP-06 | A real offline `dotnet publish`: build output only under `.artifacts`, nothing written under `src\*\bin` or `obj`, no apphost, the binary reports the package version, manifest and zip complete (runs in the background from DEP-01 on) |



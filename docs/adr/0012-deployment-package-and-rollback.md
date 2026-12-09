# ADR-0012: Deployment package, install and rollback

- Status: Accepted (2026-12-08)
- Context: Phase 6 (spec 14) needs a deployment package and a rollback for the internal pilot. The pilot runs on this machine now and on a network host later; the host itself (organisational DNS, certificate, authentication, database) is approval-gated and decided elsewhere, so the release mechanics must not depend on it. Constraints: offline and dependency-free (the approved .NET SDK 10.0.403 and its shared runtime, Windows PowerShell 5.1 built-ins); player data lives in `data\` with one-way schema migrations (a newer build migrates files when it writes them, an older build refuses newer files); a developer's running servers keep `bin\Release` and `bin\Debug` locked; a Windows Service host needs a package that is not approved.

## Decision

1. **One product version.** `<Version>` in `Directory.Build.props` (0.6.0) is the only source; `scripts\package-release.ps1` overrides it with `-p:Version=`. `IncludeSourceRevisionInInformationalVersion=false` keeps `AssemblyInformationalVersion` equal to the package version. The server reports it in `GET /api/v1/health` and prints it with `DominoRush.Server --version`, together with the newest player and run schema it reads (`PlayerDocument.CurrentSchemaVersion`, `ToppleRun.CurrentSchemaVersion`); that command touches no data.
2. **Health endpoint.** `GET /api/v1/health` in every host mode answers `{status, version, configVersion, startedAt}`: build identity and liveness only, no player data, no file read, `no-store` and the API's security headers, `405` with `Allow: GET` for other methods. A deployment is healthy only if it answers `status: ok` with exactly the package version, which proves that the process on the port is the build that was installed.
3. **Package.** `dotnet publish -c Release -p:UseAppHost=false --artifacts-path <Output>\.artifacts`, framework-dependent, offline; never the projects' `bin\` or `obj\`. The package holds `app\` (the server assemblies, no apphost, no `web.config`), `config\` (installed configs and the schema, never `config\dev`), `wwwroot\` (never `wwwroot\dev`), `scripts\` (the release scripts with backup and restore), the runbook and the notices, and `release-manifest.json`: product, version, UTC creation time, SDK version, runtime frameworks, data formats and every file with its size and SHA-256. The zip uses forward-slash entry names (`System.IO.Compression`; Windows PowerShell 5.1's `Compress-Archive` writes backslashes). The script refuses a binary that reports another version, and one version number names exactly one build. `-AppDirectory` packages an existing build (used by the specs).
4. **Integrity.** Every file is verified against the manifest before anything is written: zip entries are hashed from the archive, a folder package in place; missing, extra, changed files and unsafe paths refuse the package. Each installed version is verified again before every start. The manifest is not signed: its SHA-256, printed by the packager, is recorded with the release and pinned with `-ExpectedManifestSha256`, which defeats a package whose files and manifest were both replaced. Authenticode signing needs an approved certificate (`PENDING`).
5. **Side-by-side versions and a pointer.** `<DeployRoot>\versions\<version>\` per version, `current.json` with `current`, `previous`, `preUpgradeBackup`, port, data directory and the last 100 installs and rollbacks, replaced atomically. Symbolic links or junctions are not used (privileges, deletion semantics). `.deploy.lock` serialises the release scripts.
6. **Install sequence.** Verify, unpack, stop the running server (verified, decision 8), back up the stopped data with `backup-data.ps1` to `backups\pre-<version>-<timestamp>`, switch `current.json`, start in the background, health-check. A first install backs up the empty data directory, so the failure handling below has no special case.
7. **Data rule.** Migrations are one-way, so data is never handed to a build that may not read it, and never thrown away:
   - automatic rollback after a failed health check: the data is compared with the pre-upgrade backup; unchanged data is kept, changed data is replaced by the backup (`restore-data.ps1`; the replaced directory is kept as `data.before-restore-<timestamp>`);
   - manual rollback: the data is kept, with the progress made since the upgrade, unless the newer version migrated the player files or runs to a schema the previous version's manifest says it cannot read; then the rollback is refused, changing nothing, and the output says that `-RestoreData` is required; `-RestoreData` restores the pre-upgrade backup;
   - install of a version older than the data's schemas is refused.
8. **Process identity.** A PID file alone is never trusted. A process is stopped only if its start time equals the one recorded when it was started (no PID reuse) and its command line, read with `Get-CimInstance Win32_Process`, is `dotnet.exe` with the recorded `DominoRush.Server.dll` inside `<DeployRoot>\versions\` as the first argument. Anything else is refused and left running; a PID file whose process exited is removed.
9. **Background start without inherited handles.** `release-launch.ps1` is started through the Windows shell (`Start-Process` without redirection), so it inherits no handle of the caller, and starts the server hidden with its output in `logs\`. Started directly with redirected output, the server would inherit the caller's pipe handles and keep a piped caller (a spec runner, `Tee-Object`, a build log) waiting until it exits.
10. **Stop.** `Stop-Process`. Persistence is crash-safe by design (atomic replace, immutable runs, delete-on-close `.server.lock`, torn audit lines tolerated), so no shutdown endpoint is added (it would be new attack surface); in-flight requests are retried by the client with their idempotency keys.
11. **Unattended operation.** Not implemented. Windows Service hosting needs `Microsoft.Extensions.Hosting.WindowsServices` (`PENDING`); a Task Scheduler task or an `sc.exe` registration also need approval. The pilot is started and stopped with `start-release.ps1` and `stop-release.ps1`.

## Alternatives considered

| Alternative | Why not |
|---|---|
| Self-contained publish | Bundles a runtime per version outside the machine's approved, serviced runtime |
| One app folder overwritten in place | No rollback; files locked while the server runs |
| Restoring the backup on every rollback | Loses the progress made since the upgrade without need |
| Graceful stop through an HTTP shutdown endpoint or console control events | New attack surface, or native interop that Windows PowerShell 5.1 has no built-in for |
| `Compress-Archive` | Backslash entry names in Windows PowerShell 5.1 |

## Consequences

- One command installs, upgrades or rolls back a deployment; every step is logged in `logs\deploy.log` and `current.json`, and a failed install leaves the previous version running on data it can read.
- The release mechanics are independent of the host; a network host adds `InternalShared` controls (TLS, authentication, firewall, service account) on top.
- On a machine with on-access scanning, unpacking a version takes seconds (the scanner reads every new script and module); starts verify every installed file.
- Specs: API-10 (health), DEP-01 (package, refusals), DEP-02 (first install, start, stop), DEP-03 (automatic rollback), DEP-04 (foreign processes), DEP-05 (upgrade, manual rollback), DEP-06 (real publish). Runbook: [docs/deployment.md](../deployment.md).

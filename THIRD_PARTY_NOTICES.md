# Third-party notices

No third-party code, package, font, image, icon, audio or other asset is included in or redistributed by this repository.

The project builds and runs on platform components that are prerequisites of the target machine and are not redistributed here:

| Component | Exact version | Role | License location |
|---|---|---|---|
| .NET SDK, including the `Microsoft.NETCore.App` and `Microsoft.AspNetCore.App` 10.0.14 shared frameworks | 10.0.403 | Build and runtime | `C:\Program Files\dotnet\LICENSE.txt`, `C:\Program Files\dotnet\ThirdPartyNotices.txt` |
| Microsoft Edge | 158.0.4370.61 | Browser runtime for the local UI | Installed image |
| Windows PowerShell | 5.1.26100.9711 | Local scripts | Installed OS image |

This file must list every approved third-party component that is later added, with its exact version, copyright notice, license text or location and required attribution. The data must match `LICENSE_AND_APPROVALS.md` and the output of `scripts\approval-inventory.ps1`.

Last reviewed: 2026-12-08 (Phase 5 final review). Unchanged: the audit ledger, backups and reports use only the components above (SHA-256 of the .NET SDK, Windows PowerShell built-ins).

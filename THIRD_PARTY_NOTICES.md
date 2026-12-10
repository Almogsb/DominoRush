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

The licenses are bundled with each NuGet package in the local package cache; the release package carries
`runtimes/win-x64/native/e_sqlite3.dll` for the optional SQLite store. PostgreSQL itself is an external service
and is not redistributed.

Platform prerequisites:

| Component | Exact version | Role | License location |
|---|---|---|---|
| .NET SDK, including the `NETCore.App` and `AspNetCore.App` shared frameworks | 10.0.403 | Build and runtime | `C:\Program Files\dotnet\LICENSE.txt`, `C:\Program Files\dotnet\ThirdPartyNotices.txt` |
| Microsoft Edge | 158.0.4370.61 | Browser runtime for the local UI | Installed image |
| Windows PowerShell | 5.1.26100.9711 | Local scripts | Installed OS image |

Last reviewed: 2026-12-09 (SQLite/PostgreSQL stores and DPAPI key protection added). Keep this table in step with
`scripts\approval-inventory.ps1`.
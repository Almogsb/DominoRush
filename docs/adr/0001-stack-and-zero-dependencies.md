# ADR-0001: Approved .NET SDK only, zero third-party dependencies

- Status: Accepted (2026-12-07)
- Context: The environment is offline. Every package, tool, font, image and service needs an exact-version `APPROVED` register row. The local machine has .NET SDK 10.0.403 and 9.0.310, Node.js 24.18.0 and Python 3.14.6. @Almog-Yamin_GLOBALEN attested that .NET SDK 10.0.403, Microsoft Edge 158.0.4370.61 and Windows PowerShell 5.1 are APPROVED. The formal evidence reference is still to be attached.

## Decision

- Build everything with .NET SDK 10.0.403 (`net10.0`) and its bundled shared frameworks: ASP.NET Core for HTTP and static files, System.Text.Json, and System.Security.Cryptography.
- Pin the SDK in `global.json` with `rollForward: disable`. A different SDK needs a new approval.
- Use no NuGet package. `NuGet.config` clears every inherited source, audit source and fallback folder. `Directory.Build.props` fails the build on any `PackageReference` and disables NuGet audit, which would query feeds.
- Replace unapproved libraries with small built-in implementations:
  - JSON Schema subset validator instead of a schema library.
  - Dependency-free spec runner instead of a test framework.
  - Canvas 2D and the system font stack instead of UI, font or icon packages.
- Do not use Node.js, npm or Python. They stay `NOT_REQUESTED` in the register.

## Consequences

- Build and tests need no network. `scripts/offline-check.ps1` proves restore resolved zero packages from zero sources.
- The spec runner and schema validator are project code that must be maintained.
- Upgrading the SDK is a deliberate, approval-gated change to `global.json` and the register.

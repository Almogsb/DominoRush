# ADR-0026: Signed release packages

Status: accepted, 2026-12-09.

## Context

A release package is a zip of managed DLLs, config, the web client and scripts. The manifest pins every
SHA-256 and `install-release.ps1 -ExpectedManifestSha256` pins the manifest, but neither proves who built
the package. A code-signing certificate adds publisher authenticity and tamper evidence.

## Decision

- `scripts\sign-package.ps1` signs every `*.dll` in the packaged app with an Authenticode certificate
  from `CurrentUser\My`; `scripts\verify-signatures.ps1` checks the signer thumbprint of every file.
- `scripts\package-release.ps1 -SignThumbprint <40 hex>` signs the app **before** the manifest is
  built, so each hash covers the signed bytes. The package carries `verify-signatures.ps1` for the
  operator.
- `SIGN-01` creates a code-signing certificate, signs a copy of the server DLL, verifies it, and
  proves a tampered DLL is refused. `DEP-07` proves `install-release.ps1 -ExpectedPublisherThumbprint`
  refuses a package signed by another publisher or an unsigned one before anything is written.
- `[EXT]`: the organisation's code-signing certificate and timestamp service. A self-signed
  certificate is only a test: it proves the mechanism, not a trusted publisher.

## Consequences

- A package built with `-SignThumbprint` has a signed app and a manifest that covers the signatures.
- The installer pins the manifest with `-ExpectedManifestSha256` and can verify the publisher with
  `-ExpectedPublisherThumbprint`, which checks every managed file through `verify-signatures.ps1`
  before the package is unpacked; the operator can also run that script by hand.
- The release workflow remains unsigned in CI until the real certificate is available; the package
  workflow accepts the thumbprint from an operator.

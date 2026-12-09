# Status

**2026-12-09** - repository baseline imported to GitHub; full suite green on the available runtime.

## Verified now

| Check | Result |
|---|---|
| Release build (`dotnet build DominoRush.slnx -c Release`) | succeeded, 0 warnings, 0 errors |
| Spec suite (`DominoRush.SpecRunner`) | **214 / 214 passed** |
| Runtime URL/CDN/font scan | 277 text files, 0 violations |
| Approval inventory | 3 passed, 2 failed (environment drift, see below) |
| History | initial commit on `main`, 281 files |

The build and suite were run in a throwaway copy with `global.json` temporarily set to the installed
SDK 10.0.115, because the approved 10.0.403 is not installed on this machine. The repository keeps
the approved pin. See issue #1.

## Open blockers

- **Build environment (P0, #1):** approved .NET SDK 10.0.403 and Windows PowerShell
  5.1.26100.9711 are not present here (10.0.115 and 5.1.19041.7844 are). `approval-inventory.ps1`
  fails until this is restored or the register is updated through approval.
- **Phase 6 approvals (P1, #8-#13):** database adapter, identity provider, DNS/TLS, internal host,
  unattended service and signed packages are all `PENDING` in `LICENSE_AND_APPROVALS.md`.
- **Open decisions (P1, #14-#15):** B-13 and the balance pass need the product owner.
- **Out of scope until reopened (#16-#18):** groups/social, splitter, events.
- **Public production (#19):** legal, privacy and hosting are not started.

## Next actions

1. Restore the approved SDK/PowerShell image and run `scripts\offline-check.ps1` end to end (#1).
2. Add the self-hosted verification workflow (#2).
3. Package the release candidate once M2 evidence items close (#5-#7).

## What changed

## Why

Closes #

## Verification

- [ ] `scripts\approval-inventory.ps1`
- [ ] `scripts\scan-urls.ps1`
- [ ] `dotnet build DominoRush.slnx -c Release --disable-build-servers`
- [ ] `DominoRush.SpecRunner` (full suite)

Record the results and any spec IDs added or changed.

## Checklist

- [ ] No new package, asset or external service without an `APPROVED` register row.
- [ ] A released config version was not edited in place; a balance change is a new `game-config.vN.json`.
- [ ] New behavior has a spec; determinism, idempotency and audit rules still hold.
- [ ] `STATUS.md` updated if the project state changed.

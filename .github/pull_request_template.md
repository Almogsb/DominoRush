## What changed

## Why

Closes #

Lane: L0 / L1 / L2 / L3 / L4 / L5 / L6 / L7 (see `docs/parallel/OWNERSHIP.md`)

## Contract impact

- [ ] No wire/API/config contract change.
- [ ] Contract change: update `contracts/` and run `scripts\check-api-contract.ps1` in this PR.
- [ ] Config change is a new `game-config.vN.json` (v9/v10 are frozen); or a new schema version.

Feature flag (name, default, owner, kill switch) if the change crosses a gate:

## Verification

- [ ] `scripts\approval-inventory.ps1`
- [ ] `scripts\generate-doc-facts.ps1 -Check -FailOnDrift`
- [ ] `scripts\check-api-contract.ps1`
- [ ] `npm ci --prefix tools\web` (once) and `scripts\check-web.ps1` (add `scripts\check-a11y.ps1` for UI changes)
- [ ] `scripts\check-postgres.ps1` for repository or store changes
- [ ] `scripts\scan-urls.ps1`
- [ ] `dotnet build DominoRush.slnx -c Release --disable-build-servers`
- [ ] `DominoRush.SpecRunner` (full suite)

Record the results and any spec IDs added or changed. A red run on a busy tree is not evidence; note
the tree state and re-run when quiescent.

## Checklist

- [ ] The change touches only this lane's paths; a cross-lane edit is recorded in `docs/parallel/AMENDMENTS.md`.
- [ ] No new package, asset or external service without a `THIRD_PARTY_NOTICES.md` entry.
- [ ] A released config version was not edited in place; a balance change is a new `game-config.vN.json`.
- [ ] New behavior has a spec; determinism, idempotency, revision and audit rules still hold.
- [ ] No secret, player data, backup or `.env` file is included.
- [ ] `STATUS.md` updated if the project state changed (current counts are generated, not typed).

## Evidence for a gate

If this PR is part of a gate, link the evidence row it fills in `docs/parallel/gates/GN.md` and name
the command, the result and the date.

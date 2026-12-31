# Canary rollout and rollback (WP4.5x)

The Wave 1-4 shape is a single VPS, so a "canary" is a staged exposure of one build: pilot -> internal -> a
small share -> all. The gates below are the ones in `deploy/observability/domino-alerts.yml`; a stage that
breaches them stops the rollout.

## Release steps

1. Build the package: `scripts\package-release.ps1 -Version <semver>`.
2. Sign and verify it: `scripts\sign-package.ps1`, `scripts\verify-signatures.ps1`, and the expected thumbprint.
3. Install on the pilot host: `scripts\install-release.ps1 -Package <zip> -ExpectedManifestSha256 <sha>`.
4. Start and check: `scripts\start-release.ps1`; `GET /api/v1/health` and `/health/ready`.
5. Play one PLACE/TOPPLE, run `admin/audit/verify`, and watch `/metrics?format=json` p95s.

## Exposure ladder

| Stage | Exposure | Minimum dwell | Proceed only if |
|---|---|---|---|
| Pilot | 5082 pilot mode, named testers | 1 h | no 5xx, readiness 1, both p95s under budget |
| Internal | internal users | 24 h | 5xx <= 1%, no P1, audit emits no gaps |
| 5% | 5% of new sessions | 24 h | error budget healthy, `domino_trace_slow_total` normal |
| 25% | 25% | 24 h | no regression in PLACE/TOPPLE p95 |
| 50% | 50% | 12 h | alerts quiet, support volume normal |
| 100% | all | - | gate evidence recorded |

A binary rollout is compatible with the config freeze: ship a new `config/game-config.vN.json` first, prove it
on pilot, then the binary. A released config version is never edited.

## Stop criteria

Stop and roll back when any holds:

- `DominoApiErrorBudgetBurn` fires for ten minutes.
- `DominoNotReady` fires for five minutes, or readiness fails on the pilot.
- A currency or audit mismatch is detected (`AUD-01..09` fail, or the verifier reports a gap).
- Two or more P1 incidents, or one P0, attributable to the release.

## Rollback commands

```powershell
# Tuple in the deployment root: the previous version directory and the current one.
.\scripts\stop-release.ps1 -Root <deployment-root>
.\scripts\rollback-release.ps1 -Root <deployment-root>
.\scripts\start-release.ps1 -Root <deployment-root>
```

- `rollback-release.ps1` restores the previous **package**, not player data.
- Player data changed by the failed version is kept aside; restoring it needs `-RestoreData` and a backup
  taken **before** the failed start. Read the script output before passing that flag.
- If the release migrated the schema, do not start the old binary on the new data; restore the pre-upgrade
  backup with `-RestoreData`.
- Stop/start scripts refuse a PID that is not this deployment's own server (`DEP-04`).

## Drill checklist (fill in at the gate)

- [ ] Backup id and manifest hash recorded.
- [ ] Pilot install, health, ready, one PLACE/TOPPLE, audit verify.
- [ ] Forced degraded readiness (`DOMINORUSH_READY_MIN_FREE_MB` huge) pages, then clears.
- [ ] Rollback executed and the previous version serves traffic.
- [ ] Data kept aside and the restore decision recorded.
- [ ] Actual dwell times and alert names in the gate bundle. A plan is not a drill.

# Incident response (WP4.4x)

This is the operating procedure for the single-VPS deployment. It is a procedure, not a record of a drill:
no drill result is claimed here. Record drills in the gate bundle.

## Severities

| Severity | Meaning | First response | Update cadence |
|---|---|---|---|
| P0 | Players cannot play or data/currency is wrong or exposed | 15 min | Every 30 min |
| P1 | A core path is degraded for many players (login, PLACE, TOPPLE, purchase) | 30 min | Hourly |
| P2 | A feature is broken for some players with a workaround | 4 h | Daily |
| P3 | Cosmetic, documentation or single-player issue | Next business day | At resolution |

## First 15 minutes

1. Name an incident lead and a scribe. One person changes production; everyone else observes.
2. Capture the start time (UTC), the release version, the active config version and the affected hosts.
3. Read the alerts and the runbook anchors in `docs/observability-runbook.md`:
   - Metrics missing -> `#metrics-missing`
   - 5xx burn -> `#api-error-budget`
   - p95 burn -> `#slo-burn`
   - slow spans -> `#slow-spans`
   - readiness -> `#readiness`
4. Check `GET /api/v1/health` and `GET /api/v1/health/ready` on each mode; `status=degraded` names the failing check.
5. Check `GET /metrics?format=json` for the route p95s, the 5xx split and `traces.recentSlow[]`.
6. Decide: contain (disable a feature/route), roll back (`docs/operations/canary-and-rollback.md`) or fix forward.
7. Open a channel and post the first update with what is known, what is not, and the next update time.

## Evidence rules

- Collect correlation ids from responses and matching server log lines.
- Never copy a request body, access token, cookie, idempotency key or player identifier into a ticket or chat.
- For a currency or audit issue, preserve the data directory and the audit file before any restart; use
  `scripts\backup-data.ps1` (file) or `scripts\backup-postgres.ps1`.
- Record exact commands and their output; a screenshot alone is not evidence.

## Rollback decision

Roll back when all of these hold:

- The incident started with the current release or config, and the previous release is known good.
- The rollback path is proven for this installation (`docs/operations/canary-and-rollback.md`).
- A data migration is either absent or reversible with `-RestoreData`; otherwise stop and fix forward.
- The player impact of rolling back is lower than the impact of staying.

## Communication

- State: investigating / contained / monitoring / resolved.
- Give the player-facing impact, not internals.
- Do not promise a refund or compensation in the incident channel; support owns that (`support-sla.md`).

## Post-incident review

Within five business days, write: timeline (UTC), impact (players, duration, currency), root cause, what
detected it, what slowed the response, and actions with owners and dates. Link the alert, the runbook anchor
and the failing check. Add a finding to `docs/parallel/FINDINGS.md` when an action is not closed immediately.

## Authority

Only the on-call lead may restart or roll back production. A second person confirms the target version and
the backup id. The program owner is informed for P0/P1 within the first hour.

# Observability runbook (O1, WP4.2x)

The game server exposes bounded operations data and no player, subject, query or body content:

| Signal | Where | Notes |
|---|---|---|
| Request counters and latency histogram | `GET /metrics` (Prometheus text) | route templates, status classes; loopback or `DOMINORUSH_METRICS_TOKEN` |
| SLO snapshot and trace correlation | `GET /metrics?format=json` | `routes` with p95 and budget; `traces` with span counts and the slow ring |
| Deep readiness | `GET /api/v1/health/ready` | config, player store and disk; 503 when degraded; `OPS-01` |
| Liveness | `GET /api/v1/health` | build version and active config only |
| Alerts | `deploy/observability/domino-alerts.yml` | Prometheus rule file |
| Dashboard | `deploy/observability/domino-dashboard.json` | Grafana dashboard using only `domino_` metrics |

SLOs (also in the snapshot):

- Bootstrap p95 <= 500 ms.
- Other API p95 <= 200 ms.
- API 5xx ratio <= 1% over ten minutes.
- Readiness must stay `1`; a degraded probe pages after five minutes.

## Metrics missing

`absent(domino_http_requests_total)` for five minutes means the scrape is failing, not that the server is idle.

1. `GET http://<host>/api/v1/health` and `GET http://<host>/metrics` from the scrape network.
2. If `/metrics` answers 404, either the scrape peer is not loopback or `DOMINORUSH_METRICS_TOKEN` is set and the bearer token is missing.
3. Check the server log for a start failure or a host-filter rejection.
4. Confirm the scrape target and the process, then silence the alert with the incident id.

## API error budget

`DominoApiErrorBudgetBurn` fires above 1% 5xx for ten minutes.

1. In the dashboard, split `domino_http_requests_total{status="5xx"}` by `route`.
2. `GET /api/v1/health/ready`: a degraded readiness answer means config, store or disk; follow **Readiness**.
3. For 5xx on one route, capture the correlation id from the response and the server log line; never copy a request body or identity into the ticket.
4. Roll back with `scripts/rollback-release.ps1` when the error started with a release and the rollback drill is green; otherwise follow the incident process.

## SLO burn

`DominoBootstrapP95Burn` and `DominoApiP95Burn` compare the histogram p95 to its budget.

1. Confirm the p95 in `GET /metrics?format=json` (`routes[].p95Ms`, `budgetMs`, `met`).
2. Check `PLAY` and `LOAD` spec output from the last CI run for a regression.
3. Check disk, PostgreSQL latency and host CPU; a saturated store raises every route.
4. If the burn is isolated to one route, use the slow-span ring (below) to find the shape of the request.

## Slow spans

`DominoSlowSpans` fires when more than 50 requests exceed 250 ms in ten minutes. The in-process ring keeps the last 20:

- `GET /metrics?format=json` -> `traces.recentSlow[]` with `route`, `status`, `elapsedMs`, `traceId`.
- The ring never contains a query value, a player id or a body; use `traceId` to find the matching log line.

## Readiness

`DominoNotReady` fires when `domino_ready == 0` for five minutes.

1. `GET /api/v1/health/ready` for the failing check: `config`, `store` or `disk`.
2. `config`: the active config failed to load; check the config directory and the server start log.
3. `store`: the player store threw; for PostgreSQL check connectivity and migrations, for file check the data directory and lock.
4. `disk`: free space is below `DOMINORUSH_READY_MIN_FREE_MB` (default 50 MB); free space before restarting.
5. Readiness is a probe, not a restart trigger; a restart may lose an in-flight idempotent commit.

## Drill (run before a gate claims O1)

1. Start the server (`scripts/start-local.ps1` or a release install).
2. Generate traffic: `scripts/check-postgres.ps1` or `LOAD-01` from the spec runner.
3. Probe `GET /api/v1/health/ready` and `GET /metrics?format=json`; record the readiness answer and the p95s.
4. Force a degraded answer with `DOMINORUSH_READY_MIN_FREE_MB=999999999`, confirm 503 and `domino_ready 0`, then unset it and confirm 200.
5. Load `deploy/observability/domino-alerts.yml` into the Prometheus that scrapes the host and confirm `DominoNotReady` fires while the forced-degraded window lasts.
6. Record the drill date, the alert names and the observed durations in the gate bundle. A file alone is not a drill.

## Boundaries

- Metrics and traces are local and operator-gated; they are never exposed to a player session.
- No external analytics or crash vendor is called from the server; DEC-08 keeps that behind same-origin proxies at G3.
- A new metric label must stay a route template or a status class; ids, query values or free text are refused in review.

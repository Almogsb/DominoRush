# Cost model (WP4.5x)

Every number here is a labelled **assumption** for planning, not a quote or a bill. Replace the unit costs with
the real invoice at each gate; the formulas and the review stay valid.

## Infrastructure today

| Line | Current shape | Fixed monthly assumption |
|---|---|---|
| Compute | One VPS, 4 vCPU / 8 GB, SSD | $48 |
| Database | PostgreSQL on the same host (or a managed small instance at G4) | $0 now, $25 assumption later |
| Object storage | Backups, 50 GB | $5 |
| CDN / edge | Not used in v1; Caddy behind the proxy | $0 now, $20 assumption at 2.0 |
| TLS / DNS | Certificate + domain | $2 |
| Signing | Local certificate; no store fees yet | $0 (external store fees later) |
| Observability | Local Prometheus/Grafana on the same host | $0 |

## Unit assumptions

- `DAU` = daily active players; `CCU_peak` = peak concurrent players.
- `actions_per_session` = PLACE + TOPPLE per session, assumed **45** for a 3-minute session at 6 s per action.
- `requests_per_action` = 2 (bootstrap is amortized; assume 1.2 for planning).
- `kb_per_request` = 3 KB application bytes plus headers.
- `egress_per_dau_mb` = `actions_per_session x requests_per_action x kb_per_request / 1024` + static shell,
  assumed **2.5 MB**.
- `storage_per_player_mb` = state + runs + audit, assumed **0.3 MB** growing 0.05 MB per run.

## Formulas

```
monthly_compute   = fixed_compute
monthly_db        = fixed_db
monthly_egress    = DAU x egress_per_dau_mb x 30 x $/GB / 1024
monthly_storage   = DAU x storage_per_player_mb / 1024 x $/GB-month
cost_per_dau       = (compute + db + egress + storage + fixed_other) / DAU
cost_per_1k_dau    = cost_per_dau x 1000
```

## Planning table

Using the assumptions above and a $0.09/GB egress rate:

| DAU | Compute | DB | Egress | Storage | Total / month | Cost per 1k DAU |
|---:|---:|---:|---:|---:|---:|---:|
| 1,000 | $48 | $0 | $7 | $0.02 | $57 | $57 |
| 10,000 | $48 | $0 | $68 | $0.15 | $121 | $12 |
| 50,000 | $96 | $25 | $338 | $0.75 | $470 | $9 |
| 100,000 | $192 | $50 | $675 | $1.50 | $931 | $9 |

Assumptions change the result: doubling `actions_per_session` doubles egress; a managed database with HA
can exceed the compute line. Recompute with the real invoice before a launch decision.

## Review

1. Monthly: compare the invoice to this model; explain any line above 20% variance.
2. At each gate: re-check `LOAD-01`, the p95s and the egress per DAU.
3. Set an alert when projected month-end cost exceeds **1.5x** the approved budget for two consecutive days.
4. Keep a 20% headroom for retries, logs and backups; never plan to the exact fixed cost.

## Boundary

No cost claim here is evidence of measured spend. The measured figure arrives with the first real invoice at
R4; record it in the gate bundle.

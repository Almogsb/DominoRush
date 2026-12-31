# Support and service levels (WP4.5x)

This is the target for the soft launch (R4/R5). It is not a live commitment until a support channel, on-call
rotation and store listing exist; those are external inputs tracked as V5.

## Channels and hours

| Channel | Hours | Use |
|---|---|---|
| In-app help (static) | 24/7 | Known issues, FAQ, how to report |
| Support inbox | 09:00-21:00 UTC, 7 days | Account, purchase and gameplay issues |
| Status page | 24/7 | Planned maintenance and active incidents |
| Security contact | 24/7 | Vulnerability reports; never ask for a password or token |

## Targets

| Severity | Example | First response | Resolution target |
|---|---|---|---|
| P0 | Cannot play, currency loss, data exposure | 15 min | Mitigation 4 h; fix 24 h |
| P1 | Login or purchase broken for many | 30 min | Workaround 8 h; fix 48 h |
| P2 | A feature broken for some players | 4 h | 5 business days |
| P3 | Cosmetic or single-player issue | Next business day | Next patch |

Targets are measured from the first human acknowledgement in the support tool.

## Purchases and refunds

- Real-money purchases are external (App Store / Google Play) and the stores own refunds until the commerce
  backend exists in 2.0. Never promise a specific refund in chat.
- For a missing entitlement, collect the store order id, the platform, the time (with timezone) and the
  in-game player id. Do not collect a receipt file in chat; send a secure upload link when one exists.
- Currency corrections are made only from an audited admin path and only after the ledger is backed up.

## Evidence we may request

- Player id, platform, app version, active config version (from the About/Health surface), time with timezone.
- The error correlation id shown in the error message.
- Screenshots that do not show a token, cookie, email or payment data.

We never ask for a password, one-time code, full card number, access token or the contents of the data
directory.

## Escalation

1. Support lead for anything that might be P0/P1.
2. On-call engineer via the incident process (`docs/operations/incident-response.md`).
3. Program owner for store, legal or refund policy decisions.

## Reporting

Weekly: volume by severity, first-response compliance, top three issues, refunds and currency corrections.
Monthly: SLA misses with causes, and whether the targets should change for the next gate.

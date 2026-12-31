# Restore drill

Run: 2026-12-16 10:47:55 UTC

| Item | Result |
|---|---|
| Restored server | healthy on port 5094, config v15 |
| Deep readiness | ready (config=True, store=True, disk=True) |
| Backup | 20261216-124735 in 6.87 s |
| Restore | 8.57 s |
| Server start | 2.04 s |
| RTO (backup + restore + start) | 20.69 s |
| Files verified | 202 of 202, no extras |
| Source | C:\DominoRush\DominoRush_Copilot_Pack\data |
| Verdict | PASS |

This is a restore and load drill on a copy of the data. It is not a failover or RPO/RTO proof for a
second host; the off-host failover and the 10k ladder remain open (WP4.3x).

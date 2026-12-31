# Gate GN: <name>

Status: not passed | passed
Date: YYYY-MM-DD
Wave: WN
Phase: RN
Owner: <program lead / lane owner>
Reviewer: <name or initial>

Copy this file to `docs/parallel/gates/GN.md` and fill every row. A gate is an evidence bundle, not a
meeting. Text alone never passes a gate.

## 1. Required evidence

Every row names the command or artifact, the observed result and the owner. "Reviewed" is not
evidence.

| Area | Command or artifact | Result | Owner |
|---|---|---|---|
| Standard (written rule) | <path> | <present / missing> | |
| Automated check (CI) | <script or workflow> | <pass / fail / absent> | |
| Dashboard or drill (production-like proof) | <dashboard URL, drill log, load run> | <observed> | |
| Named owner | <person / role> | <recorded> | |
| Health score | `powershell -File scripts\sync-dashboard.ps1 -ValidateOnly` | <dimensions + overall + band> | |
| Truth step | `project-state.json` evidence vs `docs\parallel\generated\FACTS.md` and this gate file | <match / drift recorded> | |
| Preview artifact | <live URL or dated screenshot set + manifest> | <captured-at, sha256, server URL> | |
| Preview review | `<three acceptance conditions>` | <score hierarchy readable in 5 s; no 360 px clipping; RTL order + LTR numbers correct> | <reviewer> |

The four-row rule is the definition of a 10 in `docs/dashboard/HEALTH_SCORE.md`: written standard,
automated check, dashboard or drill, named owner. A gate that cannot fill all four for its claim has
not passed.

## 2. Preview artifact (required)

No gate passes on text alone. Attach one of:

- a live URL (local development: `http://localhost:5081/`, `http://localhost:5081/dev/`,
  `http://localhost:5080/`, `http://localhost:5082/`, `http://localhost:5086/` for the dashboard), or
- a dated screenshot set produced by `scripts/preview-shots.ps1` with its
  `preview-<stamp>.json` manifest.

Manifest fields to paste:

| Field | Value |
|---|---|
| Captured at | <timestamp from the manifest> |
| Server URL / mode | <base URL and mode recorded at capture time; no cross-origin probing> |
| Config version | <from the manifest> |
| Set name | `preview-<stamp>` |
| Screens | <count and names> |
| SHA-256 | <manifest file hash> |
| Reviewed by | <name> on <date> |

Emulated widths are a proxy for feel. Real-hardware review (touch, haptics, 60 fps) is required from
G1. A set captured before a material UI change is stale evidence and must be re-captured.

## 3. Health snapshot

| Dimension | Score | GA threshold | Meets |
|---|---:|---:|---|
| Market Readiness | | 7.5 | |
| Code Quality | | 7.5 | |
| Development Velocity | | 7.5 | |
| Operational Readiness | | 7.5 | |
| **Overall** | | **8.5** | |
| Band | | - | |

Caps applied: <none / open P0 caps dimension at 6.0 and overall at 5.0 / missing gate evidence caps
dimension at 8.0>.

## 4. Blockers

| Blocker | Evidence | Owner | Unblocks when |
|---|---|---|---|
| | | | |

A red check blocks the gate even when its cause is another lane; record the blocker rather than
lowering a score.

## 5. Sign-off

- Program owner:
- Contract owner (G0):
- Security (G1+):
- Performance/accessibility (G2+):
- Dashboard review (score + preview artifact):

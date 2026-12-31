# Gates

A gate is an evidence bundle, not a meeting. No gate passes on a document alone.

## Rule

1. Every row names the command, the date and the observed result. "Reviewed" is not evidence.
2. A red check blocks the gate, even if the cause is another lane. The gate records the blocker.
3. The program owner, the security owner (GB-2) and the performance owner (GB-3) sign G1 and later.
   G0 needs the program owner and the contract owner.
4. A gate file is append-only for evidence; a later run adds a row, it does not rewrite history.
5. An exception needs an ADR and an expiry date; a permanent exception is not allowed.
6. Every gate records a truth step: `project-state.json` evidence is compared with
   `docs\parallel\generated\FACTS.md` and the gate file; drift is recorded, never lowered into a score.

## Template

```markdown
# Gate GN: <name>

Status: not passed | passed
Date: YYYY-MM-DD
Wave: WN

## Required evidence

| Area | Command or artifact | Result | Owner |
|---|---|---|---|
| ... | ... | ... | ... |

## Blockers

| Blocker | Evidence | Owner | Unblocks when |
|---|---|---|---|

## Sign-off

- Program owner:
- Contract owner (G0):
- Security (G1+):
- Performance/accessibility (G2+):
```

## Gates

| Gate | Wave | Minimum evidence |
|---|---|---|
| DG0 | W0 | Dashboard truth: no stale finding, every gap mapped in `FINDINGS.md`, generated counts, `sync-dashboard -ValidateOnly` green, owner signature |
| G0 | W0 | Generated counts, no open X-xx, contract pack v1 approved, ownership map signed, baseline checks green |
| G1 | W1 | AUTH-09..14 green, installable PWA, contract CI, updated threat model, staging up |
| G2 | W2 | Playwright guest/FTUE/purchase/social, receipt idempotency, a11y/visual baselines, p95 evidence |
| G3 | W3 | Economy simulation, sandbox purchases, red-team pass, store review dry run, budgets met |
| G4 | W4 | Staged rollout, TestFlight, 10k CCU ladder, restore/DR drill, cost dashboard |
| G5 | W4 | SLO/error budget review, cost per DAU/CCU, horizontal scale proven |

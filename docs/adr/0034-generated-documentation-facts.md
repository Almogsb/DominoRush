# ADR-0034: Generated documentation facts are the single source of truth for counts

Status: accepted, 2026-12-14.

## Context

The same facts were published with different values: `STATUS.md` said 228/228 and 229/229,
`docs/ROADMAP.md` said 222/222, `AGENTS.md` and `docs/PROJECT_TRACKING.md` said 229/229, while the
suite currently has 238 specs. The browser presentation suite was documented as 27 cases when the
file had 31, then 32. Hand-maintained counts drift because every count lives in prose and nothing
fails when it changes.

## Decision

1. `scripts/generate-doc-facts.ps1` derives the facts from source: distinct `[Spec("...")]`
   attributes, `spec(...)` browser cases, the active config (the same ordering
   `FileGameConfigProvider` uses), installed configs and ADRs.
2. It writes `docs/parallel/generated/FACTS.md` with a machine-readable JSON block. That file is
   generated; it is never edited by hand.
3. `-Check` reports a stale facts file and any current-count claim that disagrees with the suite.
   Historical statements ("v1.1.0 shipped with ...") are exempt by wording; current claims are not.
4. `-Check -FailOnDrift` is the gate/CI form. It is wired into the gate evidence first and into
   `scripts/offline-check.ps1` only after the current drift is cleared, so the check is not added
   while it would immediately fail on files owned by another lane.
5. `STATUS.md` and `docs/ROADMAP.md` are updated by L0 at gates with the generated count, matching
   the existing `DOC-01` spec.

## Consequences

- A count can only be wrong in one place; the check names the file and line that drifted.
- Adding a spec changes the generated number, so the docs gate fails until the gate owner refreshes
  the two current-count statements. That is intended.
- The tool is deliberately source-derived and needs no build, so it runs before the suite and can be
  used by the docs bot in any lane.

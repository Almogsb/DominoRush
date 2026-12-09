# ADR-0002: TOPPLE commit protocol: immutable run file first, atomic state replace as commit point

- Status: Accepted (2026-12-07)
- Context: TOPPLE must compute the full outcome before the client sees it, save it with its timeline, grant rewards exactly once, and reset the sequence only after the grant. The prototype uses local JSON files, not a database, so there is no multi-file transaction.

## Decision

1. Resolve the outcome in memory: ledger, Mystery results, timeline and outcome hash.
2. Write `runs/{runId}.json` with the atomic writer. The file is immutable; overwriting is refused.
3. Write `state.json` with the atomic writer as the **single commit point**. That one write credits the wallet, consumes the sequence, creates the new empty sequence, appends `{runId, outcomeHash}` to the history and stores the idempotency record.
4. Serve replays only for run ids present in the committed history, and verify the stored hash on read.

## Consequences

| Failure point | Result |
|---|---|
| Before step 2 completes | Nothing persisted. A retry computes a new run. |
| Between steps 2 and 3 | An orphan run file exists. The history does not reference it, so it is never served and grants nothing (REPO-05). A retry commits a new run. |
| After step 3 | Committed. A retry with the same key finds the idempotency record and returns the stored run byte for byte (TOP-03, SCN-02). |

Torn writes cannot reach `state.json`, because only the rename replaces it (REPO-01, TOP-07).

A future database adapter must keep the same contract inside one transaction.

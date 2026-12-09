# ADR-0003: Idempotency window and rejected intents

- Status: Accepted for Phase 1 (2026-12-07). Needs product-owner confirmation; both points are one-line policy changes if a different behavior is wanted.
- Context: Spec section 5.3 requires that a retry with the same key and payload returns the same response and that the same key with a different payload returns `409`. Section 2.1 requires that PLACE without turns is rejected without any state change. Idempotency records live in `state.json` and are written in the same atomic write as the mutation they describe.

## Decision

1. **Bounded window.** The newest 500 records are kept (`GameOptions.IdempotencyRetention`). Inside the window, a retry returns the stored PLACE response or the stored TOPPLE run, byte for byte.
2. **Safety outside the window.** A late retry carries its original `expectedRevision`. Revisions only increase, so the revision check refuses it with `409 RevisionConflict`, and nothing is ever applied twice (PLACE-08).
3. **Rejections are not recorded.** Validation errors, conflicts, no turns, and an empty or full sequence change nothing, including the idempotency log. Re-sending the same key later re-evaluates the intent. If it now succeeds (for example after a turn regenerated), it is applied exactly once and recorded.

## Consequences

- `state.json` stays small (bounded log), and "no turns → no state change" holds literally (PLACE-02 checks the file byte for byte).
- After a lost `4xx` response, a same-key retry may produce a different answer than the lost one. That retry still has at most one effect. The UI never retries a `4xx`; it resynchronizes from `/bootstrap` instead.
- Alternative, if strict replay of rejections is preferred: store rejection records too (gameplay state still unchanged) and relax PLACE-02 to compare gameplay fields only.

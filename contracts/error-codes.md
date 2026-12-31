# Error code registry (CTR-02, v1)

Every failure is an `ErrorEnvelope`:

```json
{ "error": { "code": "RevisionConflict", "message": "…", "correlationId": "…", "details": null } }
```

`code` is a stable string. Clients switch on `code` and HTTP status, never on `message`.
`correlationId` is the same value as the `X-Correlation-Id` response header; it is the only
thing to quote in a report. A 5xx never carries an exception, stack trace or internal identifier.

## HTTP status mapping

| Status | Meaning | Codes |
|---|---|---|
| 400 | Malformed request or intent | `ValidationFailed` |
| 401 | Missing or invalid identity | challenge only (no JSON body requirement) |
| 404 | Not found for this player, or not mapped in this host mode | `NotFound` |
| 405 | Known path, other method; `Allow` lists the methods | `MethodNotAllowed` |
| 409 | Revision or idempotency conflict; nothing changed | `RevisionConflict`, `IdempotencyKeyConflict`, `SequenceConflict` |
| 415 | Body is not `application/json` (UTF-8) | `UnsupportedMediaType` |
| 422 | A game rule refused the intent; nothing changed | see below |
| 429 | Rate limited; `Retry-After` is present | structured 429 from the limiter |
| 500 | Unexpected error; internals are logged, not returned | `InternalError` |

## Codes

| Code | Status | Retryable | Meaning |
|---|---|---|---|
| `ValidationFailed` | 400 | no (fix the request) | Malformed JSON, wrong type, missing required field, unknown field, oversized body. |
| `UnsupportedMediaType` | 415 | no | `Content-Type` is not `application/json` with UTF-8. |
| `NotFound` | 404 | no | Unknown endpoint, or a run/session that is not the requesting player's. |
| `RevisionConflict` | 409 | yes, after reload | `expectedRevision` is stale; reload state and re-decide. |
| `IdempotencyKeyConflict` | 409 | no | The same key was used with a different body. |
| `SequenceConflict` | 409 | yes, after reload | The sequence changed since the intent was prepared. |
| `NoTurnsAvailable` | 422 | later | PLACE needs a turn and the wallet is empty. |
| `SequenceEmpty` | 422 | no | TOPPLE on an empty sequence. |
| `SequenceFull` | 422 | no | The technical sequence bound is reached. |
| `NoEligibleStone` | 422 | no | The config has no stone drawable at this level. |
| `ConfigVersionUnavailable` | 422 | no | The sequence's stamped config version is not installed. |
| `NotEnoughCharge` | 422 | later | A Charge purchase costs more than the player has. |
| `CapacityAtMaximum` | 422 | no | Capacity is already at the configured maximum. |
| `SequenceNotEmpty` | 422 | no | The Legacy loadout can change only while the sequence is empty. |
| `FeatureUnavailable` | 422 | no | The active config does not define the requested feature. |
| `NotEnoughCurrency` | 422 | later | The wallet holds fewer Coins or Gems than the intent costs. |
| `AlreadyClaimed` | 422 | no | A once-per-period reward was already claimed. |
| `NotReady` | 422 | later | The reward or action is not available yet. |
| `LimitReached` | 422 | no | A level, count or cap is already at its configured maximum. |
| `NoAttackCharge` | 422 | later | Starting an attack needs a stored attack charge. |
| `NoEligibleTarget` | 422 | later | No eligible attack target is available now. |
| `NoRivals` | 422 | later | The attack rival list is empty or no rival is eligible. |
| `ConsentRequired` | 422 | no | Product analytics needs the player's analytics consent. |
| `SessionClosed` | 422 | no | The attack session is already resolved or expired. |
| `InvalidTiming` | 422 | no | A tap no human could produce (too fast, after timeout, or later than the server saw). |
| `MethodNotAllowed` | 405 | no | Fallback for a known path with another method; `Allow` is set. Not a `GameErrorCode`. |
| `InternalError` | 500 | maybe, same key | Unexpected server error; quote `correlationId`. Not a `GameErrorCode`. |

## Rules

1. Additive only: a new code may be added; an existing code never changes meaning or status.
2. A client that sees an unknown code treats it as non-retryable unless the status is 409/429/5xx.
3. Any mutation that returns an error changed nothing. A retry uses the same `Idempotency-Key` and body.
4. `409` and `429` are the only statuses where a client may retry the same intent without a business decision;
   a stale revision needs a fresh bootstrap first.
5. The source of truth for the enum is `src/DominoRush.Domain/Errors.cs`; the status mapping is
   `src/DominoRush.Server/Http/ApiResults.cs` (`ApiResults.StatusFor`). `scripts/check-api-contract.ps1`
   fails when a code is missing from this file.

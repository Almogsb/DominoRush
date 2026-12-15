# Contracts

Contract-first interface pack owned by L0. Freezes at **G0**; after that a change is a versioned event,
not a quiet edit (ADR-0040).

| File | Contents | Status |
|---|---|---|
| `http-api.md` | Human contract: origin, identity, idempotency, revision, limits, every route and intent field, error envelope, auth surface | **frozen v1** |
| `api.openapi.yaml` | OpenAPI 3.1 for the same route set; typed requests, error envelope, additive read models | **frozen v1** |
| `error-codes.md` | Stable code registry, HTTP status mapping, retryability | **frozen v1** |
| `api-routes.txt` | Generated `METHOD /path` inventory | generated |

## Verify

```powershell
powershell -ExecutionPolicy Bypass -File scripts\check-api-contract.ps1
```

The check extracts the routes from the mapped endpoints in `src/DominoRush.Server/Http/*.cs`,
compares them with `api-routes.txt`, `api.openapi.yaml` and `http-api.md`, and confirms every
`GameErrorCode` is in the registry. After an intended route change:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\check-api-contract.ps1 -Update
```

then update the OpenAPI file and the human table in the same commit.

## Rules

1. The server is authoritative. A request carries an intent; the server decides stones, rewards,
   outcomes and balances.
2. Every mutation is idempotent (`Idempotency-Key`) and revision checked (`expectedRevision`).
3. A player id is never accepted from the request; identity resolves the player.
4. Error codes are additive only; an existing code never changes meaning or status.
5. A breaking change is `/api/v2` plus a generated-client version bump; additive fields stay in v1.
6. No external origin: same-origin only, CORS never granted, every `/api` response `no-store`.

## Open PX-03 work

- Type the deep read models (`BootstrapResponse`, `ToppleResponse`, progression, timeline).
- Generate the JavaScript client and add contract tests (CTR-01/CTR-02).
- Add ETag/`If-Match` and pagination for the attack log and leaderboard.
- Make `GET /api/v1/bootstrap` safe or idempotent under cookie auth before the BFF session (G-12).

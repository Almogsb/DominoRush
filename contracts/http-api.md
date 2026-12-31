# HTTP API contract (CTR-01, v1)

Status: **frozen v1** (G0, 2026-12-15). The route set below is extracted from the mapped endpoints by
`scripts/check-api-contract.ps1`; CI fails when the code and this table disagree. The OpenAPI file
`contracts/api.openapi.yaml` carries the same 43 routes (39 `/api/v1` plus 4 `/auth`) and the typed
request schemas. Deep response objects still reference the server types in
`src/DominoRush.Application/Contracts.cs`; typing them is additive and does not change the route set.

## Global rules

| Rule | Contract |
|---|---|
| Origin | Same origin only. CORS is never granted; the CSP is self-only. |
| Cache | Every `/api` response is `no-store`. |
| Identity | The server resolves the player from the request. A player id in a path, query or body is never accepted. `local` mode needs nothing; `dev-users` uses `X-Dev-User` (1-32 lower-case letters/digits/`-`/`_`, loopback only); `jwt` uses `Authorization: Bearer <access token>`. |
| Content type | Requests with a body send `application/json` (UTF-8). Bodies are flat allowlisted objects: an unknown or duplicate field is a `400`, not ignored. |
| Size | Intent bodies are at most 1 KiB; the admin config document is at most 256 KiB. Kestrel rejects oversized headers (431), URLs (414) and bodies (400, never 500). |
| Idempotency | Every mutation requires exactly one `Idempotency-Key` header. A retry with the same key and body returns the stored answer; the same key with a different body is a `409 IdempotencyKeyConflict`. Keys are per player and retained for a bounded window (500 by default). |
| Revision | Every mutation carries `expectedRevision` (int64) from the last state the client saw. A stale revision is a `409 RevisionConflict` and changes nothing. |
| Animation | `animationMode` is presentation only. `NORMAL`, `FAST` and `SKIP` produce the same outcome and the same hash. |
| Errors | `ErrorEnvelope` with a stable code; see `contracts/error-codes.md`. `X-Correlation-Id` is on every response. |
| Methods | A known path with another method is `405` with `Allow`. An unknown `/api` path is `404`. |
| Versioning | Path version is `/api/v1`. A breaking change is `/api/v2`; additive fields and new endpoints stay in v1. |

## Authentication surface (BFF, `--auth oidc` only)

These are browser navigations and a logout POST, not `/api/v1` JSON routes. They are part of the
contract because the client, the CSP and the cookie policy depend on them (ADR-0035).

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `GET /auth/login` | optional `returnUrl` | `302` to the provider | Sets a protected, single-use transaction cookie (state, nonce, PKCE verifier); `404` when the mode is not oidc. |
| `GET /auth/callback` | `code`, `state` | `302` to the game with the session cookie | A missing/mismatched state or a refused exchange redirects to `/?auth=failed` and sets no session. |
| `POST /auth/logout` | `X-CSRF-Token` | `302` to `/?auth=signed-out` | Revokes the session and clears the cookies; `403` on a missing/wrong token or no session. |
| `GET /auth/oidc.json` | none | public client settings | Issuer, audience, client id, scopes, redirect and endpoints; never a secret; `404` when unconfigured. |

The session is an opaque `HttpOnly`, `Secure`, `SameSite=Lax` cookie; every cookie-authenticated
mutation needs the matching `X-CSRF-Token`. No token, refresh token or subject is ever returned to the
page. Bearer and `X-Dev-User` remain for tooling and tests.

## Core

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `GET /api/v1/bootstrap` | none | `BootstrapResponse` | Creates the player on first use in shared modes (see G-12: this must become safe or idempotent under cookie auth). |
| `POST /api/v1/place` | `expectedRevision` | `PlaceResponse` | Costs exactly one turn, persists exactly one drawn stone. |
| `POST /api/v1/topple` | `expectedRevision`, `sequenceId`, `animationMode` | `ToppleResponse` | Free. Resolves the sequence exactly once and seals the outcome hash. |
| `GET /api/v1/topples/{runId}` | path `runId` | `ToppleResponse` | Only the requesting player's committed runs; anything else is `404`. |
| `POST /api/v1/upgrades/capacity` | `expectedRevision` | `ProgressionResponse` | Spends Charge for one capacity step. |
| `PUT /api/v1/legacy-loadout` | `expectedRevision`, `items` (max 16) | `ProgressionResponse` | Allowed only while the active sequence is empty. |
| `POST /api/v1/economy/gem-pack` | `expectedRevision`, `packId` | `GemPackResponse` | Applies the configured pack once per key; Coins never become Gems. |

## Battle and timing

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `POST /api/v1/attack/start` | `expectedRevision`, optional `revengeOf`, `zoneId`, `targetId` | attack session | Locks the charge and freezes the picked target, shields, zone and seed. |
| `POST /api/v1/attack/submit` | `expectedRevision`, `sessionId`, `tapMs` | attack result | The server judges timing; an impossible tap is `422 InvalidTiming`. |
| `GET /api/v1/attack/log` | none | attack log | The requesting player only. |

## Daily gift and notifications

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `POST /api/v1/daily/claim` | `expectedRevision` | daily result | At most once per server day; `422 AlreadyClaimed` after that. |
| `GET /api/v1/daily` | none | daily state | Read only. |
| `POST /api/v1/notifications/read` | `expectedRevision`, optional `notificationId` | notification state | Idempotent; no balance change. |
| `GET /api/v1/notifications` | none | inbox | Read only. |

## Machine and Empire

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `POST /api/v1/machine/upgrade` | `expectedRevision`, `trackId` | machine state | `422` when unaffordable or at the cap. |
| `GET /api/v1/machine` | none | machine state | Read only. |
| `POST /api/v1/empire/build` | `expectedRevision`, `buildingId` | empire state | `422 NotReady` before the tier, `422 LimitReached` at the cap. |
| `GET /api/v1/empire` | none | empire state | Read only. |

## Season

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `GET /api/v1/season/current` | none | season + leaderboard | Practice rivals appear only in single-player local mode. |
| `POST /api/v1/season/quest/claim` | `expectedRevision`, `questId` | season claim | Once per quest; `422 NotReady` / `422 AlreadyClaimed`. |
| `POST /api/v1/season/track/claim` | `expectedRevision`, `tier` (int64) | season claim | Once per tier. |
| `POST /api/v1/season/collection/claim` | `expectedRevision` | season claim | Once per completed collection. |
| `POST /api/v1/season/complete/claim` | `expectedRevision` | season claim | Once per season. |

## Health

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `GET /api/v1/health` | none | `HealthResponse` | Liveness, build version, active config version and start time only; no player data, no DB probe (G-26). |

## Local admin (never mapped on a shared host)

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `POST /api/v1/admin/config/validate` | optional config document | `ConfigValidationResponse` | Exists only with `--dev-admin` or `--dev`. |
| `GET /api/v1/admin/audit/verify` | none | audit report | Read only; never repairs. Exists only with `--dev-admin` or `--dev`. |

## Privacy and analytics (Domino Rush 2.0)

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `GET /api/v1/privacy` | none | `PrivacyResponse` | Both consent choices default off; the taxonomy version and retention are disclosed. |
| `POST /api/v1/privacy/consent` | `expectedRevision`, `analytics`, `personalization` | `PrivacyResponse` | Idempotent and revision checked; the change is audited. |
| `POST /api/v1/events` | `events[]` with `name`, `clientTimestampMs`, optional numeric `props[]` | `EventsResponse` | Refused with `ConsentRequired` until analytics consent; names are allow-listed and properties are numeric only. |

## Build and topple (Domino Rush 2.0, ADR-0043)

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `GET /api/v1/build/world` | none | `BuildWorldView` | Installed worlds, chapters, levels and committed stars. |
| `GET /api/v1/build/levels/{levelId}` | none | `BuildLevel` | The linted level schema: nodes, edges, budget, inventory, gem slots and 1-3 star goals. An unknown id is 404. |
| `GET /api/v1/build/leaderboard/{levelId}` | none | `BuildLeaderboardView` | Top ten best runs for the level, your rank and participant count; rival names are masked by the server. |
| `GET /api/v1/build/session/{levelId}` | none | `BuildSessionView` | The active build, or an empty revision-0 view; never creates state. |
| `POST /api/v1/build/place` | `expectedRevision`, `levelId`, `slot`, optional `stoneId`, `orientation`, `remove` | `BuildSessionView` | Places or removes one stone. Server validates slot, budget, inventory and orientation; stale revisions are 409 and the same key with another payload is 409. |
| `POST /api/v1/build/topple` | `expectedRevision`, `levelId` | `BuildToppleResponse` | Commits once: the server resolves the chain, stores the immutable run with its hash, pays stars and clears the session. Retries with the same key return the same run. |
| `POST /api/v1/build/daily/claim` | `expectedRevision` | `BuildDailyClaimResponse` | Claims the daily crown chest once per UTC day; the seven-day streak resets after a missed day and a retry with the same key grants nothing. |
| `POST /api/v1/build/shop/buy` | `expectedRevision`, `itemId` | `BuildShopBuyResponse` | Buys one board theme with crowns (or re-equips an owned one for free) and equips it. The price comes from `config/build/rewards.json`; too few crowns is `NotEnoughCurrency`, an unknown id is 404, and a retry with the same key pays nothing. |
| `POST /api/v1/telemetry/client-error` | `kind`, `route` | `ClientErrorReceipt` | Client error telemetry: both values must be in the allow-listed sets (`js-error`/`unhandled-rejection`/`fetch-error`/`stuck-run` and `preview`/`game`/`dev`/`other`) and no other field is accepted, so no message, stack or player id can reach `/metrics`; counts appear as `domino_client_errors_total{kind,route}`. |
| `GET /api/v1/build/league` | - | `BuildLeagueView` | The open weekly league for the current UTC ISO week: players ranked by weekly stars, then topples and gems, top ten with server-masked names, your rank and the participant count; a new ISO week starts an empty league. |
| `POST /api/v1/build/goals/claim` | `expectedRevision`, `goalId` | `BuildWeeklyClaimResponse` | Claims one completed weekly goal (stars, topples or gems earned in the current UTC ISO week) once for its crowns; incomplete is `NotReady`, already claimed is `AlreadyClaimed`, and the week's counters reset on a new ISO week. |
| `POST /api/v1/build/pass/claim` | `expectedRevision`, `tier` | `BuildPassClaimResponse` | Claims one earned free season-pass tier for its crowns and optional board theme (the theme becomes owned, not auto-equipped); an unearned tier is `NotReady`, an unknown or already-claimed tier is 404/`AlreadyClaimed`. |
| `POST /api/v1/build/ads/claim` | `expectedRevision`, `optIn` | `BuildAdClaimResponse` | One opt-in rewarded ad for cosmetic crowns; `optIn` must be true, the daily cap is enforced (`LimitReached`), the payout is idempotent and the cap resets on the next UTC day. |
| `GET /api/v1/build/replay/{runId}` | none | `BuildToppleResult` | The committed timeline. The server re-resolves it and refuses a tampered run. |

The session seed and run id are server-generated; the client never supplies them. `build/topple` is free and pays no
turn. A build session, committed run and stars live under the player's own `build` directory and survive a restart.


## Line, tower and attack (Domino Rush 2.0, config v15)

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `GET /api/v1/line` | none | `LineResponse` | The endless-line state; the server owns the stream seed. |
| `POST /api/v1/line/knock` | `expectedRevision`, optional `bet` (one of `line.bets`, default 1) | `LineKnockResponse` | One STRIKE: an xN bet costs N turns and reveals exactly ONE stone (plus its reactions), multiplying that stone's currency payouts by N; tokens, shields and line state are not multiplied. `line.bets` in every LineView lists the configured levels affordable with the current turns (grows with turns, shrinks when turns drop). Idempotent and revision checked. |
| `GET /api/v1/line/knocks/{knockId}` | none | `LineKnockResponse` | Replay from the player's own committed history; any other id is 404. |
| `GET /api/v1/tower` | none | `TowerResponse` | The owner's five-zone tower. |
| `POST /api/v1/tower/upgrade` | `expectedRevision`, `zoneId` | `TowerResponse` | Spend to upgrade one zone. Idempotent and revision checked. |
| `POST /api/v1/tower/repair` | `expectedRevision`, `zoneId` | `TowerResponse` | Repair one damaged zone. Idempotent and revision checked. |
| `POST /api/v1/tower/collect` | `expectedRevision` | `TowerResponse` | Collect accumulated rewards. Idempotent and revision checked. |
| `GET /api/v1/attack/rivals` | none | `RivalsResponse` | Real rivals first; labelled practice rivals fill in when no real rival is available. |

## Run (Domino Rush 2.0, config v13+)

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `POST /api/v1/run/stoke/start` | `expectedRevision` | `StokeStartResponse` | After 5 qualifying TOPPLEs and with a Spark; spends it, stores a server seed and returns the target and expiry. Idempotent and revision checked. |
| `POST /api/v1/run/stoke/resolve` | `expectedRevision`, `elapsedMs` | `StokeResolveResponse` | The server judges the tap: perfect/great/good/miss, Heat, spark refund, free placements, miss seal; a late tap resolves as expired. Idempotent and revision checked. |
| `POST /api/v1/run/blueprint/select` | `expectedRevision`, `cardId` | `BlueprintSelectResponse` | Only while the active sequence is empty; the card must be one of the three offers. Idempotent and revision checked. |
## Dev sandbox (mapped only with `--dev`)

| Method and path | Request | Success | Notes |
|---|---|---|---|
| `GET /api/v1/dev/state` | none | dev state | |
| `POST /api/v1/dev/analyze` | optional | odds analysis | |
| `POST /api/v1/dev/simulate` | optional | simulation | |
| `POST /api/v1/dev/incentive` | optional | incentive report | |
| `PUT /api/v1/dev/config` | config document | applied config | Validated first; the dev player restarts. |
| `POST /api/v1/dev/player/refill` | `expectedRevision` | player state | |
| `POST /api/v1/dev/player/grant-turns` | `expectedRevision`, `turns` | player state | |
| `POST /api/v1/dev/player/reset` | `expectedRevision` | player state | |
| `POST /api/v1/dev/player/place-many` | `expectedRevision`, `count` | player state | Uses the real draw and revision check. |
| `POST /api/v1/dev/player/grant-charge` | `expectedRevision`, `charge` | player state | |
| `POST /api/v1/dev/player/set-level` | `expectedRevision`, `level` | player state | |
| `POST /api/v1/dev/player/give-legacy` | `expectedRevision`, `itemId` | player state | |
| `POST /api/v1/dev/player/new-perfect-target` | `expectedRevision` | player state | |

## Reserved for PX-03

1. Type the deep response objects (`BootstrapResponse`, `ToppleResponse`, `ProgressionView`, timeline).
2. Add `ETag`/`If-Match` and pagination for the attack log and leaderboard.
3. Generate the JavaScript client from the OpenAPI file and add contract tests (CTR-01).
4. Add `Retry-After`, rate-limit headers and an explicit retryability table to the generated client.
5. Make `GET /api/v1/bootstrap` safe under cookie auth (G-12) before the BFF session lands.

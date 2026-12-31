# Security review: HTTP surface and server validation (Phase 5)

Date: 2026-12-08. Scope: `src/DominoRush.Server/ServerApp.cs`, `Http/SecurityHeaders.cs`, `Http/StrictJson.cs` (`SecurityHeaders`, `StrictJson`, `ApiResults`), `Http/GameEndpoints.cs`, `Http/DevEndpoints.cs` (read only), and the repository paths they reach. Method: code reading plus raw HTTP/1.1 requests against a running server (headers, every response kind, path spellings, limits), then specs for every guarantee. Threats and their controls are in [threat-model.md](threat-model.md).

## Findings

| Id | Severity | Finding | Change | Spec |
|---|---|---|---|---|
| F-01 | Low | A normal server served the dev panel's static files through other spellings of the path: `//dev/index.html`, `//dev/`, `/dev./index.html`, `/dev\index.html` and `/dev%5Cindex.html` answered 200. `HideDevPanelAsync` matched only the canonical `/dev` segment, while the physical file provider trims leading slashes and Windows path normalisation drops trailing dots and accepts backslashes. No dev API was reachable (it is not mapped), but it broke the "exists only with `--dev`" guarantee. | `HiddenDirectoryFileProvider` (in `Http/HiddenDirectoryFileProvider.cs`) serves the static files and default documents of a normal server and hides `wwwroot/dev` by the **resolved physical path**, so no URL spelling reaches it. `HideDevPanelAsync` stays for the canonical path. | SEC-03 |
| F-02 | Low | Requests rejected by host filtering (foreign `Host`, HTTP/1.0 without `Host`) got a 400 without CSP, `nosniff`, framing or correlation headers: ASP.NET Core inserts host filtering through its own startup filter, ahead of `app.Use(SecurityHeaders.ApplyAsync)`. | `SecurityHeadersStartupFilter`, registered first in `ServerApp.Build`, makes the header middleware the outermost one. | SEC-01 |
| F-03 | Low | A chunked or slow body above Kestrel's 256 KiB limit on `/admin/config/validate` or the dev config endpoints made `Request.Body.ReadAsync` throw `BadHttpRequestException`, which became a generic 500 with an error log entry. | `StrictJson.ReadBodyAsync` maps Kestrel's body limits to `400 ValidationFailed`. | SEC-04 |
| F-04 | Info | Any other method on an API path (`PUT /place`, `HEAD /bootstrap`, `OPTIONS` preflights) answered 404 through the API fallback, never 405. | The fallback answers `405 MethodNotAllowed` with an `Allow` header when a mapped endpoint matches the path (`ApiMethods.AllowedFor`), otherwise 404 as before. Preflights still get no `Access-Control-*` header. | SEC-02 |
| F-05 | Info | Kestrel request limits relied on framework defaults. | Pinned in `ServerApp`: request line 8 KiB, headers 32 KiB and 100 headers, body 256 KiB (unchanged values). | SEC-04 |
| F-06 | Accepted | Kestrel's own protocol errors (malformed request line, absolute-form authority that differs from `Host`, 414, 431) carry no security headers. | None possible: they are produced before any middleware; they have empty bodies and no content type. | SEC-04 (statuses) |
| F-07 | Accepted | `ASPNETCORE_*`/`DOTNET_*` environment variables and files next to the binary can change hosting behaviour (hosting startup assemblies, forwarded headers). | None: the local account is trusted in `LocalPrototype` (threat model G-09). Listen addresses, host filter and environment name are set in code. | - |
| F-08 | Info | No explicit `Origin`/`Sec-Fetch-Site` check for mutations. | None needed now: `Content-Type: application/json` and the custom `Idempotency-Key` header force a CORS preflight that is never granted. Add explicit CSRF checks together with cookie or token auth in `InternalShared` (threat model G-05). | SEC-02, API-02, API-03 |
| F-09 | Info | `state.json` keeps the whole topple history and up to 500 idempotency records with full PLACE responses: about 1 MB after 120 TOPPLEs with v2 previews; each commit reads it twice since the audit ledger (use case and audit). | None in Phase 5 (Domain/Application scope); measured in [performance-report.md](performance-report.md). | PERF-05 |
| F-10 | Low (recovery) | A missing or damaged `local-player.json` made the next start create a brand-new player; the stored progress stayed on disk but was no longer used. | `LocalPlayerRecovery` adopts the only stored player (keeps the damaged pointer as `.corrupt`) and refuses to start when several players exist. | BAK-03 |
| F-11 | Gap | The audit chain is unkeyed: it detects edits, removals and reordering, but not a complete, consistent rewrite of `audit.jsonl` and `state.json` by someone with write access to `data\`. | Documented (threat model G-07); `headHash` in the verify report can be noted elsewhere as an anchor. | AUD-03 |

## Verified without change

| Area | Result | Spec |
|---|---|---|
| Content Security Policy | `default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self'; font-src 'none'; connect-src 'self'; object-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'` on every response the application produces. No inline script or style in any shipped page (`SEC-08`); the transitional auth pages are deleted with the BFF (ADR-0035). No `innerHTML`, `eval` or `new Function` in the browser code. | API-05, SEC-01, SEC-08 |
| Other headers | `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Cross-Origin-Opener-Policy` and `Cross-Origin-Resource-Policy: same-origin`, `Permissions-Policy` denying sensors, camera, microphone, geolocation, payment and USB, `X-Correlation-Id`. | SEC-01 |
| Server header | Absent everywhere (`AddServerHeader = false`), including Kestrel's own errors. | API-05, SEC-01 |
| Caching | API responses `Cache-Control: no-store`; static files `no-cache`. | SEC-01 |
| Response kinds checked | API 200, 400, 404, 405, 409, 415, 422, 500; static 200, 204 (favicon), 404, POST to a static file, HEAD, OPTIONS; dev panel 404 on a normal server; host-filter 400. | SEC-01 |
| Host filtering | `localhost`, `127.0.0.1`, `[::1]` only; empty Host refused; Kestrel listens on loopback only. | API-08, SEC-01 |
| Content type | `application/json`, optionally with `charset=utf-8`; anything else is 415. | API-03, SEC-04 |
| JSON bodies | Intents at most 1 KiB and depth 4 (dev config documents 256 KiB and depth 32); objects only; unknown and duplicate fields, comments, trailing commas and non-integer revisions are 400. | API-03, SEC-04 |
| Ids and keys | `Idempotency-Key`: 8-128 characters `[A-Za-z0-9_-]`, exactly one header; entity ids 1-80 of the same characters; every repository path is contained under `data\`. | API-02, API-06, REPO-06 |
| Errors | Structured `{ error: { code, message, correlationId, details } }`; 500 is generic, the exception is logged server-side only. | API-04 |
| Admin and dev surfaces | `/admin/config/validate` and `/admin/audit/verify` only with `--dev-admin` or `--dev`, both read-only; `/api/v1/dev/*` only with `--dev`, mutations revision checked. | API-07, AUD-06, DEV-04 |
| Static files | No directory browsing; the dev directory hidden on a normal server; content types from the framework map (`text/javascript` for modules). | SEC-03, API-01 |
| Concurrency | One server per data directory (`.server.lock`), per-player locks inside the server. | BAK-02 |

## Commands used for the probe

A local server on a spare loopback port (`--port 5110 --data <scratch> --dev-admin`), raw requests over a TCP socket (so the request target reaches Kestrel unchanged), then the same requests as specs (`SecuritySpecs.cs`, `RawHttp` helper). The probe server and its data were removed afterwards.

## Phase 4 review: progression intents and Charge spending

Date: 2026-12-09. Scope: `POST /api/v1/upgrades/capacity`, `PUT /api/v1/legacy-loadout` (`Http/GameEndpoints.cs`, `UpgradeCapacity`, `SetLegacyLoadout`, `CapacityUpgrades.Apply`, `LegacyItems.SetLoadout`), the progression granted by TOPPLE and its audit rules, and the dev progression endpoints (`/api/v1/dev/incentive`, `/api/v1/dev/player/grant-charge|set-level|give-legacy|new-perfect-target`). Threat rows T-45 to T-51 in [threat-model.md](threat-model.md).

| Id | Severity | Finding | Change | Spec |
|---|---|---|---|---|
| F-12 | Info | A refused loadout names the unknown item id in its message, so client text is echoed in a response. | The id is cut to 40 characters, returned only inside the JSON error and shown with `textContent`; item ids never reach a file path. | SEC-05, LEG-02 |
| F-13 | Accepted | `POST /api/v1/dev/incentive` can keep every core busy for tens of seconds. | Dev sandbox only (404 without `--dev`), read-only, at most 5,000 cycles per request; the full 100,000-cycle run uses the offline script instead. | DEV-07 |

| Area | Result | Spec |
|---|---|---|
| Method binding | `POST` only for the upgrade, `PUT` only for the loadout; any other method is `405` with `Allow`. | SEC-05 |
| Intents only | Upgrade body `{expectedRevision}`; loadout body `{expectedRevision, items}` with an array of at most 16 strings; prices, capacities, ranks or extra fields are `400`; the price and the step come from the active config. | SEC-05, API-09 |
| Idempotency and revisions | `Idempotency-Key` required (8-128 characters); the key is looked up before the revision; the stored answer is returned for a retry, `409` for another payload or a stale revision; the record is saved in the same atomic write. | UPG-02, LEG-02 |
| Rule rejections | `422 NotEnoughCharge` (with price and balance), `422 CapacityAtMaximum`, `422 SequenceNotEmpty`, `422 FeatureUnavailable`; `400` for unknown, unowned, duplicate or too many items; nothing is written. | UPG-02, LEG-02, API-09 |
| Charge arithmetic | Integers with overflow checks; Charge never negative (`Charge = lifetime - spent` is a state invariant checked before every save); the new capacity never exceeds `turns.maxCapacity`; the new room is never filled. | UPG-01, UPG-02, CHG-02 |
| Audit | Upgrades and loadout changes have their own kinds; the verifier proves price-for-step and balance-free loadout changes, and TOPPLE progression against its run. | AUD-08 |
| Dev tools | Mapped only with `--dev`, revision checked, audited as `Other`; a normal server answers 404. | DEV-07 |

## Phase 6 review: health endpoint and release scripts

Date: 2026-12-08. Scope: `GET /api/v1/health` (`Http/HealthEndpoint.cs`, its mapping in `ServerApp.cs`), the `--version` argument (`Program.cs`) and the process handling of the release scripts (`scripts/release-common.ps1`). Method: code reading, HTTP requests against servers in every host mode and against installed releases, then specs. Threat rows T-55 to T-58 in [threat-model.md](threat-model.md); runbook in [deployment.md](deployment.md).

| Area | Result | Spec |
|---|---|---|
| Health response | Exactly `status`, `version`, `configVersion` and `startedAt` (UTC, taken at start from the server clock); no player id, state, path, host name or environment value. It reads no player file, so it neither waits for a player's lock nor reveals anything about the player. | API-10 |
| Health headers and methods | The API's middleware applies unchanged: CSP, `nosniff`, framing, referrer, COOP/CORP, permissions and correlation headers, `Cache-Control: no-store`, no `Server`; POST, PUT, DELETE, PATCH and HEAD are `405` with `Allow: GET` through `ApiMethods.AllowedFor`. | API-10 |
| Host modes | Mapped in every host mode (normal, `--dev-admin`, `--dev`); loopback binding and host filtering unchanged. | API-10, API-08 |
| `--version` | Prints the product, the version and the newest player and run schema, then exits without loading the data directory, the configs or the random key. | DEP-01, DEP-06 |
| Package integrity | Every file is verified against the SHA-256 manifest before anything is written; paths that leave the version folder are refused; the installed version is verified before every start. | DEP-01, DEP-02 |
| Process handling | A process is stopped only after its recorded start time and its command line (`dotnet.exe` with this deployment's server) are verified; foreign or unverifiable processes are refused and left running. The server is started through the shell without inherited handles, with its output in log files. | DEP-04, DEP-02 |

Accepted: the product version and the active config version are visible to any caller of the API (T-58). They identify the build for the release scripts and hold no secret; in `InternalShared` the endpoint is served under the same TLS, Host allowlist and trusted-proxy rules as the rest of the API, but needs no identity and is not rate limited (ADR-0013). The release manifest is not signed: its SHA-256 is pinned out of band until an approved code-signing certificate exists (T-55, `PENDING` in `LICENSE_AND_APPROVALS.md`).

## Phase 6 review: identity, authentication and the shared host

Date: 2026-12-08. Scope: the `--auth` modes (`local`, `dev-users`, `jwt`) and the built-in JWT validator, the identity map (`IPlayerDirectory` in `src/DominoRush.Application/Identity.cs`, `FilePlayerDirectory`), the per-request player resolution of every endpoint, the rate limiting, the `--host-mode` validation with TLS, the trusted proxy, host filtering and HSTS, and the token handling of `wwwroot/js/api.js`. Method: design review against the controls below and the specs that cover them. Threat rows T-59 to T-70 in [threat-model.md](threat-model.md); decision record ADR-0013; operation in [internal-shared.md](internal-shared.md).

| Area | Result | Spec |
|---|---|---|
| Token format | At most 8 KB, exactly three strict base64url parts, duplicate JSON members refused, a token in the URL never read | AUTH-02, AUTH-06 |
| Algorithms and keys | Allowlist; `none` refused; HMAC only with the configured secret (no algorithm confusion); `kid` required for RS256 and ES256 and bound to a key of that algorithm; `jku`, `x5u`, `jwk`, `x5c`, `crit`, `b64`, `zip`, `enc` and other JWE members refused; `typ` only `JWT` or `at+jwt` | AUTH-01, AUTH-02 |
| Claims | `exp` required; `exp`, `nbf`, `iat` with 60 s skew; exact `iss`; `aud` string or array; `sub` 1-255 visible ASCII | AUTH-03 |
| Key material | JWKS file read locally: public keys only, RSA 2048-8192 bits, P-256 points on the curve, 64 KB and 32 keys; HS256 secret only from an environment variable, at least 32 bytes | AUTH-04 |
| 401 answers | `Unauthenticated` with `reason` `missing`, `invalid` or `expired` and a `WWW-Authenticate` challenge; no token, subject or validation detail beyond the reason | AUTH-05, AUTH-06 |
| Logging | Tokens and subjects never logged; only the failure reason and the correlation id | SEC-06 |
| Player isolation | The player comes from the authenticated identity on every request, never from the client; runs only of the requesting player; idempotency keys per player; 404 until the bootstrap created the player | SEC-06, AUTH-05, AUTH-06 |
| Identity map | Subject hash only (provider-scoped, fixed prefix), one immutable binding per identity by an atomic create-only rename; concurrent first binds converge; a damaged or mismatched binding fails closed; a binding without a player document is completed | AUTH-07 |
| Host mode validation | `InternalShared` requires `jwt`, `--listen`, `--allowed-hosts` and exactly one TLS option and refuses the dev and admin options; `LocalPrototype` refuses the shared options; exit code 2 with one line on stderr, before the data directory is touched | HOST-01 |
| Trusted proxy | Other peers 403; forwarded headers only from trusted proxies, last hop, `For` and `Proto` together; `X-Forwarded-Host` ignored; plain HTTP at the proxy 403 | HOST-02 |
| TLS and Host | TLS 1.2 and 1.3; certificate with a private key, valid, for server authentication; a PFX refused inside the web root, config, data directory or a source repository; HSTS `max-age=31536000`; exact Host allowlist, other `Host` 400 | HOST-02, HOST-03 |
| Rate limiting | Token bucket per identity, smaller bucket per address without an identity; 429 with `Retry-After` and `RateLimited`; health and static files never limited | HOST-04 |
| Load | 50 concurrent dev-user players over HTTP: no 5xx, no lost update, every audit ledger verifies | LOAD-01 |
| CSRF | Today there are no cookies: bearer tokens live in sessionStorage for the tab (a known risk, X-08), and `Authorization` and `X-Dev-User` are custom headers that need a preflight, which is never granted. ADR-0035 replaces this with an HttpOnly session cookie plus CSRF and Origin checks; that design is not shipped yet. G-05 stays closed without an `Origin` check | SEC-02 |

Residual risks:

- `dev-users` proves nothing: whoever reaches the port can act as any name. It is limited to `LocalPrototype` on loopback and meant for local pilots and load tests only (T-64).
- The browser OIDC client is gone: ADR-0035 is implemented as a server-side BFF (`/auth/login`, `/auth/callback`, `/auth/logout`) with an HttpOnly session, CSRF double submit, rotation and expiry (AUTH-09..AUTH-16). A real provider tenant, client secret, redirect registration and consent remain external, as does the shared Redis session store.
- Key rotation is manual: the operator replaces the JWKS file (old and new keys during the overlap) and restarts the server. A revoked token stays valid until its `exp`. The local random key is a DPAPI envelope; restore it with the same Windows user/machine.
- Rate limits are per process: several instances (the file, SQLite and PostgreSQL stores are implemented) multiply the allowed rate; floods at the network level belong to the gateway and the firewall.
- A consistent edit of `data\identities\` by someone with write access to `data\` is not detected (the local account is trusted, threat model section 1).
- The first visit to a shared host before HSTS applies relies on the approved internal DNS name and certificate, which are `PENDING`.




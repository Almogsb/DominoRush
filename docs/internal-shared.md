# Internal shared pilot: identity, authentication and host modes (Phase 6)

Status: built for the Phase 6 Internal Shared Pilot (spec 8.5, 14), 2026-12-09. The player store can be the file layout, SQLite or PostgreSQL; the OIDC browser client is built; the real identity tenant, certificate, DNS name and network host remain external deployment inputs. Decision records: [ADR-0013](adr/0013-identity-and-internal-shared-host.md), [ADR-0022](adr/0022-sqlite-store.md), [ADR-0023](adr/0023-postgres-store.md). Releases: [deployment.md](deployment.md).

## 1. Overview

| Host mode (`--host-mode`) | Authentication (`--auth`) | Network | Used for |
|---|---|---|---|
| `LocalPrototype` (default) | `local` (default), `dev-users`, `jwt` | Kestrel on loopback only, plain HTTP, no domain | The game on this machine, the dev sandbox, the local multi-player pilot, load tests, trying tokens |
| `InternalShared` | `jwt` only | `--listen <IP>:<port>`, TLS (own certificate or an approved gateway), Host allowlist, HSTS, rate limiting | The pilot on an internal network host, once approved |

`ExternalProduction` (public hosting) cannot be selected: no value or option exists for it.

| Launcher | Mode | Address | Data |
|---|---|---|---|
| `run-server.cmd` | The real game: `LocalPrototype`, `local` | `http://localhost:5080/` | `data\` |
| `run-dev-server.cmd` | Dev sandbox (`--dev`), development only | `http://localhost:5081/` | `data\dev\` |
| `run-pilot-server.cmd` | Local multi-player pilot: `LocalPrototype`, `dev-users`, the real config | `http://localhost:5082/` | `data\pilot\` |

In the examples below `DominoRush.Server.exe` stands for the server binary. A release package has no apphost: start it as `dotnet app\DominoRush.Server.dll` with the same options.

## 1a. Player store

- Default: the file layout under `data\players`.
- `--store sqlite --database data\dominorush.db`: one transactional file for a single host.
- `--store postgres --database "<Npgsql connection string>"`: the shared pilot across instances; the audit
  and config snapshots stay under `--data`.
- Container/platform settings: every start option has a `DOMINORUSH_*` environment form (HOST-05), and
  `DOMINORUSH_RNG_KEY` supplies the random-stream key instead of a key file on a host without DPAPI.
- Migrate once with `scripts\migrate-data-to-store.ps1` (or `DominoRush.Server.dll --migrate-from`); stop the
  source server first (a running one is refused). With another `--data` it also copies identities, config snapshots,
  secrets, analytics and build ledgers. It never changes the source or overwrites a target file, can run again, and exits
  non-zero, naming the file, when the target already holds other content.
- Backup: stop the server before copying a SQLite data root; use `scripts\backup-postgres.ps1` /
  `scripts\restore-postgres.ps1` for PostgreSQL.


## 2. Local multi-player pilot (`run-pilot-server.cmd`, `--auth dev-users`)

1. Double-click `run-pilot-server.cmd` and open `http://localhost:5082/`.
2. Open several tabs. In each tab type a different name in the **Player** field of the top strip.
3. Every name is its own player with its own turns, sequence, runs and wallet.

- Names: 1-32 letters, digits, `-` or `_`, case-insensitive (`Alice` and `alice` are one player), stored lower-case.
- Each tab keeps its name in `sessionStorage` (key `dominoRush.devUser`): a reload keeps the player, and another tab can be another player.
- The pilot plays the real config but keeps its players in `data\pilot\`, apart from your own game in `data\`.
- Scripts and load tests send the name in the `X-Dev-User` header, for example `Invoke-RestMethod http://localhost:5082/api/v1/bootstrap -Headers @{ 'X-Dev-User' = 'alice' }`.
- A missing or invalid name is `401 Unauthenticated` with `WWW-Authenticate: DevUser realm="domino-rush"`.
- `dev-users` proves nothing: anyone who reaches the port can use any name. It is therefore accepted only in `LocalPrototype`, on loopback.
- With `--dev --auth dev-users` the dev endpoints act on the requesting dev user's player, and applying a new dev config restarts only that player.

## 3. Access tokens (`--auth jwt`)

```powershell
# On this machine (LocalPrototype, loopback): try tokens of an identity provider before a shared host exists.
DominoRush.Server.exe --auth jwt --jwt-issuer <issuer> --jwt-audience <audience> --jwt-keys <path to jwks.json>

# HS256 instead of (or next to) public keys: the secret comes only from an environment variable (at least 32 bytes).
$env:DOMINORUSH_JWT_SECRET = '<secret>'   # example variable name; set it in the server's environment, never in a file
DominoRush.Server.exe --auth jwt --jwt-issuer <issuer> --jwt-audience <audience> --jwt-hs256-secret-env DOMINORUSH_JWT_SECRET
```

Each request carries `Authorization: Bearer <access token>`. A token in the URL is never read.

**Key file (`--jwt-keys`)** is a JWKS document (`{"keys": [...]}`), read from disk at start and never fetched:

- public keys only: a file with private or symmetric key material is refused;
- RSA keys of 2048-8192 bits for RS256, P-256 keys for ES256 (the point is checked on the curve);
- at most 64 KB and 32 keys; a key the validator cannot use is skipped with a start-up note; a bad file refuses the start.

**Token checks:**

| Part | Rule |
|---|---|
| Format | At most 8 KB; exactly three strict base64url parts; duplicate JSON members refused |
| `alg` | In the `--jwt-algorithms` allowlist (default: every algorithm with configured key material); `none` refused; HMAC only ever with the configured secret, never with a public key |
| `kid` | Required for RS256 and ES256; it must name a key of the file whose algorithm matches |
| Other header members | `jku`, `x5u`, `jwk`, `x5c`, `crit`, `b64`, `zip`, `enc` and the other JWE members refused; `typ`, if present, `JWT` or `at+jwt` |
| `iss` | Exactly `--jwt-issuer` |
| `aud` | Equal to `--jwt-audience`, or an array that contains it |
| `exp`, `nbf`, `iat` | `exp` required; all three checked with 60 seconds of clock skew |
| `sub` | 1-255 visible ASCII characters; it identifies the player (section 5) |

A missing, invalid or expired token is `401 Unauthenticated` with `details.reason` `missing`, `invalid` or `expired` and `WWW-Authenticate: Bearer realm="domino-rush"` (plus `error="invalid_token"` for an invalid or expired token). Tokens and subjects are never logged, only the failure reason and the correlation id.

**Browser.** `wwwroot/js/api.js` has `setTokenProvider(fn)`: the page asks the provider for a token and keeps it in memory only (no cookie, no storage). On 401 with reason `expired` it asks the provider once for a fresh token and repeats the exact request with the same idempotency key. No identity-provider sign-in client is included, because none is approved: until one is (or a later built-in OpenID Connect flow exists), the shipped page has no sign-in and a `jwt` server answers it with 401.

## 3a. Sign-in (server-side OIDC authorization code + PKCE)

Start the server with `--auth oidc`, the JWT issuer/audience/keys and the OIDC client:

```powershell
dotnet app\DominoRush.Server.dll --host-mode InternalShared --listen 10.0.0.5:443 `
  --allowed-hosts pilot.example --tls-cert-thumbprint <40 hex> `
  --auth oidc --jwt-issuer https://login.example/<tenant>/v2.0 --jwt-audience <client-id> --jwt-keys keys\jwks.json `
  --oidc-client-id <client-id> --oidc-scopes "openid,profile,email" --oidc-client-secret-env DOMINORUSH_OIDC_CLIENT_SECRET
```

The audience is the client id: the server validates the provider's id token, whose `aud` is the client.

1. The browser opens `/auth/login`; the server creates state, nonce and an S256 PKCE verifier and redirects to the provider.
2. Without explicit `--oidc-authorize-endpoint`/`--oidc-token-endpoint`, the server reads the issuer discovery document.
3. `/auth/callback` exchanges the code server-side, validates the id token signature, issuer, audience, expiry and nonce, then sets an opaque HttpOnly session cookie and a readable CSRF cookie.
4. Mutating requests send `X-CSRF-Token`; the session rotates daily and expires after seven days. `/auth/logout` revokes it.

No token, refresh token, client secret or key reaches the browser, the repository, `data\` (except the DataProtection key ring), the logs or `localStorage`. `[EXT]` remains the real tenant, the registered redirect URI, the client secret and user consent.


## 4. Shared host (`--host-mode InternalShared`)

`InternalShared` requires `--auth jwt` or `--auth oidc`, `--listen <IP>:<port>`, `--allowed-hosts` and exactly one of the TLS options below. It refuses `--dev`, `--dev-admin` and `--dev-config` (no dev or admin endpoints), and always limits the request rate (section 7).

### 4.1 Behind an approved gateway (TLS ends at the gateway)

```powershell
DominoRush.Server.exe --host-mode InternalShared --auth jwt --listen 10.0.0.5:8080 --allowed-hosts game.example.internal --behind-proxy --trusted-proxy 10.0.0.2 --jwt-issuer <issuer> --jwt-audience <audience> --jwt-keys <path to jwks.json>
```

- A connection that does not come from a `--trusted-proxy` address is 403.
- `X-Forwarded-For` and `X-Forwarded-Proto` are accepted only from the trusted proxies, last hop only, and only together. `X-Forwarded-Host` is ignored; host filtering checks the `Host` header, so the gateway must preserve it.
- A request that reached the gateway over plain HTTP is 403. Responses carry HSTS.
- The `ASPNETCORE_FORWARDEDHEADERS_ENABLED` shortcut is disabled.
- The gateway must pass `Authorization` unchanged. Open the listen port to the gateway only.

### 4.2 With its own certificate

```powershell
# Certificate from the Windows certificate store
DominoRush.Server.exe --host-mode InternalShared --auth jwt --listen 10.0.0.5:443 --allowed-hosts game.example.internal --tls-cert-thumbprint <40 hex> [--tls-cert-store LocalMachine|CurrentUser] --jwt-issuer <issuer> --jwt-audience <audience> --jwt-keys <path to jwks.json>

# Or a PFX file; its password only from the named environment variable
DominoRush.Server.exe --host-mode InternalShared --auth jwt --listen 10.0.0.5:443 --allowed-hosts game.example.internal --tls-pfx <file> --tls-pfx-password-env <VARIABLE> --jwt-issuer <issuer> --jwt-audience <audience> --jwt-keys <path to jwks.json>
```

- TLS 1.2 and 1.3 only, HTTP/1.1 and HTTP/2.
- The certificate must have a private key, be valid now and allow server authentication. A warning is logged when it expires within 30 days.
- A PFX inside the web root, the config directory, the data directory or any source repository is refused.
- HSTS `max-age=31536000` on every HTTPS response, without `includeSubDomains` or `preload`, so other names of the domain are not affected.
- `--allowed-hosts`: exact DNS names or IP addresses, comma separated, no wildcards and no ports. Any other `Host` header is 400.

`game.example.internal`, `10.0.0.5` and `10.0.0.2` are placeholders for the approved name, the host and the gateway.

### 4.3 Unattended start and a development certificate

- A per-user Startup shortcut starts the server at logon without admin rights:
  `powershell -ExecutionPolicy Bypass -File scripts\install-autostart.ps1 -DeployRoot <release dir>` (or `-Source`).
  Remove it with `scripts\uninstall-autostart.ps1`. A Windows service or `schtasks` entry needs admin rights and is an operational choice.
- For a local HTTPS test, `scripts\new-dev-cert.ps1` creates a self-signed localhost certificate in `CurrentUser\My`;
  start with `--host-mode InternalShared --listen 127.0.0.1:5443 --allowed-hosts localhost --tls-cert-thumbprint <thumbprint> --tls-cert-store CurrentUser`.
  A development certificate is not an internal-CA certificate for the pilot.


## 5. Players in the shared modes

- The server resolves the player on every request from the authenticated identity; the client never sends a player id.
- `GET /api/v1/bootstrap` creates the player on first use. Until then every other endpoint answers `404` with `No player exists for this identity yet; load /api/v1/bootstrap first.`
- A player reads only its own runs; idempotency keys are per player.
- The bootstrap response adds `"session": {"authMode", "displayName"}`. `displayName` is the dev user name, or `Player ` plus the last 6 characters of the random player id; it never comes from a token claim. In `local` mode the response is unchanged (no `session`).
- Bindings: `data\identities\{provider}\{subjectHash}.json`, one immutable file per identity, written once with an atomic create-only rename. `provider` is `dev`, or `jwt-` plus the first 16 hex digits of SHA-256(issuer); `subjectHash` is the hex SHA-256 of `DominoRush player identity v1\n<provider>\n<subject>`. The raw subject is never written.
- Concurrent first requests, in one process or several, converge on one player. A crash between the binding and the player document is completed by the next request. A damaged or mismatched binding fails closed with a generic 500 instead of creating a second player: restore `data\` from a backup.
- `scripts\backup-data.ps1` copies `identities\` with the other files, after the player states: a binding is written before its player, so every copied player keeps its binding, and a copied binding whose player is missing is completed on the next request.

## 6. Options

| Option | Applies to | Meaning |
|---|---|---|
| `--host-mode LocalPrototype\|InternalShared` | All | Default `LocalPrototype` |
| `--auth local\|dev-users\|jwt\|oidc` | All | Default `local`; `dev-users` only in `LocalPrototype` on loopback; `InternalShared` requires `jwt` or `oidc` (browser sign-in, section 3a) |
| `--listen <IP>:<port>` | `InternalShared`, required | The address Kestrel listens on |
| `--allowed-hosts <names>` | `InternalShared`, required | Comma separated exact DNS names or IP addresses, no wildcards or ports; any other `Host` is 400 |
| `--tls-cert-thumbprint <40 hex>` | `InternalShared`, TLS option 1 | Server certificate from the Windows certificate store |
| `--tls-cert-store LocalMachine\|CurrentUser` | With `--tls-cert-thumbprint` | The store location |
| `--tls-pfx <file>` | `InternalShared`, TLS option 2 | Server certificate from a PFX file outside the web root, config, data directory and any source repository |
| `--tls-pfx-password-env <VARIABLE>` | With `--tls-pfx` | Name of the environment variable that holds the PFX password |
| `--behind-proxy` | `InternalShared`, TLS option 3 | TLS terminated by an approved gateway |
| `--trusted-proxy <IP list>` | With `--behind-proxy` | The gateway addresses allowed to connect and to send forwarded headers |
| `--jwt-issuer <issuer>` | `jwt` | Exact `iss` |
| `--jwt-audience <audience>` | `jwt` | `aud` must equal it or contain it |
| `--jwt-keys <file>` | `jwt` | Local JWKS file with RS256 and ES256 public keys |
| `--jwt-hs256-secret-env <VARIABLE>` | `jwt` | Environment variable with the HS256 secret (at least 32 bytes) |
| `--jwt-algorithms <list>` | `jwt` | Allowlist of `RS256`, `ES256`, `HS256`; default every algorithm with configured key material |
| `--rate-limit N` | All | Requests per second per identity: default 10 in `InternalShared` (0 refused), off by default in `LocalPrototype` |
| `--rate-limit-burst N` | All | Bucket size per identity: default 30 in `InternalShared` |

The existing options (`--port`, `--data`, `--config`, `--webroot`, `--dev`, `--dev-admin`, `--dev-config`, `--version`) keep their meaning.

## 7. Rate limits

| Requests | Limit |
|---|---|
| API requests with an identity (dev user or token subject) | One token bucket per identity: `--rate-limit` per second, `--rate-limit-burst` at once (`InternalShared` default 10 and 30) |
| API requests without an identity | A shared, smaller bucket per client address (half the rate) |
| Static files, `GET /api/v1/health` | Never limited |

A refused request is `429` with `Retry-After` and the error code `RateLimited` (`details.retryAfterSeconds`). The page offers Retry, which resends the exact request with the same idempotency key, so a retried intent applies at most once. One identity's bucket never slows another identity. The limits are kept per server process.

## 8. Start-up failures

The options are checked before the data directory is touched. A refused start prints one line to stderr and exits with code 2, without a stack trace:

```text
Domino Rush did not start: <reason>
```

| Refused | Why |
|---|---|
| `InternalShared` without `--auth jwt` | `local` has no authentication; `dev-users` proves nothing |
| `InternalShared` without `--listen` or `--allowed-hosts` | No implicit address or host |
| `InternalShared` with no TLS option, or with more than one | Exactly one way to provide TLS |
| `InternalShared` with `--dev`, `--dev-admin` or `--dev-config` | No dev or admin endpoints on a shared host |
| `InternalShared` with `--rate-limit 0` | Rate limiting is always on there |
| `LocalPrototype` with `--listen`, `--allowed-hosts`, `--tls-*`, `--behind-proxy` or `--trusted-proxy` | Loopback only; the shared options belong to `InternalShared` |
| `--auth dev-users` outside `LocalPrototype` | Only on loopback |
| A PFX inside the web root, config, data directory or a source repository | The private key must not be served, packaged or committed |

A bad key file (private or symmetric key material, too large, too many keys, unreadable) or an unusable certificate (no private key, not valid now, no server authentication) also refuses the start with a message.

## 9. What the operator provides

| Item | Used as |
|---|---|
| An approved identity provider registration (for example Microsoft Entra ID or Supabase Auth): issuer, audience of the game API, stable `sub` per user, short-lived access tokens | `--jwt-issuer`, `--jwt-audience` |
| The provider's public signing keys exported as a JWKS file (RS256 or ES256), or an HS256 secret in the server's environment | `--jwt-keys`, `--jwt-hs256-secret-env` |
| A DNS name in the internal zone that points at the host or the gateway | `--allowed-hosts` |
| A TLS server certificate for that name from the internal CA (private key, server authentication), in the Windows certificate store or as a PFX outside the repository; or the gateway's certificate and its address | `--tls-cert-thumbprint`, `--tls-pfx`, or `--behind-proxy --trusted-proxy` |
| An internal network host with the approved runtime, a locked-down service account, and a firewall rule that opens only the listen port (to the gateway only, when there is one) | `--listen` |
| Backups of the data directory, including `identities\` | `scripts\backup-data.ps1` |

Key rotation is manual: put the new JWKS file in place (old and new keys during the overlap) and restart the server.

## 10. Security notes and pending items

- `dev-users` proves nothing; it is for local pilots and load tests only.
- The browser keeps tokens in memory only. A token never travels in a URL and is never logged; a subject is stored only as its hash.
- Without cookies, a cross-site page cannot send a request with the player's identity, so no CSRF token is needed; `X-Dev-User` and `Authorization` are custom headers that need a CORS preflight, which is never granted.
- `GET /api/v1/health` needs no identity, is not rate limited and discloses the build and config versions only (threat model T-58).
- One server process per data directory (`.server.lock`), so rate limits are per process. Several instances need the approved database adapter (ADR-0011).
- `PENDING` in `LICENSE_AND_APPROVALS.md`: the identity provider and a browser sign-in client, the internal-CA certificate and the DNS name, the internal network host and its firewall opening. Nothing may be contacted or downloaded before approval.

## 11. Specs

| Spec | Proves |
|---|---|
| AUTH-01 | RS256, ES256 and HS256 tokens of the configured keys are accepted; the issuer maps to a stable provider id |
| AUTH-02 | `alg` `none`, unlisted algorithms, HMAC with a public key, key-injection headers, unknown or mismatched `kid`, malformed, duplicate-member and oversized tokens are refused |
| AUTH-03 | `exp` required; `exp`, `nbf` and `iat` with 60 s skew; exact `iss`; `aud` string or array; `sub` 1-255 visible ASCII |
| AUTH-04 | Key file: public keys only, RSA 2048-8192 bits, P-256 points on the curve; unusable keys skipped with a note; bad files refuse the start |
| AUTH-05 | `dev-users` over HTTP: each name is its own player (case-insensitive); a missing or invalid header is 401 with a challenge; loopback only; `session` in the bootstrap |
| AUTH-06 | `jwt` over HTTP: a missing, expired or invalid token is 401 with a Bearer challenge; a valid token creates the player once and reuses it; a token in the URL is ignored |
| AUTH-07 | Player directory: concurrent first binds converge on one player across instances; files hold only the subject hash; a damaged binding fails closed; a binding without a document is completed |
| SEC-06 | One player cannot read another's runs or change its state; idempotency keys are per player; no subject or token is written to disk |
| HOST-01 | Start-up options fail closed (the rules of section 8, exit code 2 with a message) |
| HOST-02 | Behind a trusted proxy: other peers 403, plain HTTP at the proxy 403, forwarded HTTPS 200 with HSTS, a foreign `Host` 400, no dev or admin endpoints |
| HOST-03 | With its own TLS certificate: HTTPS with HSTS and host filtering by the configured names |
| HOST-04 | Per-identity rate limiting: 429 with `Retry-After` and a structured error; other identities, health and static files unaffected |
| HOST-05 | `DOMINORUSH_*` environment settings form the same fail-closed options; the command line wins; `DOMINORUSH_RNG_KEY` supplies the random key without a key file |
| LOAD-01 | 50 concurrent dev-user players (2x the 25-player pilot) bootstrap, PLACE and TOPPLE over HTTP: no 5xx or lost update, every audit ledger verifies, latency percentiles recorded |




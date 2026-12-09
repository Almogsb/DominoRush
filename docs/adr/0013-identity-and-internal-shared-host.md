# ADR-0013: Identity, authentication and the internal shared host

- Status: Accepted for the prototype (2026-12-08). The identity provider, the TLS certificate, the DNS name and the network host wait for approval.
- Context:
  - Phase 6 (spec 14) needs internal authentication, DNS and a certificate, and concurrency and load tests for a shared pilot. The pilot is sized at 25 players; the load spec runs 50 (2x headroom).
  - Spec 8.5 separates the host modes: `LocalPrototype` (loopback, one player, no authentication) and `InternalShared` (organisational authentication, DNS and TLS).
  - The approved SDK 10.0.403 contains ASP.NET Core host filtering, HTTPS, forwarded headers and rate limiting. It does not contain `Microsoft.AspNetCore.Authentication.JwtBearer`, `OpenIdConnect` or `Negotiate`: they are NuGet packages and not approved. The machine is not domain-joined.
  - No identity provider, certificate, DNS name or network host is approved. The product owner names Microsoft Entra ID or Supabase Auth as candidates.
  - Game outcomes stay server authoritative, and the browser must not choose whose state it changes.

## Decision

1. **Two host modes, chosen at start (`--host-mode`).**
   - `LocalPrototype` (default): Kestrel on loopback only, plain HTTP, no domain. It refuses every `InternalShared` option (`--listen`, `--allowed-hosts`, `--tls-*`, `--behind-proxy`, `--trusted-proxy`).
   - `InternalShared`: requires `--auth jwt`, `--listen <IP>:<port>`, `--allowed-hosts` and exactly one TLS option:
     - a certificate from the Windows certificate store (`--tls-cert-thumbprint`, `--tls-cert-store`);
     - a PFX file whose password comes only from an environment variable (`--tls-pfx`, `--tls-pfx-password-env`), refused inside the web root, the config directory, the data directory or any source repository;
     - TLS terminated by an approved gateway (`--behind-proxy`, `--trusted-proxy`).
   - `InternalShared` refuses `--dev`, `--dev-admin` and `--dev-config`, always limits the request rate, speaks TLS 1.2 and 1.3 only (HTTP/1.1 and HTTP/2), and sends HSTS `max-age=31536000` (no `includeSubDomains`, no `preload`) on every HTTPS response. A certificate must have a private key, be valid now and allow server authentication; a warning is logged when it expires within 30 days.
   - `ExternalProduction` is deliberately not representable: no value or option selects it.
   - Every invalid combination fails closed before the data directory is touched: `Domino Rush did not start: <reason>` on stderr, exit code 2, no stack trace.
2. **Three authentication modes (`--auth`).**
   - `local` (default): the single local player of `local-player.json`, unchanged; the bootstrap response has no `session` field.
   - `dev-users`: `LocalPrototype` and loopback only. The `X-Dev-User` header names the player (1-32 letters, digits, `-` or `_`, case-insensitive, stored lower-case). It proves nothing, so it serves local multi-player pilots and load tests only.
   - `jwt`: `Authorization: Bearer <access token>`, checked by the built-in validator of decision 3.
3. **A small built-in JWT validator instead of a package.**
   - Keys: RS256 and ES256 (P-256) public keys from a local JWKS file (`--jwt-keys`), read from disk and never fetched; HS256 with a secret from an environment variable (`--jwt-hs256-secret-env`, at least 32 bytes).
   - Key file: public keys only (a file with private or symmetric key material is refused), RSA 2048-8192 bits, EC points checked on the curve, at most 64 KB and 32 keys; unusable keys are skipped with a start-up note.
   - Options: `--jwt-issuer` (exact match of `iss`), `--jwt-audience` (equal to `aud` or contained in the `aud` array), `--jwt-algorithms` (allowlist; default: every algorithm with configured key material).
   - Refused tokens: above 8 KB; not exactly three strict base64url parts; duplicate JSON members; `alg` `none` or an unlisted algorithm; HMAC with anything but the configured secret (no algorithm confusion); RS256 or ES256 without a `kid`, with an unknown `kid` or with a key of another algorithm; the header members `jku`, `x5u`, `jwk`, `x5c`, `crit`, `b64`, `zip`, `enc` and the other JWE members; a `typ` other than `JWT` or `at+jwt`.
   - Claims: `exp` required; `exp`, `nbf` and `iat` with 60 seconds of clock skew; `sub` of 1-255 visible ASCII characters.
   - A token in the URL is never read. Tokens and subjects are never logged: only the failure reason and the correlation id.
4. **A separate port maps an identity to a player: `IPlayerDirectory`** (`src/DominoRush.Application/Identity.cs`), not part of `IGameRepository`, so a database adapter can implement it with a unique key (`player_identities` in `docs/db/postgresql-schema.sql`).
   - Provider: `dev` for dev users; `jwt-` plus the first 16 hex digits of SHA-256(issuer) for tokens.
   - Subject hash: hex SHA-256 of `DominoRush player identity v1\n` + provider + `\n` + subject. The raw subject is never stored or logged.
   - `FilePlayerDirectory`: `data\identities\{provider}\{subjectHash}.json`, one immutable file per identity, committed by an atomic create-only rename and never overwritten. Concurrent first requests (threads or processes) therefore converge on one player. The `identities` folder is created by the first binding only; `local` mode leaves `data\` unchanged.
   - `EnsurePlayer` binds first (insert-if-absent), then creates the player document with the create-only save (`expectedRevision: null`, ADR-0011). A crash in between is completed by the next request.
   - A damaged or mismatched binding fails closed (500; restore from a backup) instead of creating a second player.
5. **The server resolves the player on every request.**
   - The client never sends a player id. `GET /api/v1/bootstrap` creates the player on first use; the other endpoints answer 404 `No player exists for this identity yet; load /api/v1/bootstrap first.` until then.
   - A player reads only its own runs, and idempotency keys are per player.
   - In the shared modes the bootstrap response adds `session: {authMode, displayName}`. The display name is the dev user name or `Player ` plus the last 6 characters of the random player id, never a token claim.
   - With `--dev` and `--auth dev-users` the dev endpoints act on the requesting dev user's player; applying a new dev config restarts only that player.
6. **Structured 401 and 429 answers.**
   - 401: error code `Unauthenticated`, details `{authMode, reason}` with `reason` `missing`, `invalid` or `expired`, and a `WWW-Authenticate` challenge: `Bearer realm="domino-rush"` (with `error="invalid_token"` for an invalid or expired token), or `DevUser realm="domino-rush"` in `dev-users` mode.
   - Rate limiting uses the built-in ASP.NET Core `RateLimiting` middleware: a token bucket per authenticated identity (default in `InternalShared` 10 requests per second, burst 30; `--rate-limit N`, `--rate-limit-burst N`; off by default in `LocalPrototype`; 0 refused in `InternalShared`). API requests without an identity share a smaller bucket per client address (half the rate). Static files and `GET /api/v1/health` are never limited.
   - 429: a `Retry-After` header and the error code `RateLimited` with `details.retryAfterSeconds`.
7. **Behind a gateway, only the trusted proxy may speak.**
   - The connection must come from a `--trusted-proxy` address, otherwise 403.
   - `X-Forwarded-For` and `X-Forwarded-Proto` are accepted only from those proxies, last hop only, and only together. `X-Forwarded-Host` is ignored: host filtering checks the `Host` header that the proxy preserved.
   - The client must have used HTTPS at the proxy, otherwise 403. The `ASPNETCORE_FORWARDEDHEADERS_ENABLED` shortcut is disabled.
8. **Bearer tokens in browser memory, no cookies.**
   - `wwwroot/js/api.js` takes `setDevUser(name)` for `dev-users` and a pluggable `setTokenProvider(fn)` for `jwt`. Tokens are kept in memory only.
   - On 401 with reason `expired` the client asks the provider for a fresh token once and repeats the exact request with the same idempotency key. A 429 is retried with the same idempotency key.
   - No identity-provider sign-in client is included, because none is approved. Signing in needs an approved provider client or a later built-in OpenID Connect flow.

## Alternatives considered

| Alternative | Why not |
|---|---|
| `Microsoft.AspNetCore.Authentication.JwtBearer` or `OpenIdConnect` | NuGet packages: not in the installed SDK and not approved |
| Windows authentication (`Negotiate`) | A package that is not approved; the machine is not domain-joined; it would tie the pilot to domain-joined Windows clients |
| Server sessions with cookies | A cookie is sent by the browser on its own, so every mutation would need CSRF defences (Origin checks, anti-forgery tokens), and several instances would need a shared session store. A bearer token in memory is never attached to a cross-site request |
| Fetching signing keys at run time (discovery document, `jku`) | A network call from the server, and a key location named by the token itself is a key-injection path. The local key file is rotated by the operator |
| A player id sent by the client | Any client could act on any player; the server derives the player from the authenticated identity |
| Storing the subject, or using it as the file name | Personal data in `data\`, in backups and in logs; the provider-scoped hash with its fixed prefix finds the player just as well |
| An `ExternalProduction` mode that is switched off | A value that exists can be chosen by mistake; public hosting needs its own approvals (spec 11.4) |

## Pending (approval-gated)

- **Identity provider** for the shared pilot, for example Microsoft Entra ID or Supabase Auth: issuer, audience, signing keys as a JWKS file (or an HS256 secret) and a browser sign-in client. Until then `jwt` mode accepts tokens issued elsewhere, and the local pilot runs with `dev-users` (`run-pilot-server.cmd`).
- **TLS server certificate** from an internal CA, and the **DNS name** for `--allowed-hosts`.
- **Internal network host** and the firewall opening for the `InternalShared` port, with a locked-down service account (threat model G-09).
- The database adapter of ADR-0011 for several server instances. Until then one instance with the file repository.

## Consequences

- `run-server.cmd`, the dev sandbox and the release scripts behave as before: `local` mode, no `session` field, no `identities` folder.
- Once the approvals exist, a shared pilot needs no code change: the operator passes the issuer, the audience, the key file, the certificate (or the gateway address) and the DNS name as start options ([internal-shared.md](../internal-shared.md)).
- Key rotation is manual: a new key file and a restart. Rate limits are per process.
- `dev-users` proves nothing and is refused outside `LocalPrototype` on loopback.
- Specs: AUTH-01..07, SEC-06, HOST-01..04, LOAD-01. Threats T-59 to T-70 in [threat-model.md](../threat-model.md).

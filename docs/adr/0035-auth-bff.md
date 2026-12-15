# ADR-0035: Server-side OIDC sessions (BFF) with CSRF and a Redis-ready session store

Status: accepted, 2026-12-14. Supersedes the browser token flow of ADR-0025; the server-side tenant
work of ADR-0013 still applies.

## Context

The prototype obtained OIDC tokens in the browser (`wwwroot/js/auth/oidc.js`) and sent them as
`Authorization: Bearer` headers. That design costs the PWA its offline session, keeps refresh tokens
in `sessionStorage`, exposes the tokens to any script on the page, and cannot revoke a session. A real
product needs an HttpOnly session cookie, no token in JavaScript, CSRF protection, rotation and
revocation, and a session store that survives a restart and is shared by every instance.

## Decision

- **Backend-for-frontend.** `/auth/login`, `/auth/callback` and `/auth/logout` are server endpoints.
  The server generates state, nonce and a PKCE verifier, stores them in a short-lived HttpOnly
  transaction cookie, exchanges the authorization code with the provider, validates the resulting
  token with the existing JWT validator, binds the subject through the existing player directory and
  creates an opaque session. No token, refresh token or client secret ever reaches the browser.
- **Opaque session cookie.** `dr_session` is 32 random bytes (base64url), HttpOnly, `Secure` in every
  deployed mode, `SameSite=Lax`, `Path=/`, 7-day rolling expiry. A renewed session rotates the
  session id and keeps the player.
- **CSRF.** Every state-changing request authenticated by the session cookie must send
  `X-CSRF-Token` equal to the session's token; the token is also readable, on purpose, from the
  `dr_csrf` cookie (double submit). Missing or wrong tokens are `403` and change nothing. Requests
  that authenticate with `X-Dev-User` or a Bearer token (tests, tooling) are not cookie-based and are
  unaffected.
- **Session store.** `ISessionStore` with injected time and TTL is the contract. The default
  single-instance store is in process; a Redis adapter (TLS, AUTH, key prefix `dr:session:`) is the
  production lock so a restart or a second instance keeps every session. Sessions carry only the
  subject hash, display name, provider id, CSRF token and timestamps: no token and no player data.
- **Rate limits** key by the session/player id, not by IP alone, so a shared NAT does not lock out a
  household and one player cannot exhaust another's budget.
- **Dev-users and jwt modes keep working.** `X-Dev-User` remains a loopback-only test/prototype
  header; `--auth jwt` remains for service-to-service/tooling callers. The new mode is `--auth oidc`.
- **Client changes.** `wwwroot/js/auth/oidc.js`, `auth/login.html` and `auth/callback.html` are
  deleted; `api.js` sends `credentials: 'same-origin'`, reads the CSRF cookie and attaches the header
  to mutations, and a 401 triggers one server-side re-authentication navigation. The PWA therefore
  keeps a session offline until the cookie expires.

## Consequences

- `AUTH-09`..`AUTH-14` cover the flow: cookie flags, state/nonce/PKCE, server-side exchange
  (including a rejected exchange), CSRF on every mutating route, rotation/expiry/logout, and a
  tampered or missing session failing closed as 401.
- `SEC-07` (cache policy) stays untouched: the session cookie is never cached, the shell is.
- Supabase Auth can front the same flow by pointing the issuer/discovery and client options at the
  project; no Supabase key or service role belongs in the repo. A client secret, when the tenant
  requires one, comes from `DOMINORUSH_OIDC_CLIENT_SECRET` and is never logged or served.
- [EXT] Tenant, consent screen, redirect URI and (for production) the Redis instance are external
  inputs; the code path and tests run against a local stub provider.

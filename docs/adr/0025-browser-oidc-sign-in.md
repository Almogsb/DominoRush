# ADR-0025: Browser OIDC sign-in with authorization code + PKCE

Status: accepted, 2026-12-09.

## Context

The server already validated JWT access tokens from a local JWKS file or an environment secret
(ADR-0013), but there was no way for a browser player to obtain one. The identity provider tenant,
consent and client secret remain external; the public client configuration and the flow do not.

## Decision

- Add public OIDC client options to the JWT settings: client id, scopes, redirect URI and optional
  explicit authorization/token endpoints. Without explicit endpoints the browser uses the issuer's
  `/.well-known/openid-configuration`.
- Serve `/auth/oidc.json` only when `--auth jwt` has a client id. It returns issuer, audience, public
  client id, scopes, redirect and endpoints; never a secret or key material.
- `wwwroot/js/auth/oidc.js` implements authorization code + PKCE (S256), state and nonce, discovery,
  code exchange and refresh. Tokens live in `sessionStorage` for the tab; no token in localStorage,
  a URL or a log.
- `wwwroot/auth/login.html` and `auth/callback.html` are the sign-in and return pages. `api.js` gets
  its token through `setTokenProvider(tokenProvider)`; a 401 marked `expired` triggers one refresh.
- The existing `local` and `dev-users` modes are unchanged. The server still validates every token;
  the client never decides an identity.

## Consequences

- `AUTH-08` proves the public configuration endpoint and the 404 when no client id is configured.
- `JS-OIDC-01` proves the authorization URL (client, scopes, state, nonce, S256), callback parsing,
  absolute redirect and base64url; `AUTH-06` already proves token validation and player binding.
- `[EXT]`: a real tenant (for example Microsoft Entra ID or Supabase Auth), registered redirect URI,
  consented users and the provider's metadata. No secret is stored in the repository; the browser
  client is public by design.

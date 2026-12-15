# Public production readiness

This is the checklist for a public deployment. Purchases, legal review and the real domain/host are
external; everything in the repository is ready to be configured for them.

## Runtime

- Build the server from the tagged release (`v1.0.0` or later) and run `DominoRush.Server.dll`.
- Choose a player store: the file layout for one small host, SQLite for one host with a real
  transaction log, or PostgreSQL for more than one instance (ADR-0022, ADR-0023).
- Serve HTTPS at the edge (reverse proxy or the built-in certificate options) and redirect HTTP.
- Keep `data\` on an encrypted volume. On Windows the random key is a DPAPI envelope; a Linux container
  has no DPAPI, so set `DOMINORUSH_RNG_KEY` (base64, 32 bytes) from the secret store and back it up.
- Set `--allowed-hosts` to the public names, HSTS, a rate limit and a locked service account. Every
  start option also has a `DOMINORUSH_*` environment form for containers (HOST-05).
- Run one audit/data root per deployment; the audit ledger is file-based.

## Accounts and privacy

- A public deployment needs an identity provider tenant, a registered redirect URI and consent. The
  sign-in is server-side `/auth/login` with PKCE (ADR-0035); the browser holds only an opaque HttpOnly session cookie and a CSRF token, and the server validates every token.
- Publish `PRIVACY.md` and `TERMS.md` with the operator's legal review.
- Collect only the subject hash, a display label and game progress. Provide export/deletion by player
  id; delete `data\players\<id>` and the identity binding together.
- Do not log tokens, subjects or full request bodies.

## Operations

- `scripts\backup-data.ps1` for the data root, `scripts\backup-postgres.ps1` for PostgreSQL; keep at
  least one off-host copy and test a restore.
- Monitor `/api/v1/health`, disk space, backup age and 5xx rate.
- Upgrade with `install-release.ps1`; it verifies the manifest and rolls back on a failed health check.
- A release is signed with `-SignThumbprint` when a code-signing certificate is available.
- Keep the live DEV/PILOT modes off a public host; `InternalShared` is the only shared mode.


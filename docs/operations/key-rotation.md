# Key and secret rotation (WP4.4x)

Rotation is a planned change with a backup, a notation in the gate bundle and, for `rng.key`, an ADR. Do not
rotate during an incident unless the key is known to be exposed; then treat it as a P0 containment and accept
the replay break described below.

## Inventory

| Secret | Where | Used for | Rotation risk |
|---|---|---|---|
| `rng.key` (32 bytes) | Data directory, DPAPI envelope (`KEY-01`) or `DOMINORUSH_RNG_KEY` | Stone draws, combs, targets, attack sessions | **High**: existing runs replay only with the key that produced them |
| OIDC client secret | Host environment / secret store | BFF code exchange | Medium: new sessions only; old sessions die at expiry |
| BFF session store | Data directory | Session ids and CSRF tokens | Medium: all sessions sign out |
| TLS certificate | `--tls-cert` / `--tls-key` or the proxy | HTTPS | Low: reload at restart, no data effect |
| Code-signing certificate | Release machine thumbprint | Authenticode packages (`SIGN-01`) | Low for data; old packages keep their signature |
| Metrics bearer token | `DOMINORUSH_METRICS_TOKEN` | Operator `/metrics` access | Low: scrape config update |
| Database credentials | `DOMINORUSH_POSTGRES` | Store access | Low once the new role is verified |

## `rng.key`

The key is per data directory and per store. It seeds every deterministic stream. Rotating it breaks
replay for runs created under the old key and changes the audit-sealed outcome hashes.

Plan:

1. Write an ADR that states the reason, the date and the allowed replay window.
2. Freeze new runs on the affected instance (maintenance notice) and back up the data.
3. Export the old key to the approved secret store for verification only; never commit it.
4. Provision the new key (`DOMINORUSH_RNG_KEY` or a new DPAPI key file) and start the server.
5. Verify: `/api/v1/health/ready`, one PLACE/TOPPLE, `admin/audit/verify`, and one replay of a **new** run.
6. Record the old-key window and the affected run ids in the gate bundle.

Do not rotate `rng.key` as part of a routine release.

## TLS and signing certificates

- Renew at least 30 days before expiry; record the thumbprint and the expiry in the release notes.
- TLS: replace the files, restart, confirm HTTPS, HSTS and the host filter (`HOST-03`).
- Signing: import the new certificate, sign a package, run `scripts\verify-signatures.ps1`, then update
  `-SignThumbprint` in the release pipeline.
- Keep the old package manifest and signature for provenance; do not re-sign an old package.

## OIDC and sessions

- Rotate the client secret at the provider first, then on the host; the reverse order causes a login outage.
- Rotate the session store by restarting after a backup; every session is invalidated on purpose.
- Confirm `AUTH-13` (rotation/expiry) and `AUTH-14` (fail closed) in the current suite before the change.

## Metrics token and database credentials

- Metrics: set the new token, update the scrape config, confirm 200 with the new value and 404 with the old.
- Database: create the new role, grant the same minimum privileges, restart, run `REPO-11`/`DBR-03` against a
  test database, then remove the old role after the next backup.

## Dry-run checklist

- [ ] Backup id recorded; restore tested for this path.
- [ ] Change window and on-call named.
- [ ] `GET /api/v1/health/ready` green before and after.
- [ ] One PLACE/TOPPLE and one audit verification after the change.
- [ ] Old secret revoked only after the new one is proven.
- [ ] Gate bundle updated with the date, secret name, reason and evidence.

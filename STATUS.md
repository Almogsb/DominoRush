# Status

**2026-12-14** - v1.1.0 verified prototype: 228/228 specs, CI green, release published, all three live modes running.

## Verified now

| Check | Result |
|---|---|
| .NET SDK (`global.json` pin) | **10.0.403** installed and used |
| Release build (`dotnet build DominoRush.slnx -c Release`) | succeeded, 0 warnings, 0 errors |
| Spec suite (`DominoRush.SpecRunner`) | **228 / 228 passed** |
| Active config | **v9**: unbounded turns, live events, Splitter MVP, 2,000-stone technical cap |
| Player store | File (default), **SQLite** (`--store sqlite`, `--database` or `--store-path`) or **PostgreSQL** (`--store postgres`); REPO-10/11/12/13, DBR-02/03, MIG-01 pass |
| PostgreSQL | Npgsql 10.0.4; the adapter matches `docs/db/postgresql-schema.sql` (players with schema_version/updated_at, topple_runs with outcome_hash); REPO-11/DBR-03/REPO-13 verified against PostgreSQL 16.9 locally; migration verifies the audit ledger and writes a manifest |
| Graphics | Adaptive quality restores the ceiling after 2 s idle and after each TOPPLE; a huge TOPPLE finishes in at most 2.8 s |
| DEV tools | Custom **Amount**: Add turns / Place N (verified with 600 stones) |
| Product UI | Replay control removed; compact sequence strip with an explicit All stones grid |
| Secret at rest | `rng.key` is a `DRKEY2` DPAPI envelope; legacy plain keys migrate once; tamper fails closed |
| Browser sign-in | OIDC authorization code + PKCE, `/auth/login.html` + `/auth/callback.html`; AUTH-08 |
| Signed packages | `-SignThumbprint` signs app DLLs before hashing; `install-release.ps1 -ExpectedPublisherThumbprint` refuses a foreign or unsigned package before writing; SIGN-01, DEP-07; real certificate external |
| Security baseline | `security-scan.ps1`: inventory, URL scan and no vulnerable packages (5 projects) |
| Live events | Config v8 windows, active event in bootstrap, banner/theme; EVT-01; no economy modifier |
| Splitter | v9 disabled stone + forward base-reward split (targets 2, 50%); SPL-01; branching future |
| Public artifacts | `Dockerfile`, compose, production/privacy/terms runbooks; purchases external |
| Dependency/hygiene inventory | **4/4** static, **5/5** after build |
| Runtime URL/CDN/font scan | 311 text files, 0 violations |
| Full wrapper (`scripts\offline-check.ps1`) | **7 of 7 stages passed** |
| CI (`.github/workflows/verify.yml`) | green on `main` |
| Release (`.github/workflows/release.yml`) | **v1.1.0** published with the zip and manifest |
| Live production | http://localhost:5080/ (v1.1.0, config v9) |
| Live dev | http://localhost:5081/ and http://localhost:5081/dev/ |
| Live pilot | http://localhost:5082/ (multi-player with `X-Dev-User`) |
| History | `main` on `github.com/Almogsb/DominoRush`, private |

## Policy

The internal approval gate was withdrawn by the product owner on 2026-12-09. Public packages,
services and tools are allowed under their own licenses. Review the license of a new dependency and
record it in `THIRD_PARTY_NOTICES.md`; never commit secrets, player data or backups. The old
`APPROVED` / `PENDING` rows in `LICENSE_AND_APPROVALS.md` are historical.

## Next work

The roadmap is `docs/ROADMAP.md`; the issue board is the source of truth.

1. **External inputs only:** a real identity tenant/consent, internal-CA certificate, DNS name, host/firewall, and the code-signing certificate. The code, scripts, runbooks and local tests are complete.
2. **Post-v1 product tracks:** Splitter has a safe forward-split MVP (#17); full branching and Groups/social (#16) still need a written spec and product decision (ADR-0029/0031).
2. **M4 - product:** balance decision B-13 (#14), balance pass (#15), groups/social (#16),
   Splitter (#17), events (#18), engine-only rendering (#20).
3. **M2 - hardening:** protection at rest (#6), SAST/SCA (#7).

Milestone M1 is complete. CI runs `scripts\offline-check.ps1` on every push; a `v*` tag builds and
publishes a release with the manifest SHA-256 in its notes.

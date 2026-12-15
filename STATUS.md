# Status

**2026-12-15** - program WP0 defects and WP2 auth complete: installable PWA, offline shell, immutable versioned assets, WCAG high-contrast, server-side OIDC BFF, local metrics, 258/258 specs.

## Verified now

| Check | Result |
|---|---|
| .NET SDK (`global.json` pin) | **10.0.403** installed and used |
| Release build (`dotnet build DominoRush.slnx -c Release`) | succeeded, 0 warnings, 0 errors |
| Spec suite (`DominoRush.SpecRunner`) | **258/258 specs passed** |
| Active config | **v11**: unbounded turns, live events, Splitter MVP, 10,000-stone safety bound, Merge Lab side game |
| Turn wallet | Bonus turns (gifts, packs, quests) may exceed capacity; free regeneration pauses at or above capacity (ADR-0033) |
| Player store | File (default), **SQLite** (`--store sqlite`, `--database` or `--store-path`) or **PostgreSQL** (`--store postgres`); REPO-10/11/12/13, DBR-02/03, MIG-01 pass |
| Deployment configuration (2026-12-14) | `DOMINORUSH_*` environment settings and portable RNG key (HOST-05); config-carrying non-root Docker image; production compose + Caddy templates; no external service or domain provisioned |
| PostgreSQL | Npgsql 10.0.4; the adapter implements `players`, `topple_runs` and `meta` and runs its DDL at startup. It does **not** yet implement the seven-table target, RLS, a DML-only runtime role or one transaction for run + state; audit and config snapshots remain files. REPO-11/DBR-03/REPO-13 verified against PostgreSQL 16.9 locally; the target is `docs/db/postgresql-schema.sql` and the gap is G-31/G-37 (PX-27) |
| Graphics | Adaptive quality restores the ceiling after 2 s idle and after each TOPPLE; a huge TOPPLE finishes in at most 2.8 s |
| DEV tools | Custom **Amount**: Add turns / Place N (verified with 600 stones) |
| Product UI | Replay control removed; compact sequence strip with an explicit All stones grid |
| Secret at rest | `rng.key` is a `DRKEY2` DPAPI envelope; legacy plain keys migrate once; tamper fails closed |
| Browser sign-in | Server-side OIDC BFF (ADR-0035): `/auth/login`, `/auth/callback`, `/auth/logout`; HttpOnly session cookie, CSRF double submit, rotation and expiry; the browser sign-in pages and token code are deleted; AUTH-09..AUTH-16 |
| PWA | Installable manifest with 192/512/maskable icons, real favicon, phone and wide screenshots; offline shell with update and install toasts, and a real offline drill; PWA-01..04; Lighthouse installability and iOS splash art stay manual/external |
| Static delivery | Content-hashed `?v=` URLs; immutable only for the current fingerprint; `no-cache` HTML/manifest/worker; Brotli and gzip; SEC-07/08 |
| Client quality gate | ESLint 10 and TypeScript 5 over the client: defect rules, size/complexity budgets and opt-in `checkJs`; `scripts\check-web.ps1`; CI runs `npm ci --prefix tools\web` first (PX-13) |
| Accessibility | Windows forced colours, an accurate PLACE description, a dev-panel h1 and table captions; axe-core gate (0 serious/critical, 25 pass rules) wired into verify and release CI; A11Y-05/06 |
| Theme tokens | theme-colour matches the sky token, the dead replay key is gone, unknown theme sections are reported; JS-THEME-03 |
| Observability | Local /metrics (Prometheus text or ?format=json SLO snapshot) with bounded route labels and loopback/operator-token access; MON-01 |
| Localization | Foundation: one catalogue, `{vars}` interpolation, plurals, pseudo-locale, RTL `dir`, text-only application; I18N-01 (32 browser specs). Full string conversion and legal copy continue under G3 |
| Signed packages | `-SignThumbprint` signs app DLLs before hashing; `install-release.ps1 -ExpectedPublisherThumbprint` refuses a foreign or unsigned package before writing; SIGN-01, DEP-07; real certificate external |
| Security baseline | `security-scan.ps1`: inventory, URL scan and no vulnerable packages (5 projects) |
| Live events | Config v8 windows, active event in bootstrap, banner/theme; EVT-01; no economy modifier |
| Splitter | v9 disabled stone + forward base-reward split (targets 2, 50%); SPL-01; branching future |
| Sequence bound | v10 raises `maxTechnicalLength` to 10,000 (engine maximum) with matching caps; no 2,000-stone wall |
| Side games | v11 Merge Lab: TOPPLE feeds side turns, 5x5 merge board pays Domino turns, 2-month event; API + Side games screen (ADR-0038) |
| Public artifacts | `Dockerfile`, compose, production/privacy/terms runbooks; purchases external |
| Dependency/hygiene inventory | **4/4** static, **5/5** after build |
| Runtime URL/CDN/font scan | 422 text files scanned (196 runtime), 0 violations |
| Full wrapper (`scripts\offline-check.ps1`) | **10 of 10 stages passed** (adds architecture fitness, generated facts and the API contract) |
| CI (`.github/workflows/verify.yml`) | green on `main` |
| Release (`.github/workflows/release.yml`) | **v1.2.0** published with the zip and manifest |
| Live production | http://localhost:5080/ (v1.2.0; starts on the active config v11) |
| Live dev | http://localhost:5081/ and http://localhost:5081/dev/ |
| Live pilot | http://localhost:5082/ (multi-player with `X-Dev-User`) |
| History | `main` on `github.com/Almogsb/DominoRush`, private |

## Policy

The internal approval gate was withdrawn by the product owner on 2026-12-09. Public packages,
services and tools are allowed under their own licenses. Review the license of a new dependency and
record it in `THIRD_PARTY_NOTICES.md`; never commit secrets, player data or backups. The old
`APPROVED` / `PENDING` rows in `LICENSE_AND_APPROVALS.md` are historical.

## Next work

1. **External inputs only:** a real identity tenant/consent, internal-CA certificate, DNS name, host/firewall, and the code-signing certificate. The code, scripts, runbooks and local tests are complete.
2. **Post-v1 product tracks:** Splitter has a safe forward-split MVP (#17); full branching and Groups/social (#16) still need a written spec and product decision (ADR-0029/0031).
3. **GA execution and reviews:** work the phases and gates in `docs/GA_ROADMAP.md`; the live management surface is `http://localhost:5086/` from `docs/dashboard/project-state.json` (`docs/dashboard/README.md`), and every gate needs a `preview-shots.ps1` artifact reviewed by a named person.

M1-M3 code is complete; CI runs `scripts\offline-check.ps1` on every push and a `v*` tag publishes a release with the manifest SHA-256.

















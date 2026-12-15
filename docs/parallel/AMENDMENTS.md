# Amendments and contradiction resolutions

Every delta from the blueprint is recorded here or in an ADR. The blueprint is never edited.

## Contradictions

| ID | Contradiction | Resolution | Evidence | State |
|---|---|---|---|---|
| **X-01** | Published spec counts disagree (222, 228, 229, 231, 238, 257) and the browser suite is larger than documented | Counts are generated from source by `scripts/generate-doc-facts.ps1`; `DOC-01` keeps the two required files honest. The suite is **257** C# specs and **32** browser cases at the latest generation; `AGENTS.md`, `docs/PROJECT_TRACKING.md` and `STATUS.md`/`docs/ROADMAP.md` state the current count. Historical "at that milestone" lines are exempt by wording. | `docs/parallel/generated/FACTS.md`; `scripts/generate-doc-facts.ps1`; ADR-0034 | **closed for current claims**; the check is green and exits 0 with `-FailOnDrift` |
| **X-02** | Config v10 and ADR-0032 were described in the blueprint as commercial-schema and BFF records, but v10 is the 10,000-stone safety release and 0032 is that ADR | v9/v10 are frozen. v11 is the side-game event release (ADR-0038), ADR-0033 records bonus turns above capacity, and the commercial/monetization schema is a later version. ADR numbers are claimed in `OWNERSHIP.md` before writing. The parallel ADR collided at 0033 and moved to **0039**; the contract ADR collided at 0035, then 0038, and moved to **0040**. | `config/game-config.v10.json`, `config/game-config.v11.json`; `docs/adr/0033-*`, `0038-*`, `0039-*`, `0040-*`; `docs/parallel/OWNERSHIP.md` | **resolved** after two collisions |
| **X-03** | Blueprint locks Supabase Auth; `docs/global-launch.md` recommends Entra/Auth0 and notes Supabase is not a standard discovery provider | **Resolved by DEC-01**: standard OIDC (Entra External ID or Auth0) for v1; Supabase only behind a tested adapter. ADR-0035 ships a provider-agnostic server-side BFF; only the tenant is external. | `docs/adr/0035-auth-bff.md`; AUTH-09..AUTH-16; DEC-01 | **resolved** (tenant external) |
| **X-04** | Blueprint says "keep the TypeScript/ES-module client"; there is no TypeScript, no `package.json` | **Resolved by DEC-02**: JavaScript + JSDoc/`checkJs` + ESLint, no TypeScript build step for v1. The toolchain itself is still PX-13. | decision log; PX-13 | **resolved as a decision**; tooling pending |
| **X-05** | "Stateless API" is claimed while state is one JSON document and audit/snapshots are files | Statelessness is a migration outcome, not an assumption: snapshot + append-only log, shared audit/snapshots/identities and a DML-only runtime role. | `PostgresGameRepository.cs:29-72,117-194`; `docs/architecture.md:199` | **resolved as PX-27 scope**; not shipped |
| **X-06** | `form-action 'none'`, `font-src 'none'` and `connect-src 'self'` block planned checkout/analytics/fonts | Route external calls through same-origin endpoints or explicit per-route allowlists; the PWA has explicit `worker-src`, `manifest-src` and `media-src`. The font decision is part of PX-19 at G3. | `Http/SecurityHeaders.cs`; `SEC-08`; DEC-08 policy | **resolved as policy**; commercial origins and fonts at G3 |
| **X-07** | Auth pages use inline `<style>`/`<script>` under a self-only CSP, contradicting the docs' "no inline" claim | The BFF **deleted** `wwwroot/auth/{login,callback}.html`; sign-in is server-side. `SEC-08` checks the shipped pages and sees no inline code. | deleted auth pages; AUTH-09..16; SEC-08 | **resolved** |
| **X-08** | Tokens persist in `sessionStorage`; the client calls the IdP under `connect-src 'self'` | The BFF **deleted** `wwwroot/js/auth/oidc.js`; the session is an opaque HttpOnly cookie with CSRF, rotation and revocation. `api.js` keeps bearer support only for tooling. | `docs/adr/0035-auth-bff.md`; AUTH-09..16 | **resolved** |
| **X-09** | The blueprint rebuilds PWA/caching/branding work that already exists in the working tree | Audited and hardened, never rebuilt: the server replaces the fixed worker version with a build hash, precaches the exact `?v=` shell URLs, excludes `/api/`, `/auth/` and `/dev/`, caches a navigation only for the game shell, and keys the cache by the full URL. | `SEC-07`, `PWA-01..04` | **resolved**; the installed-client drill is recorded in STATUS |

## Delta index

| Delta | Where | Kind |
|---|---|---|
| Parallel lanes, waves, guilds and the interface freeze | `docs/adr/0039-parallel-execution-and-interface-freeze.md` | ADR |
| Generated facts as the single source of truth | `docs/adr/0034-generated-documentation-facts.md` | ADR |
| Server-side OIDC session | `docs/adr/0035-auth-bff.md` | ADR (identity stream) |
| Capacitor packaging | `docs/adr/0036-cross-platform-packaging.md` | ADR (packaging stream) |
| iOS strategy | `docs/adr/0037-ios-strategy.md` | ADR (packaging stream) |
| Contract-first HTTP API pack | `docs/adr/0040-contract-first-http-api-pack.md` | ADR |
| Machine-checked facts, contract routes and error registry | `scripts/generate-doc-facts.ps1`, `scripts/check-api-contract.ps1`, `contracts/` | Tooling/contract |
| Lane map, collision list, freeze register, ADR claims | `docs/parallel/OWNERSHIP.md` | Operating record |
| Server seams: options, static host, auth endpoint, headers, strict JSON | `src/DominoRush.Server/ServerOptions.cs`, `Http/StaticHost.cs`, `Http/AuthEndpoints.cs`, `Http/SecurityHeaders.cs`, `Http/StrictJson.cs` | PX-02 split |
| Declared layer graph and using-direction check | `src/DominoRush.Server/DominoRush.Server.csproj`, `scripts/check-architecture.ps1` | PX-04 fitness |
| Build-versioned service worker with the auth/dev/cache boundary | `Http/StaticAssets.cs`, `Http/StaticHost.cs`, `wwwroot/sw.js`, `SEC-07`, `PWA-03` | PX-11/PX-12 hardening |
| Release gate: verification and security scan before publish, safe version inputs | `.github/workflows/release.yml` | G-39/PX-29 |
| Client quality gate: ESLint defects/budgets + opt-in `checkJs` | `tools/web/`, `scripts/check-web.ps1`, `verify.yml` | PX-13 |
| Accessibility automation: axe-core against the real page in Edge | `tools/web/a11y.mjs`, `scripts/check-a11y.ps1`, `css/features.css`, `css/layout.css`, A11Y/VIS specs | PX-18 |
| Security, threat and architecture claims corrected to the shipped state | `docs/security-review.md`, `docs/threat-model.md`, `docs/architecture.md` | Doc truth (G-40) |
| Gate evidence template and G0 | `docs/parallel/gates/` | Operating record |

## New contradictions found during W0

| ID | Finding | Evidence | Next |
|---|---|---|---|
| X-10 | `PWA-02` checks the ICO image type at byte 1, but an ICO header is reserved (2 bytes), then type at byte 2, then count at byte 4. A valid `00 00 01 00` file fails the spec. | `SitePlatformSpecs.cs:160-176`; `icons/favicon.ico` begins `00 00 01 00` | L2/L7 to correct the spec, not the icon |
| X-11 | The manifest phone screenshot is 500x900 while the manifest first advertised 390x844; the manifest was corrected during the audit. | `manifest.webmanifest`; `icons/screenshot-phone.png` | re-run PWA-01 |
| X-12 | `DEP-06` hashed a `wwwroot/js/pwa.js` that changed during the run, because another stream was writing the file mid-suite. A later full run on a quiescent tree passed 238/238. | full run 2026-12-14 (red); `pwa.js` write at 23:46; quiescent run 2026-12-15 00:12 (green) | **resolved**: run the suite on a quiescent tree; no code change was implied |
| X-13 | A tag or dispatch could publish without verification or the security scan, and workflow inputs were spliced into PowerShell text. | `.github/workflows/release.yml` | **resolved**: a `verify` job runs `security-scan.ps1` and `offline-check.ps1` and `package` needs it; versions arrive through env with a strict pattern; the release job uses a `release` environment; every action is pinned to a commit SHA. Package signing still needs the external certificate (G-39). |
| X-14 | `STATUS.md` claimed the PostgreSQL adapter matches `docs/db/postgresql-schema.sql` (RLS, one transaction, 7 tables), which it does not. | `STATUS.md:16`; `PostgresGameRepository.cs:29-72,117-194` | **resolved**: STATUS now states the three implemented tables, startup DDL, missing RLS and separate run/state connections; the code gap is G-31/G-37 (PX-27) |

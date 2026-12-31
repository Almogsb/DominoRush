# Ownership and freeze register

> **2026-12-16 coordination update:** the 2.0 core is the v15 endless line (ADR-0041). Read
> `docs/parallel/2.0_RECONCILIATION.md` and the reconciliation plan before editing shared 2.0 paths. ADR-0041 is
> taken; the next free number is **0042**. The "v10 in flight" notes below are historical; v15 is active.

Status: interim; `.github/CODEOWNERS` routes every path to `@Almogsb` for review until the program
owner names one person per lane and signs the person column at G0. Until then the lane names are
accountability roles, not assigned people.

## Lane ownership

| Lane | Owns | Contract owner for |
|---|---|---|
| L0 | `docs/adr/`, `docs/parallel/`, `contracts/`, `.github/`, `scripts/offline-check.ps1`, `scripts/generate-doc-facts.ps1`, `scripts/check-api-contract.ps1`, `src/DominoRush.Server/ServerApp.cs` (composition root), `ServerOptions.cs`, current-count lines in `STATUS.md`/`docs/ROADMAP.md` at gates | API, error and idempotency contract; ADR numbering; docs facts |
| L1 | `src/DominoRush.Server/Auth/`, `Http/AuthEndpoints.cs`, auth/session endpoints, `wwwroot/auth/` (delete), `wwwroot/js/api.js` transport, auth specs, `docs/threat-model.md` | Auth/session contract |
| L2 | `wwwroot/index.html`, `css/`, `js/render/`, `js/presentation/`, `js/ui/`, `js/shared/`, `Http/StaticHost.cs`, manifest/SW/icons, static hosting, client performance | Design-token consumption; PWA/caching policy |
| L3 | `wwwroot/js/features/`, `css/features/`, `wwwroot/visual/`, art/audio assets, `config/seasons/`, `docs/UI_STYLE_GUIDE.md` | Design tokens, i18n keys, content |
| L4 | `Domain/Rules/WalletAndDraw.cs`, `Application/EconomyFeature.cs`, economy/config code, shop/pass/ads endpoints, `config/game-config.v*.json` | Config v11, ledger/product catalog |
| L5 | `Domain/Rules/SeasonLeaderboard.cs` and new social domain, social screens, CMS, live-ops config | Social/moderation, feature flags, event taxonomy consumers |
| L6 | `src/DominoRush.Infrastructure/`, telemetry middleware, `docs/deployment.md`, staging, k6/chaos, SRE docs | Event taxonomy, persistence/migration |
| L7 | `tests/`, `.github/workflows/`, `scripts/release-*.ps1`, store/compliance docs, support runbooks | Compliance matrix, release gates |
| L8 | Domino Rush 2.0 line core: `src/DominoRush.Domain/Config/LineConfig.cs`, `GameConfigValidator.Line.cs`, `Model/LineState.cs`, `Model/TowerState.cs`, `Rules/LineMath.cs`, `Rules/LineResolver.cs`, `Application/LineFeature.cs`, `TowerFeature.cs`, `CoreModeResolver.cs`, `Server/Http/LineEndpoints.cs`, `wwwroot/js/line/**`, `wwwroot/js/line/rocco.js`, `wwwroot/css/line.css`, `wwwroot/css/theme-2.0.css`, `wwwroot/images/ui/icons.svg`, `docs/2.0-art-direction.md`, `LIN-*`/`TWR-*`/`AttackLine*` specs | Line, attack and tower contract; v15 line sections |

A lane may change only its paths. A cross-lane change needs a contract change and the contract owner's
review, recorded in `AMENDMENTS.md`.

## Collision hotspots (split before parallel editing)

| File | Lanes that need it | State | Rule |
|---|---|---|---|
| `src/DominoRush.Server/ServerApp.cs` | L0 (composition root) | split in progress | `ServerOptions`, `StaticHost`, `AuthEndpoints`, `SecurityHeaders` and `StrictJson` are extracted. L0 owns the remaining wiring; L1/L2 edit their own files, not this one. |
| `src/DominoRush.Server/Http/ApiJson.cs`, `ApiResults.cs`, `ApiMethods.cs`, `HiddenDirectoryFileProvider.cs` | L0 | stable | Split from former `ApiInfrastructure.cs`; `SecurityHeaders` and `StrictJson` were already separate. |
| `wwwroot/js/api.js` | L1, L2 | stable | L1 owns transport; L2 consumes it. |
| `wwwroot/index.html` | L2, L3 | in flight (uncommitted) | L2 owns the shell and exposes frozen mount points; L3 never edits it. |
| `src/DominoRush.Infrastructure/FileGameConfigProvider.cs`, `LocalGameHost.cs` | L0, L4 | stable | The composition root (`LocalGameHost`) moved to its own file; config loading is L4. |
| `config/game-config.v*.json` | L4, L5, L8 | v15 active | v9ג€“v14 frozen; v15 is the line core and freezes at DG0; any balance change is a new vN file |
| `STATUS.md`, `docs/ROADMAP.md` | L0, concurrent in-flight owner | in flight | L0 updates current counts at gates only, with the generated number. |

## In-flight freeze register

These paths are uncommitted and were being edited while this pack was written (observed writes between
23:46 and 23:59 local on 2026-12-14). No second agent is registered on the parallel board, so the
author must be identified before a structural edit. The safe rule:

- **Do not rebuild** the PWA/static-delivery slice, the icons, the deployment stack or config v10.
- **Do not touch** `ServerApp.cs`, `index.html`, `app.js`, `api.js`, `sw.js`,
  `manifest.webmanifest`, `config/game-config.*.json`, the deploy files or the current-count lines
  while they are being edited.
- A lane that must touch one records an `AMENDMENTS.md` entry and waits for the write to settle
  (re-read the file and `git status` immediately before the edit).

| Path | State | Verified note |
|---|---|---|
| `src/DominoRush.Server/ServerApp.cs` | modified | static assets, compression, favicon, manifest wiring |
| `src/DominoRush.Server/Http/StaticAssets.cs` | untracked | fingerprinting and cache policy |
| `wwwroot/index.html`, `js/app.js`, `js/presentation/theme.js`, `css/app.css`, `wwwroot/visual/theme.default.json` | modified | branding, theme, PWA registration |
| `wwwroot/manifest.webmanifest`, `sw.js`, `js/pwa.js`, `js/offline.js`, `offline.html`, `css/offline.css`, `icons/` | untracked | PWA shell. The manifest screenshot size and the ICO spec were corrected; the worker now has a build-versioned cache and an auth/dev exclusion. Still uncommitted. |
| `tests/DominoRush.SpecRunner/Specs/SitePlatformSpecs.cs` | untracked | new SEC-07/08, PWA-01..03, A11Y-05/06, JS-THEME-03, DOC-01 |
| `config/game-config.v10.json`, `config/game-config.v11.json`, `docs/adr/0032-*`, `docs/adr/0033-bonus-turns-*`, `docs/adr/0038-side-games-*` | integrated | v10 frozen; v11 carries the first side-game event; both accepted product decisions |
| `deploy/`, `docker-compose.prod.yml`, `.env.example`, `Dockerfile`, `.dockerignore` | in flight | secrets only through environment |
| `docs/global-launch.md`, status/plan docs | in flight | counts and deployment claims |
| `tests/web/presentation-specs.js` | modified | browser suite grew from 31 to 32 cases during the audit |

## ADR number claims

Numbers are claimed here before the file is written, so two lanes cannot produce the same number.

| Number | Subject | State |
|---|---|---|
| 0032 | Sequence safety bound 10,000 | accepted (shipped) |
| 0033 | Bonus turns may exceed capacity | accepted (product owner, 2026-12-14) |
| 0034 | Generated documentation facts | accepted (this pack) |
| 0035 | Server-side OIDC sessions (BFF) | accepted (identity stream) |
| 0036 | Capacitor-first packaging | accepted (packaging stream) |
| 0037 | iOS shipping strategy | accepted (packaging stream) |
| 0038 | Side-game events with a two-way turn exchange | accepted (product owner, 2026-12-15) |
| 0039 | Parallel execution model and interface freeze | accepted (this pack) |
| 0040 | Contract-first HTTP API pack | accepted (this pack) |
| 0041 | First-person endless line core (v15) | accepted (Session A, 2026-12-16) |
| 0042+ | Next free | claim before writing |

Two collisions happened before the claim rule was in force: the parallel ADR was first written as 0033
(taken by bonus turns) and moved to 0039; the contract ADR was written as 0035 (taken by the BFF), then
0038 (taken by side games), and moved to 0040. Claim first, then write.

## Program owner sign-off

| Item | Needed from the owner | State |
|---|---|---|
| Lane accountable people | One name per lane | **delegated 2026-12-15** ("do what's best"): L0-L7 role-owned, L0 accountable for this pack until named people exist |
| Contract owner approval | API/error contract v1 | **delegated 2026-12-15**: route set, error registry and idempotency rules frozen as v1; deep response schemas remain additive |
| In-flight handoff | Confirm the author commits or hands over the slice | integrated in the working tree by the concurrent streams; **not committed** (mutating git commands are restricted in this session) |
| Decision owners | Product/legal/eng names for DEC-01..DEC-08 | recommendations accepted by delegation; named owners still preferred for G1+ |

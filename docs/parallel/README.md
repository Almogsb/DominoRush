# Parallel execution pack

Companion operating records for the parallel R&D strategy. The blueprint (`docs/ROADMAP.md` and the
planning companion, `1797282473047-domino-rush-parallel-rnd-strategy.md`) stays the master scope and is
never edited here. Every delta is an ADR, an entry in `AMENDMENTS.md`, or a decision record.

Status: **W0 (truth and contracts) in progress**. G0 is not passed; see `gates/G0.md`.

## Map

| Path | Purpose |
|---|---|
| `README.md` | Lanes, waves, guilds and the current status. |
| `OWNERSHIP.md` | Lane to path ownership, collision hotspots, in-flight freeze register, ADR number claims. |
| `AMENDMENTS.md` | Resolutions of the X-xx contradictions and every delta to the blueprint. |
| `DECISIONS.md` | DEC-01..DEC-08: status, recommendation, blocking lane and closure evidence. |
| `gates/README.md` | Gate rule and evidence template. |
| `gates/G0.md` | Current G0 evidence bundle and verdict. |
| `generated/FACTS.md` | Machine-generated counts and versions (PX-01); never hand-edited. |

Verification of the W0 enablers:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\generate-doc-facts.ps1 -Check
powershell -ExecutionPolicy Bypass -File scripts\check-api-contract.ps1
powershell -ExecutionPolicy Bypass -File scripts\check-architecture.ps1
npm ci --prefix tools\web
powershell -ExecutionPolicy Bypass -File scripts\check-web.ps1
```

## Lanes

| Lane | Mission | Primary paths |
|---|---|---|
| **L0** Program and contracts (spine) | Truth, contracts, ADRs, flags, integration | `docs/adr/`, `docs/parallel/`, `contracts/`, `.github/`, `scripts/offline-check.ps1`, status docs at gates |
| **L1** Identity and trust | Session, OIDC, guest/account, native auth, anti-cheat trust | `src/DominoRush.Server/Auth/`, auth endpoints, `wwwroot/auth/` (delete), `wwwroot/js/api.js` transport, `docs/threat-model.md` |
| **L2** Client platform and performance | PWA, packaging, asset pipeline, renderer, performance, a11y/i18n foundation | `wwwroot/index.html`, `css/`, `js/render/`, `js/presentation/`, `js/ui/`, `js/shared/`, manifest/SW/icons, static hosting |
| **L3** Experience and content | Art/UX, FTUE, screens, motion/audio, localization, content | `wwwroot/js/features/`, `css/features/`, `wwwroot/visual/`, art/audio assets, `config/seasons/` |
| **L4** Economy and monetization | Config vN, ledger, shop/pass/ads, receipts, fairness | `Domain/Rules/WalletAndDraw.cs`, economy/config code, `Application/EconomyFeature.cs`, shop/pass endpoints, `config/game-config.v*.json` |
| **L5** Social and live ops | Friends/teams/gifts, leaderboards, moderation, CMS, experiments | `Domain/Rules/SeasonLeaderboard.cs` and new social domain, social screens, CMS, live-ops config |
| **L6** Data, reliability and scale | Telemetry, staging, Postgres/Redis/queue, SLOs, load/chaos/DR, cost | `src/DominoRush.Infrastructure/`, telemetry middleware, `docs/deployment.md`, staging, k6/chaos, SRE docs |
| **L7** Assurance and release | CI/CD, QA automation, security testing, store compliance, release, support | `tests/`, `.github/workflows/`, `scripts/release-*.ps1`, store/compliance docs, support runbooks |

One accountable person per lane; one contract owner per interface; L0 owns integration. A lane may
change only its paths. See `OWNERSHIP.md` for the current collision hotspots.

## Waves and gates

| Wave | Focus | Gate |
|---|---|---|
| **W0** Truth and contracts | Baseline truth, contract pack, ADR amendments, server module split, threat-model delta, PWA audit, design tokens, economy model, event taxonomy, schema v11 design, CI skeleton | **G0** |
| **W1** Trust and shell | BFF session/CSRF, OIDC provider, guest/account, PWA/SW/manifest hardening, asset pipeline, tokens/components, config v11 schema + ledger, telemetry proxy, staging | **G1** |
| **W2** Playable vertical slice | Guest to account link, FTUE, one sandbox purchase, pass skeleton, one social action, read-only CMS, load harness | **G2** |
| **W3** Commercial loop | Full shop/pass/ads, receipts/refunds, social/teams/moderation, live-ops CMS, i18n, performance, security | **G3** |
| **W4** Store and scale | Android/iOS packaging, compliance artifacts, load/soak/chaos, horizontal scale, DR, cost | **G4/G5** |

A gate is an evidence bundle in `gates/GN.md` plus green checks. No gate passes on a document alone.

## Background guilds

| Guild | Cadence | Fails a gate when | Owner |
|---|---|---|---|
| GB-1 Contract and architecture fitness | Every PR | Any contract drift, unowned path, failing fitness test | L0 |
| GB-2 Security assurance | Every PR + nightly | Any high finding, new external origin, secret in diff, unsigned release | L1/L7 |
| GB-3 Performance and accessibility | Every PR + nightly | Any budget breach, new a11y violation, unapproved visual diff | L2/L3 |
| GB-4 Data and economy integrity | Nightly + per config change | Any drift, missing audit record, simulation outside guardrails | L4/L6 |
| GB-5 Reliability and cost | Nightly + weekly | SLO burn, failed restore, budget overrun | L6/L7 |

Each guild owns a dashboard, a runbook and a bot that can open a PR or issue. A guild that only
produces a report cannot fail a gate and therefore does not count.

## Current state (verified 2026-12-15)

- **G0 is passed**; the evidence bundle is `gates/G0.md`. G1..G5 are scaffolds with their required
  evidence and blockers.
- Facts and contract checks are implemented: `scripts/generate-doc-facts.ps1` (PX-01),
  `scripts/check-api-contract.ps1` (PX-03/CTR-01) and `scripts/check-architecture.ps1` (PX-04).
- The contract is frozen v1: **43 routes** (39 API + 4 auth) and **23 error codes**, all
  cross-checked against the code. Deep response schemas stay additive.
- ADR-0039 (operating model), ADR-0034 (generated facts) and ADR-0040 (contract pack) are recorded.
  Product decisions ADR-0033 (bonus turns) and ADR-0038 (side games) took the lower numbers first;
  the two collisions are recorded in `OWNERSHIP.md`.
- The last full spec run on a quiescent tree is **green**: **258 passed, 0 failed**; 32 browser specs
  in Edge headless. The full wrapper is **10 of 10** stages.
- Config v11 is active (Merge Lab side game); v10 stays frozen. The server-side OIDC BFF is shipped
  (`BffEndpoints`, `Sessions`, `OidcFlow`; AUTH-09..16) and the browser token path is deleted.
- PX-02 has extracted the seams: `ServerOptions.cs`, `Http/StaticHost.cs`, `Http/AuthEndpoints.cs`,
  `Http/BffEndpoints.cs`, `Http/SecurityHeaders.cs`, `Http/StrictJson.cs`. L0 owns the composition
  root, L1 the auth surface, L2 the static host; no file is owned by two lanes.
- PX-13 is done: `tools/web` pins ESLint 10, `globals` and TypeScript 5; `scripts\check-web.ps1`
  fails on client defects, size/complexity budgets and type errors in opted-in modules. `verify.yml`
  and the release `verify` job run it after `npm ci`.
- PX-18 is done for the main screen: `scripts\check-a11y.ps1` starts a throwaway server and runs
  axe-core in Edge (WCAG 2.0/2.1 A/AA); it found and we fixed a serious side-games badge contrast
  violation. It runs in both CI verify jobs.

## Rules for this directory

1. Never edit the blueprint or an existing accepted ADR; supersede it instead.
2. Claim an ADR number in `OWNERSHIP.md` before writing the file.
3. A new contradiction gets an `X-` id; a new decision gets a `DEC-` id and a `PX-` owner.
4. Gate evidence names the command, the result and the date; a document alone never passes a gate.
5. No secrets, player data, `.env` files or backups in this repository.

# G0 Backend gap assessment

Date: 2026-12-24
Owner: backend / architecture
Baseline: repository state at 2026-12-22 (`STATUS.md`: 351/351 specs, active config v18, 71 HTTP routes, file / SQLite / PostgreSQL stores, OIDC BFF, consent + pseudonymous analytics, local metrics, OpenAPI client generator)
Scope: what the existing authoritative .NET server gives the new **Tumble Kingdoms** product, what is missing, and how to grow it into the target modular monolith without a rewrite.

## 1. Executive summary

The existing .NET server is the right foundation and should be retained. It already proves the hard parts of an authoritative casual game backend: server-owned outcomes, idempotent mutations with request fingerprints, optimistic-concurrency revisions, immutable released configs, hash-audited history, deterministic replay, per-player wallets, rate-limited routes, OIDC BFF sessions, consent-gated analytics and generated contracts.

What is missing is **product domain**, not platform philosophy. The current modules implement the 2.0 line/build prototype (topple, line, tower, side games). Tumble Kingdoms needs new bounded modules for Tumble outcomes, double-entry wallet ledger, kingdom upgrades, raids/matchmaking, album/trade, guilds, weekly leagues, store/IAP, LiveOps scheduling, admin/support and a real telemetry pipeline.

**Recommendation:** keep the existing server as a modular monolith, add new modules behind `/v1/tumble/*` (and related resource names) in the same solution, keep the old web lab routes alive behind their current namespace, and promote storage in this order:

1. **G1:** PostgreSQL schema for the new modules + Redis for sessions/rate limits/locks; queue abstraction for async work.
2. **G1-G2:** move from file stores for Tumble/Kingdom/Social to Postgres; keep an in-process queue adapter for local dev and a managed queue in shared environments.
3. **G2-G3:** split only matchmaking and leaderboards if load tests prove a need; everything else stays in the monolith through soft launch.

## 2. What exists and can be reused

| Capability | Evidence in repository | How Tumble Kingdoms reuses it |
|---|---|---|
| Layered architecture | `DominoRush.Domain`, `Application`, `Infrastructure`, `Server`; `check-architecture.ps1` | New bounded modules follow Domain rules → Application use cases → Infrastructure adapters → HTTP endpoints |
| Authoritative outcomes | Server-side resolvers for topple/line/build with seeded streams (`src/DominoRush.Domain/Rules/*`) | Tumble outcome resolver, seed-derived weighted draw, ordered presentation timeline, golden vectors |
| Idempotency + revisions | Idempotency keys with request fingerprints, revision checks (`MetaMutations.cs`, specs) | Every Push, upgrade, raid, wreck, claim, trade, purchase uses the same pattern |
| Immutable config | Versioned `config/game-config.vN.json`, released versions frozen, validator (`GameConfigValidator*.cs`) | Versioned `tumble-config.vN.json` with schema + validator; config version recorded on every outcome audit |
| Audit and replay | Hash-audited history, deterministic replay, golden parity vectors | Outcome audit stores seed hash, outcome hash and full timeline; support can replay any Tumble exactly |
| Player stores | File, SQLite, PostgreSQL adapters with migrations and RLS on existing tables | Add Postgres schema + migrations for new tables; keep file/SQLite for local tests |
| API contract | `contracts/api.openapi.yaml`, route list, error registry, generated ESM client, route/contract checks | Version `/v1` routes, add Tumble/Kingdom/Social resources, regenerate Unity C# client from OpenAPI 3.1 |
| Auth / session BFF | Server-side OIDC BFF with HttpOnly session cookie, CSRF, rotation/expiry (`AuthEndpoints.cs`, AUTH specs) | Add guest-first identity + Apple/Google/email link; keep tokens off the client; adopt Play Integrity / App Attest at G2 |
| Consent and analytics | Consent defaults off, audited + revision checked; pseudonymous event sink; numeric allow-list | Extend event contract to Tumble KPI events; warehouse is analytical source of truth, server ledger stays authoritative |
| Metrics and ops | `/metrics` Prometheus text/JSON, slow-span ring, readiness probe, alert rules, runbooks | Add Tumble/ledger/queue/event metrics and SLOs; wire OpenTelemetry at G2 |
| Rate limiting and security baseline | Route rate limits, strict JSON, security headers, URL scan, security scan, DAST script | Apply per-route limits for Push/raid/trade/purchase; keep strict JSON and error codes |
| Verification harness | 351 spec runner, offline build, dependency inventory, generated facts, roadmap checks | Add Tumble golden vectors and ledger invariants to the same runner before G1 |
| Client generation | `tools/client/generate-client.mjs` from OpenAPI | Extend generator to emit C# contracts/source-generated JSON serializers for Unity |

## 3. Target architecture

**Shape:** modular monolith with explicit bounded modules, one process family per environment, PostgreSQL as source of truth, Redis for ephemeral state, a queue/stream for asynchronous work, object storage + CDN for content and catalogs, and an analytics warehouse fed by server-authoritative events.

| Module | Responsibility | Stores | Sync / async |
|---|---|---|---|
| Identity | Guest account, account linking (Apple, Google, email), sessions, bans | Postgres (players, identities), Redis (sessions, nonce) | Sync API; async ban/audit events |
| Profile | Display name, Rocco outfit, kingdom tier, preferences, accessibility | Postgres | Sync |
| Config / Catalog | Versioned Tumble, economy, events, offers, worlds; staged rollout; kill switches | Postgres + object storage/CDN | Sync read; async publish/invalidate |
| Tumble / Outcome | Validates Push intent, consumes Push, rolls server outcome, writes timeline + audit, commits rewards | Postgres (outcome audit, player state), Redis (short locks, rate) | Sync commit; async analytics |
| Wallet / Ledger | Double-entry balances for coins, gems, dust, pushes, shields, event points; idempotent credits/debits; reconciliation | Postgres (append-only ledger + balances) | Sync; async reconciliation jobs |
| Kingdom | Six landmarks × four steps per world; upgrade, repair, world completion, visual state | Postgres (keyed by player/world/landmark/step) | Sync; async event emission |
| Raid / Matchmaking | Rival pool by tier/activity/region, real-player-first, labeled Sparring fallback, vault calculation, revenge inbox, shields | Postgres (vault, raid records), Redis (pool presence) | Sync start/result; async matching suggestions |
| Album / Trade | Seven sets × nine cards, duplicate dust, craft, guild trade offers with daily limits | Postgres | Sync trade; async anti-collusion checks |
| Guild | 20-member guilds, roles, join/leave, gifting, chat (moderated), guild league, co-op Parade | Postgres; moderation vendor via queue | Sync membership; async moderation/events |
| Leaderboards | Weekly league brackets scored by crowns; friendships/regional brackets | Redis sorted sets + Postgres snapshot | Sync read; async weekly rollover |
| Store / IAP | Deterministic SKUs, store validation (Apple/Google APIs), refunds/chargebacks, purchase history, spend controls | Postgres; queue for receipts/webhooks | Sync intent + async receipt validation; webhook endpoints |
| LiveOps | Event scheduler (48h safety window), templates, calendars, milestones, season pass, remote config rollout/rollback | Postgres + object storage; Redis cache | Sync read; cron/worker for transitions |
| Admin / Support | RBAC console, dual control for currency grants and bans, player timeline, purchase lookup, compensation, audit log | Postgres (admin audit), separate access path | Sync; async export/approval |
| Telemetry | Server event contract, warehouse export, performance samples, anomaly alerts | Queue/stream → warehouse | Async only |

**Invariants:**
- Every wallet change has an idempotency key, reason code, source, actor, config version and ledger chain.
- Every Tumble outcome persists config version, lane, weighted-table version, seed (hashed/encrypted at rest as appropriate), ordered timeline and outcome hash.
- No client request field can set a balance, outcome, card, rank or reward amount.
- A negative balance, unexplained ledger delta, or outcome hash mismatch is a stop-the-line invariant failure.

## 4. Gap matrix

Priority: **P0** = required for G1 vertical slice; **P1** = required for G2/G3; **P2** = G4/global.

| Module | Existing coverage | Gaps for Tumble Kingdoms | Priority | Risk |
|---|---|---|---|---|
| Identity | OIDC BFF, sessions, cookie/CSRF, local dev identity | Guest-first accounts, Apple/Google/email linking, device/account merge, Play Integrity/App Attest, account deletion/export APIs | P0 linking; P1 store attestation | Medium |
| Profile | Basic player state in old modules | New profile fields, kingdom tier, Rocco outfit/theme, accessibility settings, locale | P0 | Low |
| Config / Catalog | Versioned game-config, frozen released versions, validator | Tumble config schema + validator, catalog manifest + version gating, staged rollout, kill switches, rollback endpoint | P0 | High (authority) |
| Tumble / Outcome | Seeded resolvers, idempotent commit, replay hashes | New three-lane table, Push wallet, ordered presentation timeline, outcome audit schema, golden vectors, lane selection endpoint | P0 | High |
| Wallet / Ledger | Per-player wallets + hash-chained crown ledger in prototype | Generic double-entry ledger for all currencies, reason codes, source refs, reconciliation job, invariant alerts, reconstructible balances | P0 | High |
| Kingdom | Old tower/kingdom prototype only | Six worlds × landmarks × steps, upgrade purchase, world completion, repais discounted, three visual states, crown/event-scoring hooks | P0 | Medium |
| Raid / Matchmaking | Old attack line + solo practice rivals | Real-player pool by tier/activity/region, capped vault steal, revenge inbox, labeled Sparring fallback, shield consumption, anti-farming limits | P0 for Sparring; P1 real pool | High (fairness/abuse) |
| Album / Trade | Old collection stubs/side games | Seven sets × nine cards, duplicate dust, craft, guild trade offer/accept with daily limits and server validation, anti-collusion | P1 (one set P0) | Medium |
| Guild | None in new product; old social stubs | Create/join/leave, 20-member cap, roles, gifting, moderated chat (vendor), guild league, co-op Parade | P1 | High (moderation) |
| Leaderboards | Old weekly league in build prototype | Bracket assignment by tier/activity, crown scoring from milestones/events, rollover, cosmetic+currency rewards, Redis cache | P1 (single bracket P0 optional) | Medium |
| Store / IAP | No real IAP; sandbox ad/pass only | SKU catalog, Apple/Google server validation, webhook refunds/chargebacks, purchase history, spend controls, sandbox mode, first-purchase gating | P1 sandbox; P1 real at G3 | High (money) |
| LiveOps | Config-driven event windows in prototype | Template engine (Tumble Rush, Vault Raid, Relic Hunt, Guild Parade), scheduler with 48h safety window, timezone/locale handling, season pass, rollback, kill switch | P0 one template; P1 two; P2 four + pass | High |
| Admin / Support | Dev panel and operators scripts only | RBAC admin console, dual-control grants/bans, player timeline, purchase lookup, refund/compensation, full audit log | P1 | Medium |
| Telemetry | Pseudonymous event sink, metrics, slow spans | Shared event contract with warehouse, server-side ledger reconciliation, performance samples, anomaly alerts on faucets/outcomes/win distributions | P0 events; P1 warehouse & alerts | Medium |
| Platform / infra | File/SQLite/Postgres for old tables, Docker, compose, runbooks | Postgres schema for all new modules + migrations + RLS; Redis; queue/stream adapter; object storage/CDN; OpenTelemetry; multi-AZ; load tests 10k/100k CCU | P1 | High |
| Client contracts | OpenAPI 3.1 + ESM generator | C# contract generation with source-generated JSON serializers; stable error registry additions; tracing headers | P0 | Medium |

## 5. Data model sketch (new tables)

Names are indicative; the migration files are the source of truth.

**Ledger (double-entry, append-only):**
- `ledger_accounts(player_id, currency, balance)` — materialized balance with `CHECK (balance >= 0)`.
- `ledger_entries(entry_id, player_id, currency, delta, reason_code, source_type, source_id, idempotency_key, config_version, created_at, prev_hash, entry_hash)` — append-only; `UNIQUE(player_id, idempotency_key, reason_code)`.
- `ledger_reconciliation(run_id, created_at, imbalance, status)` — daily reconciliation record.

**Tumble outcome audit:**
- `tumble_outcomes(outcome_id, player_id, config_version, lane, weighted_table_version, seed_ciphertext, outcome_hash, timeline_json, created_at)` — immutable; hash chain per player plus global audit log.
- `tumble_commits(idempotency_key PRIMARY KEY, player_id, request_hash, outcome_id, revision, created_at)`.

**Kingdom:**
- `player_worlds(player_id, world_id, unlocked_at, completed_at)`.
- `player_landmarks(player_id, landmark_id, step, damaged_until, updated_at)`.
- `kingdom_events(id, player_id, kind, landmark_id, step, cost, created_at)`.

**Social:**
- `rivals_vault(player_id, vault_coins, updated_at)`, `raids(raid_id, attacker_id, target_id, sparring, coins_stolen, created_at)`, `revenges(target_id, attacker_id, raid_id, status)`.
- `album_cards(player_id, set_id, card_id, copies, first_obtained_at)`, `relic_trades(trade_id, guild_id, from_player, to_player, offered_card, requested_card, status, created_at)`.
- `guilds(guild_id, name, tag, created_at)`, `guild_members(guild_id, player_id, role, joined_at)`, `guild_messages(id, guild_id, player_id, body_filtered, created_at)`.
- `league_brackets(bracket_id, week, tier)`, `league_scores(bracket_id, player_id, crowns, updated_at)`.

**Commerce and LiveOps:**
- `purchases(purchase_id, player_id, store, product_id, receipt_ref, price_usd, currency, status, validated_at, refunded_at)`.
- `live_events(event_id, template_id, starts_at, ends_at, config_version, state)`; `event_progress(event_id, player_id, points, claimed_tiers)`.

## 6. API and contract evolution

- Keep existing prototype routes intact for the web lab; add new Tumble Kingdoms routes under `/v1/tumble/...` (for example `POST /v1/tumble/push`, `GET /v1/tumble/state`, `POST /v1/kingdom/upgrade`, `POST /v1/raid/start`, `POST /v1/raid/result`, `POST /v1/wreck/start`, `POST /v1/album/craft`, `POST /v1/guild/trade`). Final names are locked in the G1 contract.
- Every mutating route requires: `Idempotency-Key`, an `expectedRevision`, a stable error code, and a response that returns the committed revision and any refreshed state.
- The Push response returns the **committed** timeline and rewards; the client must not start animation before a successful commit, and retries with the same key return the same timeline.
- Add tracing headers (`traceparent`) and request correlation; error bodies never include stack traces or PII.
- OpenAPI 3.1 remains the contract source; generate the Unity client and server DTOs from it; contract tests fail on drift.

## 7. Non-functional targets and gates

| Area | Target | Gate | Notes |
|---|---|---|---|
| API latency | p95 <300 ms | G2 / G3 | Push and ledger writes measured separately from read paths |
| Availability | 99.9% soft launch; 99.95% global | G3 / G4 | Multi-AZ Postgres, health/readiness, rollback drill |
| Scale | 10k CCU alpha; 100k CCU global readiness; architecture validated toward 1M DAU | G2 / G4 | Load test Push + ledger + raid + league read paths |
| Reconciliation | 0 unexplained ledger deltas daily | G1 onward | Stop-the-line alarm |
| Config rollback | <10 minutes live | G3 onward | Staged rollout + kill switch drill |
| Crash-free | ≥99.5% soft launch; ≥99.7% global | G3 / G4 | Client + server error contract |
| RTO / RPO | Documented and drilled | G4 | Restore game day, regional-failure game day |

## 8. Risks

| Risk | Why it matters | Mitigation |
|---|---|---|
| New modules accrete in the old prototype shape | Authority and auditability erode; later rewrites | Enforce module boundaries, port specs and ledger invariants from G1; architecture fitness check on new projects |
| Postgres schema migration from three old tables to 20+ new tables | Data loss or long freeze | Add versioned migrations; new modules use new tables; old prototype data stays in its tables; migration tests on throwaway Postgres as today |
| Ledger bugs create currency | Social games die from broken currencies | Double-entry append-only ledger with idempotency, unique constraints, hash chain, daily reconciliation, invariant tests and alerts |
| Matchmaking and anti-farming | Empty pools or unfair raids destroy trust | Real-player first, labeled Sparring, capped vault steal, rate limits, velocity/anomaly rules, revenge inbox |
| Purchase fraud and refunds | Chargebacks and platform risk | Server-side receipt validation, webhook idempotency, velocity checks, purchase history, spend controls |
| Operational surface grows faster than tooling | Team burns out and incidents multiply | Admin console and LiveOps authoring early (G1 minimal, G2 real), external managed observability, runbooks before real money |
| Scope of modular monolith sprawls | Team slowdown | Module ownership, explicit interfaces, split only matchmaking/leaderboards if load tests justify |

## 9. Sequencing

**G0 (this document):** gap assessment, ledger/outcome schema sketch, simulator. No server changes required for G0 beyond the G0 simulator artifacts.

**G1 vertical slice:**
1. `Tumble` module with versioned config (`g0-tumble-v1` promoted to v1 after G1 tuning), Push wallet, three-lane outcome resolver, ordered timeline, outcome audit and golden vectors.
2. Double-entry ledger for coins, pushes, shields, dust, cards and relics; reconciliation test.
3. Kingdom module for Sunny Valley (six landmarks × four steps) and discounted repair.
4. Raid/Wreck against labeled Sparring with vault, shields and revenge inbox; no real-player pool required for G1.
5. One relic album set, dust and craft.
6. One event template driven by config; shop in sandbox; guest account linking; minimal admin support read view; golden replay parity.

**G2 alpha:**
1. Postgres schemas + migrations for all P0/P1 modules; Redis sessions/rate limits; queue adapter.
2. Real-player matchmaking (tier/activity/region), guilds (20), gifting, trading with limits, weekly league, two event templates, season pass, 27 cards, IAP and rewarded-ad sandbox, 10k CCU load test, security review, localization pipeline.

**G3 soft launch:**
1. Real IAP/receipts/refunds, analytics warehouse, attribution/consent, LiveOps calendar with rollback and kill switch, admin/support tools with RBAC and dual control, on-call runbooks, 100k-ready load test plan.

**G4 global readiness:**
1. Full 36 landmarks / 63 cards / four templates + pass, guild co-op event, moderation vendor live, DR game day, penetration test, 100k CCU load test, 10-12 languages, multi-AZ.

**G5:** scale-out only where load tests or team ownership prove the need (matchmaking, leaderboards); keep the rest of the monolith unless measured.

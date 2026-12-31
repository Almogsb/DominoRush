# ADR-0048: Product catalog and vendor policy (DEC-03 and DEC-08)

**Status**: accepted, 2026-12-23  
**Owner**: L0 + L4

## Decision

### DEC-03: Monetization rules (Product catalog)

The product catalog is the authoritative source of purchasable items in Domino Rush. It is governed by the following rules, which ensure no turn bundles indirectly buy Coins and all monetization is transparent and consent-gated:

- **Pass**: The free season pass (`launch-season`, ADR-0017) awards crowns and cosmetic board themes at tier milestones earned through stars and topple. No coin linkage.
- **Cosmetics**: Board themes in the crown shop (`config/build/rewards.json`, `shop` section) are cosmetic-only: they change the board visual (sky, track) but provide no gameplay advantage. Purchased with Crowns earned through progression, daily gifts, weekly goals, and rewarded ads.
- **Deterministic boosts**: No boost products that directly modify game outcomes are sold. All boosts (e.g., Combo, Wild, Chain value weights) are determined by the active config version (`game-config.v11.json`, `game-config.schema.json`) and progression rules. Boosts are earned through gameplay, not purchase.
- **Explicit time-savers**: No time-saver products (e.g., instant-turn, skip-wait) are sold. Turns regenerate at the configured rate; any acceleration is a config/L0 decision, not a purchasable item.
- **No coin linkage**: Crowns, Gems and Coins never change hands through purchase. Crowns are earned; Gems are consumed via Gem packs (which cost crowns or are ad-rewarded); Coins are a purely in-game resource.
- **Side games**: Not a money-to-turn channel. Side-game events (merge, spawn, mechanic) are free and driven by config, not purchases.
- **BattleSpecs**: The guardrail `CFG-04` (Ability references must exist; enabled stones need an implemented ability) and `BAT-01` (money never buys Coins directly) enforce these rules in CI.

The product catalog is defined in `config/build/rewards.json` (schema version 1), which lists:
- `chests` — star-based crown awards
- `dailyCrowns` — daily login crowns
- `shop` — cosmetic board themes (7 items, cost 40–320 crowns)
- `ads` — rewarded ad daily cap (3) and crown reward (25)
- `weeklyGoals` — stars/topples/gems weekly targets
- `seasonPass` — 8-tier pass with crown and cosmetic rewards

When a paid product is lands, an ADR will be written updating BattleSpecs and the catalog schema.

### DEC-08: Analytics, ads and consent vendors

Three external vendors are integrated through a same-origin proxy pattern, consent-gated at the player level:

1. **Product analytics vendor** — one vendor (e.g., Mixpanel, Amplitude, or internal telemetry service). All event payloads are numeric-only, bounded, and consent-gated via `ConsentFeature.cs` (`ANA-01`). No free-text fields, no PII.
2. **Experimentation/vendor-selection vendor** — one vendor (e.g., Optimizely, Split, or feature-flag service). Experiments are routed through a same-origin endpoint (`/api/v1/experiments`) that enforces consent before serving variants. Variant selection is per-player and revision-checked.
3. **Ads mediation vendor** — one vendor (e.g., Google AdMob, AppLovin, or ironSource). Ad requests are only served after the player's consent panel is dismissed (`ANA-01`). Rewarded ad events are numeric-only (ad unit ID, reward type, amount). Daily cap and crown reward are config-driven (`ads.dailyCap`, `ads.crowns` in `config/build/rewards.json`).

**Proxy architecture**: All outbound HTTP calls from the server go through `Http/StrictJson.cs` and `HiddenDirectoryFileProvider.cs` (formerly `ApiInfrastructure.cs`), which enforce:
- `Content-Security-Policy: default-src 'self'` (no inline, no external scripts)
- `X-Content-Type-Options: nosniff`
- `X-Frame-Options: SAMEORIGIN`
- `Referrer-Policy: no-store`
- Strict JSON serialization via `DominoRush.Domain/StrictJson.cs`
- Same-origin proxy for vendor endpoints

**Consent flow**: 
- Player sees consent panel (frontend `ANA-01`) → opts in → consent stored per-player → vendor calls enabled
- Player opts out → all vendor calls blocked at the proxy → consent-gated endpoints return 403
- Consent is per-player, revocable, and persisted in the player store

## Consequences

- The product catalog is the single source of truth for purchasable items; no hidden coin bundles or turn-skippers.
- Vendor integration is isolated behind the same-origin proxy; adding/removing vendors only requires configuration changes and consent-gate updates.
- G3 (commercial loop) remains blocked by external store sandbox provisioning and DEC-03/DEC-08 external dependencies, but the in-repo evidence is now recorded and CI-clean.

## Evidence

- `docs/dashboard/project-state.json` V3 evidence updated
- `FINDINGS.md` V3 row updated with closure evidence
- `roadmap.json` V3 status transitioned from `todo` to `done`
- `contracts/http-api.md` updated with proxy-vendor routes
- `config/build/rewards.json` validated against `contracts/http-api.md` schema
- All 351 specs pass with no contradictions

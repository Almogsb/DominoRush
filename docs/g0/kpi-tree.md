# G0 KPI tree and validation scorecard

Date: 2026-12-24
Owner: product / analytics
Status: G0 baseline; targets are testable hypotheses to calibrate in simulation and soft launch
Related: `docs/g0/competitor-teardown.md`, `docs/g0/economy-model.md`, `docs/g0/soft-launch-market-recommendation.md`

## 1. North Star metric

**Weekly Engaged Builders (WEB):** the weekly count of active players who, in the same UTC week:

1. complete at least one landmark upgrade, and
2. complete at least three social or raid actions from: raid launched, wreck launched, gift sent, relic trade completed, guild co-op event contribution.

Why WEB and not DAU, revenue or spins:

- It combines **progression** (a landmark upgrade) with **social habit** (three social actions), which are the two behaviors the product needs to sustain revenue and word of mouth.
- It cannot be inflated by raw session count or by lurking in menus.
- It maps to the design pillars: every push builds a place; friends make the economy.
- It is computable server-side from wallet, kingdom and social ledgers, not from untrusted client events.

**Supporting North Star inputs:**
- Upgrades per weekly active player (target: ≥4.0 by global).
- Social actions per weekly active player (target: ≥5.0 by global).
- Share of weekly actives reaching WEB (target: ≥35% at soft launch, ≥45% at global).

## 2. KPI tree

```mermaid
flowchart TD
  WEB["North Star: Weekly Engaged Builders (WEB)"]
  WEB --> ACQ["Acquisition & Reach"]
  WEB --> ACT["Activation (FTUE)"]
  WEB --> RET["Retention"]
  WEB --> ENG["Engagement & Progression"]
  WEB --> SOC["Social & LiveOps"]
  WEB --> MON["Monetization"]
  WEB --> QUA["Quality & Trust"]

  ACQ --> A1["Installs by source / creative"]
  ACQ --> A2["CPI, CTR, IPM"]
  ACQ --> A3["Organic / ASO share"]

  ACT --> B1["First Push < 15 s"]
  ACT --> B2["First landmark upgrade < 90 s"]
  ACT --> B3["First raid < 3 min"]
  ACT --> B4["First relic card in session 1"]
  ACT --> B5["FTUE completion"]
  ACT --> B6["Sticker / notification consent after value"]

  RET --> C1["D1"]
  RET --> C2["D7"]
  RET --> C3["D30"]
  RET --> C4["Sessions per DAU"]
  RET --> C5["Daily time per DAU"]
  RET --> C6["Comeback sessions after returner offer"]

  ENG --> D1["Pushes per DAU"]
  ENG --> D2["Pushes to next landmark"]
  ENG --> D3["Landmark upgrades per WAU"]
  ENG --> D4["World completion rate / time"]
  ENG --> D5["Lane mix (Fortune/Relics/Guard)"]
  ENG --> D6["Coin balance distribution"]

  SOC --> E1["Guild join / guild participation"]
  SOC --> E2["Raid & wreck actions per DAU"]
  SOC --> E3["Shields gained / broken, revenge rate"]
  SOC --> E4["Relic trades & gifts"]
  SOC --> E5["Event participation / claim rate"]
  SOC --> E6["League participation"]

  MON --> F1["Payer conversion"]
  MON --> F2["ARPDAU / ARPPU"]
  MON --> F3["Offer funnel (first-purchase after social win)"]
  MON --> F4["Rewarded ad opt-in & share of revenue"]
  MON --> F5["D30 ARPPU"]
  MON --> F6["Refund / chargeback rate"]

  QUA --> G1["Crash-free sessions"]
  QUA --> G2["API p95 latency"]
  QUA --> G3["Availability"]
  QUA --> G4["Cold start"]
  QUA --> G5["CSAT / support contacts per 1,000 DAU"]
  QUA --> G6["Config rollback time"]
```

## 3. Target scorecard

These are the gate targets from the product plan. Gate decisions use at least two independent cohorts and segment by market, acquisition source, payer status and device tier.

| Area | Metric | Soft-launch gate (G3) | Global target (G5) | Owner |
|---|---|---|---|---|
| Onboarding | FTUE completion | ≥85% | ≥88% | Product / UX |
| Onboarding | First landmark upgrade in session 1 | ≥80% | ≥85% | Product / economy |
| Onboarding | First Push within 15 s | ≥90% | ≥92% | UX |
| Retention | D1 | ≥40% | 45-50% | Product / UA |
| Retention | D7 | ≥18% | 22-25% | Product / LiveOps |
| Retention | D30 | ≥7% | 10-12% | Product / LiveOps |
| Engagement | Sessions per DAU | ≥4 | 5+ | Product |
| Engagement | Average daily time per DAU | ≥15 min | 20-30 min | Product |
| Engagement | Pushes per DAU (bounded by regen) | 7-12 | 8-14 | Economy |
| Social | Guild participation among DAU | ≥30% | ≥40% | Social |
| Social | Invite acceptance | ≥10% | ≥15% | Growth |
| Social | Weekly raid/gift actions per DAU | ≥3 | 5+ | Social |
| LiveOps | Event participation among DAU | ≥40% | 50-60% | LiveOps |
| Monetization | Payer conversion | ≥2.5% | 3-6% | Monetization |
| Monetization | ARPDAU (blended test markets) | ≥$0.15 | $0.25-$0.45 | Monetization |
| Monetization | Rewarded-ad share of revenue | ≤35% | 20-30% | Monetization |
| Monetization | D30 ARPPU | — | $15-$25 | Monetization |
| Unit economics | D180 LTV/CAC | ≥1.0 | ≥1.5 | Growth / finance |
| Quality | Crash-free sessions | ≥99.5% | ≥99.7% | Tech / QA |
| Quality | API p95 latency | <300 ms | <300 ms | Backend / SRE |
| Quality | Availability | ≥99.9% | ≥99.95% | Backend / SRE |
| Quality | Cold start | <5 s | <5 s | Client |
| Support | Refund / chargeback rate | <2% / <0.5% | <1% / <0.3% | Support / finance |
| Support | CSAT | ≥85% | ≥90% | Support |
| Content | Config rollback time | <10 min | <10 min | LiveOps |
| Content | Worlds ready ahead of live | — | 2 | Content |

## 4. Funnel definitions and proxy metrics

### 4.1 Acquisition

- **Install:** first authenticated session with a new account.
- **Creative source:** attribution provider plus store/referrer fallback; never infer from client-only parameters.
- **Proxy for early creative read:** install-to-first-Push rate and install-to-session-1-landmark-upgrade rate; both are available without waiting for D7.

### 4.2 Activation (FTUE)

The scripted first session has measurable checkpoints:

| Step | Target | Event / property |
|---|---|---|
| Client boot to interactive home | <5 s cold start | `session_start` (`cold_start_ms`, `device_tier`) |
| First Push tapped | <15 s from first input | `ftue_step` (`step: first_push`, `elapsed_ms`) |
| First landmark upgrade | <90 s | `landmark_upgrade` (`first_upgrade: true`, `elapsed_ms`) |
| First raid shown and launched | <3 min | `raid_start` (`sparring: true`, `ftue: true`) |
| First relic card granted | Before session end | `relic_card` (`ftue: true`) |
| FTUE complete | ≥85% of new players | `ftue_step` (`step: complete`) |
| Notification / tracking permission requested | Only after a value moment | `ftue_step` (`step: consent_prompt`) with prior value event |

### 4.3 Retention

- **D1:** player starts a session on day 1 after install (calendar day in player's local timezone).
- **D7 / D30:** same definition on day 7 / day 30, with install day = day 0.
- Segment by market, device tier, payer segment, acquisition source, FTUE completion and guild membership.
- Report both **classic retention** (played on day N) and **rolling retention** (played on or after day N). Gate on classic unless stated otherwise.
- **D1 proxy before launch:** share of first-session players who complete a landmark upgrade and start a second session within 24 hours in closed testing.

### 4.4 Engagement and progression

- **Pushes per DAU:** server-counted Tumble commits (not client taps).
- **Pushes to next landmark:** median and p75 pushes between landmark upgrades, by world and landmark.
- **Economy health:** coin faucets by source, sinks, median balance, top-decile balance, time-to-next-landmark by cohort.
- **Lane mix:** Fortune/Relics/Guard share; target 50-65% / 20-35% / 10-25% by engaged players. Extreme skew is a UX or tuning signal.
- **Near-goal rate:** share of pushes after which the player can afford the next landmark step within three pushes; this is the "clear near-term goal" proxy.

### 4.5 Social and LiveOps

- **Guild participation among DAU:** guild members who perform at least one guild action in the last 7 days divided by DAU.
- **Weekly raid/gift actions per DAU:** raid launched + wreck launched + gift sent + relic trade + guild event contribution, deduplicated per action id.
- **Raid/wreck fairness:** incoming actions blocked by shields, revenge invites accepted, damage repaired, complaints per 1,000 raids.
- **Event participation:** DAU that entered an event; **claim rate:** eligible players who claimed at least one milestone.
- **League participation:** players with at least one crown contribution in the weekly bracket.

### 4.6 Monetization

- **Payer conversion:** paying players / DAU (and / MAU) by cohort.
- **ARPDAU:** net revenue after store fees and refunds / DAU.
- **Offer funnel:** `offer_show → offer_open → purchase` per SKU and segment; first-purchase offer only after first social win (raid or landmark completion).
- **Ad funnel:** `ad_offer → ad_start → ad_reward`; opt-in rate, daily cap hits, share of revenue; ads must never be required to progress.
- **Spend controls and refunds:** purchase history, refund/chargeback rate, CSAT on purchase issues.

### 4.7 Quality and trust

- Crash-free sessions and ANR rate from crash reporting; client health sampled with `performance_sample` (fps, memory, thermal state, device tier).
- Server SLOs: API p95 <300 ms, 5xx rate, queue lag, ledger reconciliation delta (must be zero unexplained), config version served.
- Trust guardrails: support contacts per 1,000 DAU, negative-sentiment volume, ad-pressure complaints, top-payer revenue concentration, raid-farming reports.

## 5. Event contract mapping

Single analytics contract shared by client, server and warehouse. Client events are not trusted for wallet, purchase or reward decisions; the warehouse joins client events to server ledger facts by `player_id`, `session_id`, `request_id` and server timestamp.

Core events (from the product plan) and key properties:

| Event | Emitted by | Key properties |
|---|---|---|
| `session_start` | client + server | `platform`, `app_version`, `config_version`, `device_tier`, `cold_start_ms` |
| `ftue_step` | client + server | `step`, `elapsed_ms`, `completed` |
| `push_refill_offer_shown` | client | `source`, `pushes_missing`, `cooldown_state` |
| `lane_select` | client + server | `lane`, `from_lane`, `screen` |
| `tumble_start` | server | `lane`, `config_version`, `push_balance_before` |
| `tumble_result` | server | `outcome`, `coins`, `relic_cards`, `shield_gained`, `raid_id`, `wreck_id`, `seed_hash`, `outcome_hash`, `timeline_events` |
| `landmark_upgrade` | server | `world_id`, `landmark_id`, `step`, `cost`, `balance_after`, `first_upgrade` |
| `world_complete` | server | `world_id`, `days_since_install`, `total_upgrades` |
| `raid_start` / `raid_result` | server | `target_id`, `sparring`, `stolen_coins`, `vault_before`, `vault_after`, `capped` |
| `wreck_start` / `wreck_result` | server | `target_id`, `sparring`, `shield_broken`, `landmark_damaged`, `repair_cost` |
| `shield_gain` / `shield_break` | server | `source`, `shields_after`, `incoming_kind` |
| `relic_card` | server | `set_id`, `card_id`, `duplicate`, `dust_after`, `source` |
| `relic_trade` | server | `set_id`, `card_given`, `card_received`, `guild_id`, `daily_trade_index` |
| `guild_join` | server | `guild_id`, `method`, `member_count_after` |
| `league_result` | server | `bracket`, `crowns`, `rank`, `reward_tier` |
| `event_enter` / `event_claim` | server | `event_id`, `template_id`, `track`, `milestone`, `points` |
| `offer_show` | client + server | `sku`, `placement`, `experiment_bucket` |
| `iap_purchase` | server | `sku`, `price_usd`, `currency`, `store`, `receipt_valid`, `refunded` |
| `ad_offer` / `ad_reward` | client + server | `placement`, `network`, `completed`, `cap_state` |
| `error` | client + server | `code`, `surface`, `retryable`, `route_label` (no PII) |
| `performance_sample` | client | `fps_p50`, `fps_p10`, `memory_mb`, `thermal_state`, `draw_calls`, `scene` |

Mandatory dimensions on every event: `player_id` (pseudonymous), `account_age_cohort`, `kingdom_tier`, `world_id`, `payer_segment`, `country`, `app_version`, `config_version`, `experiment_bucket`, `platform`, `device_tier`.

Privacy: no IDFA or personal data before consent; consent state is a server fact; analytics consent defaults off; deletion/export requests propagate to the warehouse.

## 6. Experiment and decision rules

- **Pre-register** primary metric, guardrails, sample size, minimum detectable effect and duration before launch.
- **Mutually exclusive buckets** per experiment; holdouts persist for at least one full retention window (D7 for early tests, D30 for monetization).
- **Guardrails:** crash-free sessions, refunds, ad pressure, support contacts per 1,000 DAU, top-payer revenue concentration, negative-sentiment volume.
- **Stop rules:** if a test harms any guardrail beyond its pre-agreed threshold, roll back without waiting for the primary read.
- **Gate decisions:** use two independent cohorts; never extend a soft launch to "fix" retention without a written hypothesis and a stop date.

## 7. Dashboard and operating cadence

| Cadence | Review | Owner | Artifacts |
|---|---|---|---|
| Daily (live) | Health, crashes, revenue, support queue, economy alarms, config version | LiveOps lead | Daily ops sheet |
| Daily (soft launch) | FTUE funnel, D1 cohort curve, push/coin flow, ad pressure | Product + analytics | Cohort dashboard |
| Weekly | D1/D7/D30 cohorts, experiment readouts, faucet/sink review, content readiness, UA creative performance | GM + product + growth | Weekly review pack |
| Per release | Go/no-go checklist, staged rollout, rollback owner, post-release review | Release manager | Release checklist |
| Per season | Content retrospective, balance pass, KPI target reset | Creative + product | Season readout |
| Monthly | LTV/CAC by market and source, support/refund trend, privacy/SDK inventory | Finance + ops + legal | Monthly business review |

## 8. Instrumentation acceptance before G1 playtest

- All core events above have schema tests in staging and on device; QA validates every event property.
- Server ledger and analytics reconcile for a synthetic 100-player test: coin faucets/sinks, purchases, ad rewards and relic grants match exactly.
- Dashboards render onboarding funnel, economy flow, social actions, event funnel and performance sample without manual exports.
- Consent-off installs emit no analytics events and no advertising identifiers.
- PII-free logging verified by scan; no player names, emails or raw chat in logs or analytics.

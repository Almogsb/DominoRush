# G0 Funding and staffing envelope

Date: 2026-12-24
Owner: production / finance planning
Status: planning envelope for stage-gated approval. All figures are indicative USD planning ranges, not quotes, payroll commitments or investment advice.
Related: product plan §7, `docs/g0/soft-launch-market-recommendation.md`, `docs/g0/legal-privacy-risk-memo.md`

## 1. Recommendation

**Fund G0 and G1 only now, with a staged option on G2-G5.** The vertical slice must prove fun, FTUE, retention signals, device performance and legal viability before committing to global content and UA. A 10-14 person senior core can take the product through G1; the team scales to 20-30 at G2-G3 and 40-55 plus external partners at global.

Recommended funding structure:

| Tranche | Covers | Amount (base) | Released when |
|---|---|---:|---|
| Tranche 0 | G0 completion (prototype, device spike, legal/trademark pre-checks) | $0.5M | Now |
| Tranche 1 | G1 vertical slice | $2.5M | G0 exit gate passed |
| Tranche 2 | G2 alpha / MVP | $5.0M | G1 gate passed (playtest + D1 proxy + 60/30 fps + no P0) |
| Tranche 3 | G3 soft launch incl. test-market UA | $5.5M | G2 gate passed (feature complete, 10k CCU, compliance checklist) |
| Tranche 4 | G4 global readiness | $11.0M | Two soft-launch cohorts meet G3 gates |
| Tranche 5 | G5 global launch and first 6 months of scale | $12.0M+ (UA variable) | Global readiness review signed |
| **Total to end of G4** | | **~$24.3M** (range ~$17.6M-$30.9M) | |

If the G1 fun gate fails, stop at Tranche 0+1 and iterate or stop the project. If the G3 retention/unit-economics gate fails after two cohort cycles, stop UA and iterate or stop — never use global launch to "fix" an unproven soft launch.

## 2. Cost assumptions

- **Blended fully loaded cost per FTE-month:** low $14k, base $18k, high $24k. Includes salary, benefits, payroll taxes, equipment, software seats and a share of overhead. This is a planning average; a Tel Aviv/Eastern-Europe heavy mix lands lower, a US West Coast heavy mix higher. Contract/outsourcing is budgeted separately.
- **Durations:** G0 2 months (6-8 weeks); G1 ~5.5 months; G2 ~5.5 months; G3 ~5 months; G4 ~6 months; G5 first 6 months. Durations are evidence-driven, not calendar promises; gates cannot be skipped by adding people.
- **Contingency:** 10-15% on non-headcount lines; not added to headcount.
- **Excluded:** founder equity, taxes above the loaded rate, office build-out if a physical studio is required, acquisitions, and global UA beyond the stated G5 range.
- **AI/tooling** (crash reporting, analytics warehouse, remote config, moderation, CDN, managed Postgres/Redis, support desk) is bought, not built; line items below.

## 3. Team envelope by phase

Roles follow the product plan §7. Numbers are core FTEs; fractional roles are shown as fractions.

| Function | G0 (2 mo) | G1 (5.5 mo) | G2-G3 (10.5 mo) | G4 (6 mo) | G5 live (first 6 mo) |
|---|---:|---:|---:|---:|---:|
| Executive producer/GM, creative director, product director | 2 | 2.5 | 3 | 3.5 | 3.5 |
| Game design, economy/monetization, content, narrative | 1 | 2.5 | 6 | 8 | 8 |
| UX research, UX/UI design, UX writing | 0.5 | 1.5 | 2.5 | 3.5 | 3.5 |
| Art direction, 3D/character/tech art, animation/VFX, UI art | 1 | 4.5 | 10 | 15 | 15 |
| Audio direction, sound design, composition (contract-heavy) | 0.25 | 0.75 | 1.5 | 2 | 2 |
| Unity client engineering, tools, graphics/performance | 1 | 2.5 | 7.5 | 11 | 11 |
| Backend, data platform, SRE/DevOps, security | 1 | 2 | 5 | 7.5 | 7.5 |
| QA automation, manual/device QA, release management | 0.25 | 1.5 | 4 | 6 | 6 |
| LiveOps, community, customer support, moderation | 0 | 0.5 | 4 | 6.5 | 6.5 |
| UA/performance marketing, ASO, creative production | 0 | 0.5 | 3 | 5 | 5 |
| Legal, privacy/compliance, finance/revenue ops (fractional) | 0.5 | 0.5 | 0.75 | 1.5 | 1.5 |
| **Core FTE total** | **~7.5** (heavy fractional) | **~19** planned peak; 10-14 senior core with contract support | **~28 peak; 20-30 band** | **~45 peak; 40-50 band** | **~45-55 band** |

Notes:
- G0 is deliberately tiny and senior: a producer/GM, product/economy, client, backend, art direction and fractional legal/QA. Most G0 deliverables can be produced by 5-7 people plus a device-spike contractor.
- G1 headline is 10-14 core people; the peak includes short contract bursts for modular art kits, animation/VFX and audio. Do not staff G1 to G2 levels.
- G2-G3 grows QA, LiveOps, moderation and UA only as the gate data justifies; the 20-30 band assumes external partners for support overflow, moderation and part of UA creative.
- G4-G5 assumes a 40-55 person live team plus external partners. Hire the senior core first; outsource modular environment art, animation/VFX support, localization, device testing, chat moderation, customer support overflow and part of UA creative production.

## 4. Phase budget envelope

All figures USD thousands.

| Line | G0 | G1 | G2 alpha | G3 soft launch | G4 global readiness | G5 first 6 months |
|---|---:|---:|---:|---:|---:|---:|
| Core headcount (loaded) | 250 | 1,190 | 2,280 | 2,520 | 4,550 | 5,100 |
| Contract art / animation / VFX | 0 | 350 | 800 | 700 | 2,200 | 2,000 |
| Audio (middleware, SFX, music, VO-light) | 0 | 60 | 150 | 150 | 300 | 300 |
| Localization & LQA | 0 | 20 | 100 | 150 | 250 | 200 |
| QA devices, device farm, playtests | 20 | 100 | 150 | 150 | 250 | 250 |
| Cloud, CDN, managed Postgres/Redis/queue | 5 | 40 | 180 | 350 | 700 | 900 |
| Analytics, attribution, remote config, crash, support, moderation vendors | 5 | 80 | 300 | 550 | 900 | 1,100 |
| Tools, seats, engine/plugin licenses, hardware | 30 | 120 | 180 | 200 | 250 | 250 |
| Legal, trademark, privacy, pen test, compliance | 60 | 140 | 200 | 300 | 450 | 300 |
| UA creative production & market pre-tests | 0 | 50 | 200 | 500 | 1,000 | 1,500 |
| Paid UA (test markets / global scale) | 0 | 0 | 0 | 1,500 | 1,500 | 5,000 (range 3,000-10,000) |
| Contingency (10-15% non-headcount) | 30 | 150 | 350 | 450 | 900 | 1,200 |
| **Phase total** | **~400** | **~2,300** | **~4,890** | **~7,520** | **~13,250** | **~18,100** |

Reconciling the phase totals to the funding tranches (which exclude global scale): G0 ~$0.4M-$0.7M; G1 ~$1.8M-$3.2M; G2 ~$3.5M-$6.0M; G3 ~$4.0M-$7.0M including test-market UA; G4 ~$8.0M-$14.0M. The table's base sits at the upper-middle of each range; the funding tranches include a small buffer and round to approval-friendly numbers.

**Monthly burn (base):** G0 ~$150k-$250k; G1 ~$300k-$450k; G2 ~$650k-$900k; G3 ~$800k-$1.1M (excluding one-off UA spikes); G4 ~$1.4M-$2.0M; G5 ~$2.0M-$3.0M plus variable UA.

## 5. External partners: buy, do not build

| Capability | Why buy | Budget line | Gate |
|---|---|---|---|
| Analytics warehouse + product analytics | Faster dashboards, trusted joins | Analytics vendor | G1 |
| Attribution (consent-aware) + SKAdNetwork/AdAttributionKit | UA measurement | Attribution vendor | G2/G3 |
| Remote config / experimentation (or extend own service) | Staged rollout and kill switches | Remote config vendor or backend module | G2 |
| Crash reporting and performance monitoring | Device health, ANR, thermal | Crash vendor | G1 |
| Managed PostgreSQL, Redis, queue/stream, CDN, object storage | Uptime, backup, multi-AZ | Cloud/managed services | G1-G2 |
| Chat moderation / filtering | Safety and platform compliance | Moderation vendor | G2/G3 before chat |
| Customer support desk | Ticket SLAs, macros, refunds | Support vendor | G2/G3 |
| Localization management | 10-12 languages | L10n vendor | G2-G4 |
| Penetration test and security review | Store/enterprise/compliance | Contract security firm | G2/G4 |
| Modular environment art, animation/VFX, audio | Variable load | Contract studios | G1-G4 |
| Device testing / QA farm | Device matrix coverage | Contract QA | G1-G4 |

## 6. Hiring sequence (senior core first)

1. **Now (G0):** GM/executive producer, product director/economy, Unity tech lead, backend tech lead, art director (fractional or full), legal/privacy liaison (fractional), QA/release lead (fractional). Contract: Unity 6 device-spike engineer.
2. **G1 start:** senior Unity gameplay engineer, technical artist/animator, VFX/particle specialist, 3D environment artist lead, server engineer (Tumble/ledger), UX/UI designer, UX researcher (fractional), audio designer/composer (contract), QA automation.
3. **G1 mid:** content/economy designer, narrative/UX writer, second 3D artist, liveops/backend engineer for events/config, community/support lead (fractional).
4. **G2:** second client engineer, performance engineer, backend engineers for social/album/guild/league, SRE/DevOps, QA automation + manual QA, LiveOps manager, moderation/support lead, analytics/data engineer, UA/creative lead, ASO specialist.
5. **G3-G4:** scale art (modular kits), animation/VFX, UI art, additional Unity engineers, security engineer, customer support agents, community managers, UA creative producers, localization manager.
6. **G5:** keep the senior core; add liveops/support/moderation/UA in line with cohort volume and revenue, not ahead of it.

Critical roles that must be named, not left as shared duties: **LiveOps lead** before G2; **on-call/incident owner** and **support/moderation owner** before real money at G3; **security owner** for the G4 pen test and DR game day.

## 7. Cost levers and sensitivity

| Lever | Saving | Trade-off |
|---|---|---|
| Eastern-Europe/Israel/remote-heavy senior mix at $14k-$16k loaded | 15-30% headcount | Coordination time zones; need strong leads |
| Contract art kits instead of in-house art team at G1 | Lower fixed burn | Art iteration speed and consistency risk; art director must be in-house |
| One Tier-1 + two Tier-2 soft-launch markets | Lower test UA burn | Representativeness risk; use two cohorts before global |
| Delayed chat (canned quick-chat only through G3) | Avoids moderation scaling cost early | Slower guild identity; collect feedback before paying for chat |
| Remote config vendor vs own module | Lower engineering cost early | Data control/portability; keep server-side authority |
| Fewer worlds at global launch (stay at 3 for one quarter) | Lower content cost | Faster follow-up cadence required to keep top-chart players engaged |

**Sensitivity:**
- A 10% headcount increase for 6 months adds ~$0.25M-$0.4M in G1-G2 and ~$0.8M-$1.2M in G4.
- A $0.10 ARPDAU miss at 50k DAU is ~$150k/month revenue; this is why gates exist before global UA.
- A 2-week gate slip at G1-G2 costs ~$150k-$450k in burn.

## 8. Funding decision requested from the product owner

1. Approve **Tranche 0 ($0.5M)** to finish G0: Unity greybox prototype and device spike (currently blocked by missing Unity Editor/device access), external playtest, trademark/counsel pre-checks.
2. Approve **Tranche 1 ($2.5M)** conditionally on G0 exit gate; do not release before the gate.
3. Agree the **G1/G3 stop rules** in writing into the funding charter (product plan §6 and §9).
4. Name the **producer/GM** accountable for the G0 exit gate and the **LiveOps lead** accountable before G2.

## 9. What the money buys by gate

| Gate | Buyer outcome | Evidence |
|---|---|---|
| G0 | Proof of loop and business case | Unity greybox prototype, device spike data, simulator report, teardown, KPI tree, backend gap, legal/privacy memo, this envelope, soft-launch recommendation |
| G1 | Final-quality one-world vertical slice | Checkpoints in product plan §6: ≥80% FTUE completion, ≥70% would-play-again, ≥60% recall domino fantasy, D1 proxy ≥35%, 60/30 fps, no P0 |
| G2 | Soft-launch feature complete | 3 worlds, guilds/trading/league, 2 event templates, pass, 27 cards, sandbox IAP/ads, 10k CCU, security review, compliance checklist |
| G3 | Validated test-market cohort data | Two cohorts meeting D1/D7/D30, payer conversion, ARPDAU, LTV/CAC and crash-free gates |
| G4 | Global launch readiness | 6 worlds/36 landmarks/63 cards, 4 templates + pass, guild co-op, 10-12 languages, 100k CCU, DR game day, pen test, store/legal sign-off |
| G5 | Global launch and scale | Launch scorecard meets KPI targets, LTV/CAC ≥1.5, sustainable content and liveops cadence |

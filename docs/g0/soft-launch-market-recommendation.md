# G0 Soft-launch market recommendation

Date: 2026-12-24
Owner: growth / product
Status: G0 recommendation for the G3 soft launch. Final market selection happens after G2 gate, UA vendor selection and counsel review.
Related: `docs/g0/kpi-tree.md`, `docs/g0/funding-staffing-envelope.md`, `docs/g0/legal-privacy-risk-memo.md`

## 1. Recommendation

Run the G3 soft launch in **three markets**:

1. **Canada** — the Tier-1 anchor.
2. **Philippines** — high-volume, Android-first Tier-2 market.
3. **Mexico** — high-volume LATAM Tier-2 market with a Spanish-speaking cohort.

Do **not** launch globally until two independent cohorts in these markets meet the G3 gates in `docs/g0/kpi-tree.md` and the product plan. Do not use a single market or a single cohort to decide global launch.

## 2. Selection criteria

| Criterion | Why it matters | Weight |
|---|---|---:|
| Store/payment maturity (iOS + Android) | Can test real IAP, receipts, refunds and ad mediation | 20% |
| Volume and CPI level | Enough installs for cohort reads without burning the G3 budget | 20% |
| Language/locale fit | English-first at G3, with one Spanish cohort to exercise localization/RTL-ready pipeline | 15% |
| Android/iOS mix | The flagship/minimum device tiers and thermal gates must be tested on real Android volume | 10% |
| Payment behavior and ARPDAU ceiling | Need a market that can show paying behavior at realistic price tiers | 10% |
| Fraud and data-quality risk | Attribution integrity, refund/chargeback, install fraud | 10% |
| Time zone / ops coverage | Soft-launch ops and support can cover the calendar | 5% |
| Regulatory/privacy complexity | Manageable consent/ATT and privacy setup at G3 | 5% |
| Competitive intensity | Readable social-casual landscape; not dominated by one title's 100% share | 5% |

## 3. Market shortlist and rationale

### Canada (recommended Tier-1 anchor)

- **Strengths:** mature iOS/Android mix, high ARPDAU ceiling, English-speaking majority plus a French-speaking cohort that exercises localization early, strong payment behavior, relatively low fraud, time zone overlaps with US and European ops teams.
- **Weaknesses:** higher CPI than Tier-2; smaller volume than the US, so sample sizes need a longer run or a larger UA budget.
- **Why anchor here:** it is the best proxy for a Tier-1 global market while keeping localization and legal scope to English/French. It gives a conservative ARPDAU and payer-conversion read.

### Philippines (recommended Tier-2 volume market)

- **Strengths:** very high Android share and install volume, English widely used in app stores, low CPI, strong social/messaging culture that fits guilds, gifting and invite loops, good test of mid/low-end Android devices and thermal limits.
- **Weaknesses:** lower ARPPU than Tier-1, payment mix shifts toward prepaid/e-wallets, fraud and install-quality checks must be tight, time zone requires shifted ops coverage.
- **Why include here:** it gives statistically useful D1/D7 and social-action cohorts quickly, and stresses the minimum-device performance tiers.

### Mexico (recommended Tier-2 localized market)

- **Strengths:** large Spanish-speaking mobile population, Android-heavy with growing iOS, meaningful mid-tier monetization, strong social-casual engagement; exercises the Spanish localization, number/currency formatting and LATAM payment rails before global.
- **Weaknesses:** payment infrastructure and fraud controls need local attention; lower ARPDAU than Canada; CPI and creative localization require testing.
- **Why include here:** it is the best single LATAM proxy for a 10-12 language global launch and a second independent cohort with a different language and payment profile.

### Considered but not recommended for G3

| Market | Why not at G3 | When to consider |
|---|---|---|
| United States | 5-10× the CPI; a G3 soft launch cannot buy enough cohorts without distorting learning | G4/G5 global launch; pre-test creatives only |
| Australia | Good Tier-1 proxy but smaller volume and higher CPI than Canada; time zone overlap with Canada | Alternative Tier-1 anchor if Canada CPI spikes |
| Germany / Japan | Strong ARPDAU but high localization, support and compliance overhead before the loop is proven | G4/G5 |
| Brazil | Excellent volume and social fit, but Portuguese localization and payment/fraud setup should follow a first LATAM learn from Mexico | G4/G5 or swap with Mexico if payment data favors it |
| India | Huge volume but low ARPDAU, regulatory/payment complexity and install-quality risk | G4/G5 monetization tests only if at all |
| Poland / Nordics | Good Tier-2 testing markets, but smaller volume than Philippines/Mexico | Alternative test markets for EU time zones |

## 4. Reference cell design

The three markets form a deliberately mixed cell:

| Market | Role | Language | Platform focus | Expected read |
|---|---|---|---|---|
| Canada | Tier-1 anchor, ARPDAU + payer conversion | English (French secondary) | iOS + Android balanced | Conservative revenue ceiling and retention quality |
| Philippines | Tier-2 volume, Android + social loops | English | Android-first | Fast D1/D7, guild/invite acceptance, low-end device performance |
| Mexico | Tier-2 localized, LATAM proxy | Spanish | Android-heavy | Localization quality, payment behavior, social engagement |

No market gets a separate product build. All three run the same server config with the same event templates; only UA creative, language packs, store listings and pricing tiers are localized. If a market-specific promotion is tested, it ships through the remote-config audience segment, not a client branch.

## 5. Sample sizes and duration

- **Duration:** 8-12 weeks from first real-money build, with a planned read after each full weekly cohort and a gate decision after two independent cohorts. Do not decide on a single weekend or a launch-week spike.
- **Install target (planning):** 25k-40k installs in Canada, 60k-100k in the Philippines, 40k-70k in Mexico over the window, subject to CPI and G2 capacity. Sample sizes are a planning estimate; the analytics plan will compute the exact per-metric sample needed for D1/D7/D30 and payer conversion confidence.
- **Daily active base at read:** at least 5k-10k DAU blended across the three markets at steady spend; if DAU is below that, extend the window rather than extrapolate.
- **Cohort rule:** a cohort is valid only if it has at least 4 weeks of follow-up for D7/D30 reads (D30 requires day-30 observation) and stable UA pacing for its install week.

## 6. Test-market operating plan

| Area | G3 approach |
|---|---|
| Build | One Android + iOS build, same config version across markets; staged rollout starts at Canada only for 1 week to shake out payments, then adds Philippines and Mexico |
| Pricing | Localized price tiers; real currency shown; monitor price-tier conversion and refunds per market |
| Payments | Validate Apple/Google server receipts and webhooks in Canada first; daily refund/chargeback review in all three |
| Ads | Opt-in rewarded only; mediation network set checked per market; verify consent-mode signals and cap behavior |
| Localization | English (Canada/Philippines) + Spanish (Mexico); number/currency formatting locale-aware; French store listing optional in Canada at launch, full UI French only when localization is ready |
| UA | Start with 3-5 creative angles from `competitor-teardown.md`; measure IPM/CPI/install-to-first-Push; no scale until D1/D7 read is stable |
| LiveOps | Run the launch calendar for all three markets on the same event clock (UTC); verify time-zone rollover and 48h scheduler safety window |
| Support | English + Spanish macros; support hours covering Manila, Mexico City and Toronto; escalation path for moderation and payment issues |
| Analytics | Same event contract; dashboards segmented by market, language, platform, device tier, acquisition source, payer status; exclude install fraud before reads |
| Experiments | Mutually exclusive server-side buckets; holdouts persist through D30; no overlapping experiments on the same funnel step |

## 7. Budget and pacing

- **G3 UA test-market budget:** $1.0M-$2.5M total across 8-12 weeks, weighted roughly 45% Canada, 30% Philippines, 25% Mexico initially; rebalance by CPI and signal quality.
- **Pacing guardrail:** do not exceed a daily spend that would make one week's cohort exceed 25% of the total G3 UA budget. Stop spend in any market if fraud rate, refund/chargeback rate or crash-free sessions cross guardrails.
- **Kill rule:** if blended D1 is below 30% after two full weeks with clean attribution, pause UA and fix FTUE before spending further.
- **Scale rule:** increase spend only after a cohort meets D1, D7 and payer-conversion floors; never scale UA to compensate for weak retention.

## 8. Gate decision rules

| Gate | Pass condition | Action if missed |
|---|---|---|
| Market health (week 2) | Crash-free ≥99.5%; API p95 <300 ms; payment success >97%; fraud <3% installs | Pause the affected market, fix, re-enter |
| Early retention (week 3) | D1 ≥35% blended and trending to 40%; FTUE completion ≥85% | Iterate FTUE/onboarding, creative, early economy |
| G3 gate (two cohorts) | D1 ≥40%, D7 ≥18-20%, D30 ≥7-8%, payer conversion ≥2.5%, ARPDAU ≥$0.15, LTV/CAC ≥1.0, crash-free ≥99.5% | Do not go global; iterate or stop per plan §9 |
| Global readiness trigger | G3 gate met for two consecutive cohorts; content runway two worlds + one season; G4 evidence in progress | Prepare G4 global-readiness plan and launch calendar |

Segment every gate read by market, language, platform, device tier, acquisition source and payer status. A blended pass that hides one failing market is not a pass for that market; either fix it or exclude it from the global rollout plan.

## 9. Risks and mitigations

| Risk | Mitigation |
|---|---|
| Canada CPI is too high to buy cohorts | Cap spend; use creative tests and organic/ASO; swap in Australia as Tier-1 anchor only if CPI is prohibitive |
| Philippines install fraud / low payment quality | Pre-install fraud vendor checks, device/account velocity rules, exclude suspicious installs from cohorts, reconcile store revenue |
| Mexico payment mix and localization issues | Local price tiers, payment-method analytics, Spanish LQA before launch, support macros; swap Brazil only with a localization/payment readiness review |
| Three markets triple ops load | Shared event clock, same build/config, small support team with macros, weekly ops review; one ops calendar |
| Soft-launch results are not representative of Tier-1 | Treat Canada as the Tier-1 read; use Philippines/Mexico for volume and performance; do not extrapolate their ARPDAU to global |
| Data privacy/consent differences | Same consent flow and server consent state in all markets; counsel pre-check for Canada/Mexico; no IDFA before consent |
| Competitive response or seasonal noise | Avoid launching during a major competitor event week; track competitor calendars; use two cohorts and stable pacing to reduce noise |

## 10. Next steps after G0

1. Validate CPI and volume assumptions with two UA vendors using creative prototypes at G1 (small creative pre-test, no store launch).
2. Confirm localization scope (English, Spanish, French) and payment/refund requirements for Canada, Philippines and Mexico at G2.
3. Pre-register experiment readouts and sample-size calculations with the analytics owner before G3.
4. Prepare store listings, age ratings, privacy labels and support macros per market in G4 readiness.
5. Re-score this recommendation at the G2 gate with updated CPI, market volumes and competitor calendars; record any change with rationale.

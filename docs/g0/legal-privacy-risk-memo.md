# G0 Legal and privacy risk memo

Date: 2026-12-24
Owner: product / legal liaison
Status: G0 risk memo for internal planning. **This is not legal advice.** Engage qualified counsel in each launch market before monetization, before shipping the Tumble, and before any paid UA.
Related: `docs/g0/economy-model.md`, `docs/g0/kpi-tree.md`, `docs/g0/competitor-teardown.md`

## 1. Purpose and scope

This memo identifies the legal, platform, privacy and trust risks that could block or delay a top-chart social-casual launch, and assigns design mitigations and gates. It covers the launch product **Domino Rush: Tumble Kingdoms**: a free-to-play mobile game on iOS and Android with a fixed-cost three-lane Tumble, kingdom progression, raids/wrecks/shields, album collection and guild trading, deterministic IAP bundles, a season pass, opt-in rewarded ads, guild chat and live events.

It does not cover every jurisdiction or replace market counsel. Items marked **counsel** require written advice before the relevant gate.

## 2. Risk register

| # | Risk | Exposure | Severity | Mitigation in design | Gate / owner |
|---|---|---|---|---|---|
| L1 | Tumble is perceived as a slot machine or gambling | App-store ratings (Teen vs Mature/17+), ad-platform policy, consumer-protection scrutiny, payment processor review, press and review sentiment | High | No wagers, no bet levels, no multipliers bought with money, no cash-out, no real-money redemption; fixed-cost Push; clear "How rewards work" page; no slot/casino art; domino physical metaphor; legal review before monetization | Counsel before G1 playtest material and before G3 real money; product |
| L2 | Paid random pulls or loot-box-adjacent offers | Loot-box disclosure laws (e.g., Belgium/Netherlands-style rules, platform odds rules, ratings-board disclosures), consumer-protection risk, chargebacks | High | Launch catalog has **no paid random pulls**; deterministic bundles, pass and cosmetics only; any future paid push bundle requires legal sign-off, published odds, regional controls and spend caps | Product + counsel; G3 catalog review |
| L3 | Minors and age rating | COPPA/GDPR-K equivalents, platform families policies, ad restrictions, inability to personalize or retarget | High | Target 13+/Teen and older; no child-directed marketing; age gate/neutral rating; personalization and ads gated by consent; no chat for known minors beyond canned messages or vendor moderation policy | Product + counsel; G2/G3 |
| L4 | Privacy and consent (GDPR/UK GDPR, CCPA/CPRA and similar) | Fines, store rejection, inability to run UA, trust damage | High | Data minimization; consent defaults off; consent state on server; ATT/consent prompt after value moment; no IDFA or personal data before consent; privacy policy and terms; DPA/SDK inventory; retention schedule; DSAR/delete/export flows | Counsel + backend; privacy review before G1 device test with analytics, before G2 staging, before G3 |
| L5 | UGC and guild chat | Moderation obligations (e.g., platform UGC rules, online-safety laws), harassment, CSAM/illegal content escalation | High | 20-member guilds; vendor moderation/filtering from G2; report/block/mute; no image or voice chat; canned quick-chat plus moderated text; clear community rules; escalation runbook; no chat for under-13 | Ops + vendor + counsel; moderation vendor live before G3, chat disabled until then |
| L6 | Trading, gifting and fraud | Real-money trading (RMT) black markets, collusion/alt-account farming, chargebacks, gambling-like wagering via trades | Medium-High | No external or real-money trading; guild-only trades with daily limits, server validation and value caps; anti-collusion detection; account linkage/device velocity checks; no tradeable premium currency | Backend + risk; G2 controls, G3 monitoring |
| L7 | Raids and wrecks (player harm) | Perceived loss, harassment via targeting, "pay-to-win" backlash, platform complaints | Medium | Raid takes capped share of vault (production savings), never wallet; wrecks temporary with discounted repair and rebuild reward; shields; no permanent loss or paid-item removal; matchmaking by tier/activity/region; report/block; Sparring clearly labeled | Product + backend; G1 design review |
| L8 | IAP, refunds and consumer protection | Chargebacks, store removal, consumer-authority action (pricing transparency, dark patterns, auto-renew) | Medium-High | Real currency shown for real-money purchases; no gem-equivalent confusion; deterministic contents; purchase history; spend controls; refund support; no dark-pattern countdowns or loss-framed offers; no subscription auto-renew at launch (season pass is one-time or clearly disclosed) | Commerce + counsel; G3 real-money review |
| L9 | Ads and tracking | ATT violations, ad-network policy, child-directed ad rules, consent mismatches | Medium | Opt-in rewarded ads only; no interstitials in core loop; no ads in purchase flows; ad SDK inventory; consent-mode signals to mediation; cap and frequency limits; never required to progress | Growth + counsel; G2/G3 |
| L10 | IP, trademarks and trade dress | Name conflict, character/art similarity claims, competitor trade-dress complaint | Medium-High | Trademark search and clearance for "Domino Rush", "Tumble Kingdoms", Rocco and logo before art lock; original art bible and toy-box style; do not copy competitor layouts/assets; document asset provenance and licenses | Counsel + creative; search before G1 art lock, clearance before G3 |
| L11 | Accessibility | Accessibility legislation (e.g., European Accessibility Act for consumer services from 2025), store accessibility tags, review sentiment | Medium | Reduced motion, high-contrast UI, text scaling, colourblind-safe emblems, subtitles for Rocco lines, audio sliders, haptic toggle, 44-48 pt targets, no unsafe flashing; accessibility statement | UX + QA; G1 baseline, G3 audit |
| L12 | Data retention, deletion and portability | DSAR backlog, regulatory findings, store privacy-label mismatch | Medium | Account deletion and export flows; documented retention; PII-free logs; pseudonymous analytics IDs; SDK/subprocessor inventory; data map maintained | Backend + counsel; G2 |
| L13 | Platform-specific integrity and payments | Fraud, tampered clients, receipt replay, jailbreak/root abuse | Medium | Server authority; Play Integrity / App Attest; Apple App Store Server API / Google Play Developer API validation; webhook idempotency; rate limits; device/account velocity rules | Backend + security; G2 attestation, G3 real money |
| L14 | Event and offer scheduling errors | Wrong price, wrong reward, missing event, broken calendar | Medium | Config validation, staged rollout, 48-hour safety window, "no event is better than a broken event" kill switch, rollback <10 min, audit log | LiveOps + backend; G2/G3 |
| L15 | Support and moderation staffing | Harmful content response delays, poor CSAT, regulatory escalation | Medium | Named LiveOps lead; moderation vendor; support SLA; playbooks for harassment, self-harm, CSAM/illegal content escalation, purchase disputes; on-call before real money | Ops; G3 |

## 3. Gambling / loot-box analysis (design position)

The launch Tumble is deliberately designed to sit outside gambling definitions in major markets:

- **No consideration beyond fixed access.** A Push costs one replenishing Push; there is no wager, no bet ladder, no variable stake and no ability to buy a random outcome with real money at launch.
- **No prize of value.** Rewards are virtual, non-transferable outside in-game guild presents/trades, and have no real-money redemption or cash-out.
- **No paid random pulls at launch.** Paid catalog items are deterministic: bundles, passes, cosmetics, boosts and event products with fixed contents.
- **Transparent rules.** A "How rewards work" page explains lanes, weights, pity windows, raid caps and shield behavior in plain language. We publish outcome probabilities or a clear description of the weighted tables, even where not legally required.
- **No casino presentation.** No slot reels, coins-with-cash iconography, jackpot language in store creative, or betting metaphors. "Jackpot" in code/config may be renamed in player-facing copy (for example "Chain Bonanza") after legal review.
- **Regional controls ready.** If a market's counsel or regulator treats any feature as gambling-adjacent, we can disable the feature by remote config/kill switch without an app release.

**Open questions for counsel:**
1. Do the three-lane choice and visual "big moment" presentation raise any gambling-perception issue in our priority markets even without wagers?
2. Is guild card trading with duplication dust and no real-money exchange acceptable in all target markets, or do some require restrictions?
3. What age rating and store questionnaire answers should we submit for a 13+ game with simulated social competition, loot-box-adjacent-free randomness and UGC chat?
4. What odds/probability disclosures and record-keeping should we maintain for the free Tumble and events?

## 4. Platform policy checklist

| Area | Apple App Store | Google Play | Plan |
|---|---|---|---|
| Payments | In-app purchase via StoreKit; no external payment links in app unless entitled | Play Billing; regional alternatives where eligible | Real currency shown; deterministic SKUs; no misleading gem pricing |
| Loot boxes | Odds disclosure required for randomized items purchased with money | Odds disclosure and age-rating rules | No paid random pulls at launch; publish free-Tumble probability explanation |
| Privacy | Privacy nutrition labels, ATT prompt, SDK disclosures | Data safety form, consent, families policy | Consent-gated analytics; SDK inventory; no data before consent |
| UGC | Moderation, reporting, blocking, EULA | UGC policy, moderation, reporting | No chat at launch; vendor moderation + report/block before chat/soft-launch |
| Accounts | In-app account deletion | Data deletion and account deletion | Deletion/export flows from G2 |
| Ads | No misleading ads; ATT; kid rules | Families/ad policy; ad fraud | Opt-in rewarded only; no interstitials; cap/day |
| Ratings | Age-rating questionnaire accuracy | IARC/content rating accuracy | Counsel + product sign-off before submission |
| Permissions | Just-in-time permission prompts | Sensitive permissions policy | Notifications after value moment; no contacts/location required |

## 5. Privacy-by-design requirements

1. **Data map and minimization:** collect only what is required for account, gameplay, purchases, support and consented analytics. Do not collect contacts, precise location or advertising identifiers before consent.
2. **Consent management:** server-side consent record with timestamp, version and scope (analytics, personalization, ads). Default off. Denial must not block play.
3. **ATT / tracking:** explain value after a value moment; never pre-tick; respect denied tracking with non-personalized measurement.
4. **Logs:** no PII, chat bodies, emails or tokens in logs or analytics; pseudonymous player IDs; retention windows by log class.
5. **DSAR and deletion:** authenticated in-app deletion with grace period, export package, propagation to warehouse/vendors, support playbook.
6. **Vendors/subprocessors:** maintain a current SDK and subprocessor inventory with purpose, data types, retention and DPA status; review every new dependency per repository policy.
7. **Children:** no child-directed positioning; age gate where required; if a player is identified as under the digital-consent age, disable personalized ads/analytics and UGC chat and apply regional parental-consent rules.
8. **Security:** server authority, encryption in transit, secrets management, least-privilege admin with RBAC and dual control, pen test and DAST before real money and G4.
9. **Retention:** defined schedule for gameplay audit (needed for support/fairness), analytics, purchase/tax records and deletion requests.

## 6. Social, UGC and safety design commitments

- Guild chat is off until a moderation vendor is live and playbooks are staffed. Launch social surfaces are canned quick-chat, preset gifts, raids/wrecks, album trades and league.
- Report and block are available from every social surface; a block prevents matchmaking, raids, trades and guild invites between the pair.
- No image, voice or video upload at launch.
- Illegal-content and self-harm escalation runbook with named on-call and legal contact.
- No fabricated users, fake messages or hidden bots; Sparring is labeled in UI and in support documentation.
- Trading caps: daily limits, minimum account age, value caps, anti-collusion signals (same device/IP, repeated reciprocal trades, fresh accounts, trade-value imbalance). No tradeable hard currency or premium items.
- Raid fairness: capped vault steal, no wallet theft, shield protection, revenge inbox, rate limits and anti-farming detection.

## 7. Monetization ethics and consumer protection

- No loss-framed offers, no repeated declined-offer popups, no fake countdowns, no "you will lose your kingdom" pressure.
- First-purchase offer only after the first social win (first raid or first landmark completion), never on install.
- Show real currency price where a payment is initiated; show contents and quantities of every deterministic bundle; show odds/how-it-works page for the free Tumble.
- Provide purchase history, spend controls, support contact and refund instructions; honor platform refund processes.
- Rewarded ads are always opt-in, labeled, capped, and never required to progress; no ads in purchase flows or during an active chain.
- Season pass is clearly priced and timed; if any subscription is introduced later it needs separate counsel review for auto-renew disclosure and cancellation.
- Healthy-play guardrails: session reminders, no infinite-loop mechanics, rate limits, reduced-motion/reduced-haptics settings.

## 8. IP and trade-dress plan

- Run trademark and company-name searches for "Domino Rush", "Tumble Kingdoms", Rocco and logo in target markets before art lock; file where commercially justified.
- Confirm ownership assignments for all existing Rocco, art and audio assets; record third-party asset licenses in `THIRD_PARTY_NOTICES.md`.
- Keep an original art direction: bright toy-box diorama, domino materials and Rocco character; do not copy competitor UI layouts, icons, village boards, event frames or sound design.
- Clear music, SFX and fonts for mobile streaming use; no unlicensed voice likeness or celebrity imitation.
- Maintain asset provenance metadata in CI (source, license, author, date) for every shipped asset.

## 9. Action plan and gates

| Timing | Action | Owner | Output |
|---|---|---|---|
| G0 now | Approve design boundaries in this memo (no wager, no paid random, no chat before moderation, 13+) | Product owner | Recorded in G0 sign-off |
| G0 → G1 | Trademark search for names/logo; asset ownership audit; counsel review of Tumble presentation and FTUE creative; age-rating pre-check | Legal liaison + creative | Search report, counsel memo, rating pre-check |
| G1 | Privacy-by-design data map; consent/analytics SDK inventory; no-chat social surfaces; "How rewards work" copy; tenplay playtest consent | Product + backend | Data map, consent spec, playtest consent script |
| G2 | Account deletion/export; moderation vendor contract and integration; report/block; admin RBAC/dual control; pen test scoping; accessibility baseline | Backend + ops + UX | Working flows, vendor DPA, audit |
| G3 before real money | Store/legal review of launch catalog, odds page, spend controls, purchase history, refund and chargeback flows; ATT/consent QA on device; platform questionnaires; CSAM/illegal-content escalation runbook | Counsel + commerce + ops | Signed launch-catalog review, store compliance checklist |
| G3 soft launch | Monitor refunds, chargebacks, complaints, moderation queue, data-request SLA; weekly compliance review | Ops + legal | Weekly compliance dashboard |
| G4 | Penetration test, DSAR drill, privacy policy refresh in 10-12 languages, accessibility audit, moderation at scale, regional legal review for all launch languages, G4 sign-off | Counsel + security + ops | Launch-readiness legal sign-off |

## 10. Blockers and decisions requested from the product owner

1. Confirm target audience **13+/Teen and older** and no child-directed marketing (recommended default from the plan).
2. Confirm **no paid random pulls**, no wagers/bet ladders/cash-out, and opt-in rewarded ads only at launch.
3. Confirm guild chat stays **off** until the moderation vendor and playbooks are live (recommended even at G3 unless staffing is proven).
4. Confirm budget for trademark clearance, counsel review, moderation vendor, privacy tooling and penetration test in the G1-G3 envelope (`docs/g0/funding-staffing-envelope.md`).
5. Name a legal liaison and a LiveOps/support owner before G2.

## 11. Document control

- Review at every gate (G0, G1, G2, G3, G4) and whenever a new SDK, market, monetization mechanic or social feature is added.
- Counsel advice is recorded separately in the legal repository; this memo tracks product decisions, risks and owners.
- No legal claim in this memo is a substitute for advice from qualified counsel in each launch jurisdiction.

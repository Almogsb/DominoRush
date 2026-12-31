# Domino Rush: Tumble Kingdoms - Store readiness and compliance review

Date: 2026-12-25
Scope: current offline vertical slice (`unity/DominoRushTumble`, version `0.1.0`, bundle id `com.dominorush.tumblekingdoms`). This is an engineering checklist; legal/policy items marked **[counsel]** need professional review before submission. The current build is a **local demo / vertical slice**, not a monetised live service.

## 1. Current build facts
- Product: `DominoRushTumble` (company `DominoRush`), version `0.1.0`, Android `versionCode` 1, minSdk 25, target = automatic (current Unity default), ARM64 IL2CPP only, portrait default (auto-rotate flags are still enabled and must be locked to portrait for release).
- Network: none. No analytics SDK, no ads SDK, no IAP plugin, no backend calls. Simulated shop SKUs and simulated opt-in ads only; no interstitials.
- Local save: `Application.persistentDataPath/DominoRush/profile.json` (versioned, FNV-1a checksummed, atomic temp-write, corrupt file quarantined with warning).
- Permissions: Android haptics use `Handheld.Vibrate()` (adds `VIBRATE` in the generated manifest); no INTERNET permission is requested by this build. iOS uses no camera/contacts/tracking APIs.
- Build scripts: `scripts\g0-unity-build.ps1 -Target Windows|Android|All [-Smoke]`; outputs are gitignored under `Builds\`.
- Art/audio: 100% procedural runtime code; the only binary assets are the existing approved web icons (not part of the Unity build). Unity Personal splash is shown (`m_ShowUnitySplashScreen: 1`).

## 2. Store listing kit (draft)
- **Name (30 chars max):** `Domino Rush: Tumble Kings` (24) / alternative `Domino Rush Tumble`.
- **Subtitle (30 chars):** `Topple, build, raid, collect`.
- **Short description (80 chars):** `Tap PUSH to topple dominoes, rebuild your kingdom, raid labeled rivals.`
- **Full description (draft, honest about the offline demo state):**
  > Welcome to Domino Rush: Tumble Kingdoms - a cozy toy-diorama take on domino toppling.
  > Pick Fortune, Relics or Guard and tap PUSH: the chain topples, rewards land, and your kingdom grows from ruins to grand landmarks.
  > - Chain Charge: every 5 pushes charges a golden push with richer rewards.
  > - Build Sunny Valley and Candy Harbor, one landmark at a time.
  > - Collect named relic cards across live album sets; duplicates turn into dust for crafting.
  > - Choose one of three labeled Sparring rivals for Raid or Wreck tokens, and claim Revenge bonuses.
  > - Quests, a 7-day streak chest, seasonal events and a 30-tier Tumble Pass.
  > - No wagers. No paid random pulls. No forced ads. Rewarded ads are opt-in and simulated in this demo build.
  > This build is an offline vertical slice: purchases, ads, guilds and leagues are clearly labeled simulated/preview and send no data.
- **Category:** Games > Casual (primary), Puzzle secondary. **Audience:** 13+ (Teen) - mild cartoon slapstick, no blood, no user-generated content in this build. **[counsel]**
- **IARC/ESRB/PEGI questionnaire pre-answers:** cartoon/toy violence: mild slapstick (dominoes topple, rival tents wobble); blood/gore: none; profanity: none; sexual content: none; drugs/alcohol: none; gambling themes: none (no wagering, no cash-out); simulated gambling: no; in-game purchases: yes (simulated in demo; real IAP planned); random items: no paid random pulls (licensed relic cards come from play; disclose card collection without purchase if asked); user-generated content: none; online interaction: label Sparring/Guild/League as preview/mock in this build. **[counsel]**
- **Screenshots storyboard (6-8):** (1) first-run HUD with fresh profile and PUSH highlighted; (2) mid-chain toppling with dust/sparkles and banner; (3) charged golden chain + floating reward text; (4) Raid target picker with three labeled Sparring rivals; (5) World Map with Sunny Valley/Candy Harbor progression; (6) Relic Album card grid; (7) Quests/Events/Pass sheet; (8) Awards + Shop (labeled simulated). Capture at 1080x1920 (portrait) and 1920x1080 for tablets/feature graphic.
- **Required assets:** 512x512 app icon (Play), 1024x1024 App Store icon (no alpha), 1024x500 feature graphic, 1280x720 / 1920x1080 trailer frames optional, privacy policy URL (placeholder needed), support email/URL (placeholder needed). None of the store assets exist yet.

## 3. Data safety / privacy nutrition label
| Data | Current offline build | Phase C live build |
|---|---|---|
| Account identifiers | None | Player ID, optional sign-in provider ID |
| Gameplay progress | Local `profile.json` only (not collected) | Cloud save + authoritative ledger |
| Analytics | None; consent toggle stored locally | Consent-gated event pipeline (KPI tree events) |
| Purchases | Simulated only | Store purchase token + receipt validation |
| Ads | Simulated opt-in placements | Reward grant on server callback; no interstitials. No ad-ID sharing if a real SDK is added; declare if added |
| Diagnostics | Local player log only | Crash reporting with consent/legitimate interest review |
- Play Data Safety: answer "No data collected/shared" only for the current offline build; for the live build declare Account info, App activity (gameplay), Purchase history, Device or other IDs as applicable, encrypted in transit, deletion request path. Provide privacy policy URL before submission. **[counsel]**
- Apple privacy label: "Data Not Collected" for the offline build; live build: Purchases, Identifiers, Usage Data linked to the user, with tracking = No (no ATT prompt needed unless cross-app tracking is added).
- Before enabling real money: Play Billing / StoreKit 2 via a Unity IAP or native plugin, server-side receipt validation, refund/cancellation policy, restore purchases, parental/spend controls, localised price display, and clear disclosure that deterministic bundles show exact contents (no loot boxes).

## 4. Permissions, manifest and plist checklist
- Android: `VIBRATE` (present via Handheld.Vibrate), `INTERNET` only when Phase C backend is wired. Remove `READ_PHONE_STATE`/ad-ID/other if any SDK adds them. `minSdk 25`, ARM64 only; upload an **AAB** (`versionCode` increment + keystore signing) - the current APK from `GameLauncher.BuildAndroidArm64` is for local testing only. Set `PlayerSettings.Android.targetSdkVersion` explicitly (Play requires a recent target API each year; auto is accepted by newer Unity builds but pin it per release). Lock `Screen.orientation = Portrait` in code (already set at runtime) and set `defaultInterfaceOrientation`/disable autorotate in Project Settings.
- iOS (not built; needs macOS + signing): `Info.plist` - portrait-only orientations, no unnecessary usage strings, bundle id `com.dominorush.tumblekingdoms` (iOS build not yet verified), `CFBundleVersion` = build number, privacy manifest if third-party SDKs are added, App Store Connect privacy answers. **[engineering + counsel]**
- Versioning: bump `bundleVersion` (0.1.0 -> 0.2.0 / 1.0.0) and Android/iOS build numbers per upload, tag the commit, archive the SBOM/third-party notices.
- Unity splash: Personal licence shows "Made with Unity"; only remove with an eligible licence.

## 5. Policy risk checklist
| Area | Status / risk | Action |
|---|---|---|
| Gambling / loot boxes | No wagers, no cash-out, no paid random pulls; deterministic SKUs show exact contents; relic cards are play-earned with no real-money purchase path | Keep `Labelled Simulated` on shop/ads until real IAP; re-run store content rating when real money is enabled |
| Paid random items | None configured; do not add card packs priced in real money without changing rating disclosures and legal review | Design guardrail in config review |
| Ads | No interstitials; three opt-in simulated placements with daily caps | If real ad SDK added: implement consent (UMP/GDPR), families/child-directed rules, ad-ID declaration, policy test |
| Children / COPPA / GDPR-K | Audience 13+; no behavioural ads; no data collection offline | Age-screen in store, privacy policy, parental gate before any purchase if under-13 allowed; **[counsel]** |
| Trademark | "Tumble Kingdoms" subtitle + Rocco branding clearance still open (KD-02) | Trademark search/clearance before store listing |
| Open-source / licences | Unity Personal + URP, Input System, Test Framework, UGUI; new code is first-party | Update `THIRD_PARTY_NOTICES.md` and SBOM for any new package; keep no third-party art/audio binaries |
| Accessibility | High contrast, reduced motion, text size, audio/haptics, large targets, keyboard shortcuts | Add screen-reader semantics/localisation QA; EAA/ADA review **[counsel]** |

## 6. Release engineering and QA matrix
- Reproducible builds: `scripts\g0-unity-build.ps1 -Target Windows -Smoke` and `-Target Android`; add `-Target AAB` (BuildAppBundle = true) and iOS CI later.
- Automated gates: `scripts\g0-unity-verify.ps1 -EditorTests` (core 24/24, compile check 0/0, project verify, EditMode 8/8, PlayMode 1/1), `scripts\g0-economy-simulation-v2.ps1` (all acceptance bands), `scripts\offline-check.ps1` (11/11, server/web 351/351 specs).
- Manual device matrix before submission: low-end Android (2-4 GB RAM, API 25/29/33+), flagship Android (120 Hz, notched), iPhone SE/15 (once iOS build exists), small 320x568 and large 430x932 portrait layouts, tablet, landscape lock, safe areas/notches, low storage, airplane mode, corrupted save recovery, audio/haptics settings, reduced motion, high contrast, 30-minute session (thermals/battery), interruption (call/background), reinstall/upgrade preserving save.
- Crash/ANR: wire crash reporting in Phase C; budget < 1% crash-free-session loss, ANR < 0.47% on Android vitals; verify startup time after procedural audio generation (consider lazy music synthesis on low-end devices).
- Current evidence: Windows player smoke 10 s clean; Android ARM64 APK builds; no physical-device launch/thermal measurements yet.

## 7. Ops and monetisation readiness
| Capability | Status | Classification |
|---|---|---|
| Real IAP / receipts / refunds | Simulated SKUs only | Soft-launch blocker |
| Accounts / cloud save / authoritative ledger | Local save only | Soft-launch blocker (Phase C) |
| Analytics + consent pipeline + KPI dashboards | Consent toggle only | Soft-launch blocker |
| Remote config / LiveOps calendar / kill switches | Config in build; event kill switch exists in data | Soft-launch blocker (remote) |
| Push notifications | None | GA blocker |
| Support, moderation, community channels | None | Soft-launch blocker / GA |
| Localization (10-12 launch languages, RTL) | English-only hardcoded strings (UI + content), no Arabic/Hebrew RTL | GA blocker |
| Addressables/content streaming, FMOD/Wwise | Runtime procedural assets only | GA blocker for final art/audio scale |
| Privacy policy, terms, DPA with vendors | Draft risk memo only | Soft-launch blocker **[counsel]** |

## 8. Prioritized checklist (top items)
| # | Item | Owner | Effort | Blocker | Evidence / next step |
|---|---|---|---|---|---|
| 1 | Real IAP + server receipt validation + restore | Engineering/Backend | L | Soft-launch | Replace simulated `PurchaseSku` with store adapter behind `ILocalGameApi`/server |
| 2 | Accounts + cloud save + authoritative ledger (Phase C) | Backend | L | Soft-launch | Implement endpoints; keep local save as cache/offline |
| 3 | Privacy policy + terms + age-rating submission package | Legal/PM | M | Soft-launch | Counsel review; IARC/ESRB questionnaires |
| 4 | Real analytics with consent + crash reporting | Engineering/Data | M | Soft-launch | KPI tree events, DSN/crash SDK, consent gate |
| 5 | Android AAB + explicit target SDK + portrait lock + signing | Build/Eng | S | Soft-launch | Extend `g0-unity-build.ps1 -Target Android` with `EditorUserBuildSettings.buildAppBundle` and keystore |
| 6 | Physical-device QA matrix + perf/thermal report | QA | M | Soft-launch | Run `docs/g0/unity6-device-spike.md`; fill `unity6-device-spike-report.md` |
| 7 | Store assets (icon, feature, 8 screenshots, trailer) | Art/Marketing | M | Soft-launch | Use `-shotPath`/`-shotSheet` capture mode for deterministic captures |
| 8 | Localization infrastructure + 10-12 languages | Eng/Localization | L | GA | String tables, RTL, font coverage |
| 9 | Real ad mediation only after consent/policy pass (optional) | Product | M | GA/optional | Keep no interstitials; ad-ID data safety |
| 10 | Trademark clearance + final branding | Legal/Brand | M | GA | Counsel + brand guidance |

## 9. Top 10 blockers before store submission
1. Real store billing and server-authoritative purchases (or keep the build explicitly as a free demo with zero IAP).
2. Accounts/backend or a clearly stated offline-only product decision.
3. Privacy policy, terms, IARC/ESRB/PEGI answers and age rating submission.
4. Analytics consent and crash reporting.
5. Signed AAB, versionCode, portrait lock, explicit target SDK; iOS build pipeline when macOS is available.
6. Physical-device functional/performance/thermal validation.
7. Store listing assets (icon, feature graphic, screenshots) and copy approval.
8. Localization plan (at least English + soft-launch markets) and RTL readiness before GA.
9. Support/privacy contact and moderation/community plan for Guild/League previews that will become real.
10. Trademark clearance for "Tumble Kingdoms"/branding and final legal sign-off.

**Verdict:** engineering is in good shape for a polished offline vertical slice with strong automated gates, but the product is **not yet store-ready for a monetised launch**; items 1-8 above are the gap.

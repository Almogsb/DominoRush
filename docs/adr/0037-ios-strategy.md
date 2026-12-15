# ADR-0037: iOS shipping strategy (TestFlight pilot, then App Store; no web-only wrapper)

Status: accepted, 2026-12-14.

## Context

Apple rejects thin web wrappers under guideline 4.2 (minimum functionality), requires in-app
purchase for digital goods (3.1.1), and treats sign-in, account deletion, privacy labels and tracking
as review blockers. A Capacitor shell alone is not enough for a durable iOS presence.

## Decision

- **Pilot through TestFlight** to a closed group of 50-100 players, collected through an approved
  external channel. Open beta (10,000) only after the Pilot gate.
- **Native value is part of the iOS build, not an afterthought:** haptics on PLACE and TOPPLE,
  local/remote notifications for turn refill, offline play of the cached shell, and Game Center
  leaderboards for the pilot. These are implemented as adapters (ADR-0036), so Android and the PWA
  degrade gracefully.
- **Commerce:** digital currency on iOS uses StoreKit in-app purchase through the economy adapter; no
  external payment link is shown in the iOS app. Prices and receipt validation stay server-side.
- **Accounts:** Sign in with Apple is offered wherever a third-party sign-in is offered. Account
  deletion is a real, tested endpoint (WP7), not an email address in a help page.
- **Privacy and tracking:** privacy labels and an App Tracking Transparency decision are recorded at
  submission; no third-party analytics or crash SDK ships without an ADR. The privacy policy and terms
  in `docs/legal/` are the review documents.
- **Review readiness:** screenshots, a demo account, a review note describing the game loop, and a
  build without debug endpoints (`InternalShared` never exposes dev tools) are prerequisites.
- **No web-only fallback.** If iOS cannot pass 4.2 with the native value above, the release is
  postponed rather than shipping a rejected wrapper.

## Consequences

- iOS is the highest-cost platform; it enters after the Android/PWA pilot proves retention, and its
  external inputs (Apple Developer Program, signing) are tracked in the publishing runbook.
- Haptics, notifications and Game Center must remain optional so the browser and Android paths keep
  working without them.

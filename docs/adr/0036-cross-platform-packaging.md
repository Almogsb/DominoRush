# ADR-0036: Capacitor-first cross-platform packaging under a fixed vision constraint

Status: accepted, 2026-12-14.

## Context

The product must ship as a PWA, an Android app and an iOS app from one game codebase. The plan's
vision constraint is explicit: one rendering core, no parallel implementations, no third-party runtime
or CDN at run time, and no Node.js toolchain in the verified build. The choice of packaging
determines whether a divergence is even possible.

## Decision

- **Capacitor is the packaging choice.** One build produces the static PWA shell; Capacitor wraps it
  for Android and iOS. No game logic is duplicated per platform.
- **Platform differences sit behind adapters** in `wwwroot/js/platform/`: haptics, share, secure
  storage, notifications, lifecycle and deep links. Each adapter has a web fallback, so the PWA and
  the browser specs run the same code path. Game, presentation and render layers never import a
  platform adapter directly (VIS-02 style import rules apply).
- **Native projects are generated, not hand-maintained.** `capacitor.config.json` and checked-in
  platform folders are build artifacts whose regeneration is scripted; the source of truth stays the
  web shell and the adapters.
- **No Node in the production verification loop.** Capacitor's CLI and the platform SDKs are
  developer/release tools, pinned and documented; `scripts/offline-check.ps1` keeps verifying the
  game and the web shell without them. Dependencies are allowlisted and recorded in
  `THIRD_PARTY_NOTICES.md`; no CDN, analytics or crash SDK ships without an ADR.
- **Store prerequisites** (developer accounts, signing files, privacy labels, consent text) are
  release inputs, tracked in `docs/deployment/publishing.md`, never secrets in the repository.

## Consequences

- A single HTML/CSS/JS shell with two thin native wrappers; an Android change cannot silently fork the
  iOS game.
- The PWA remains installable and offline-first; the native builds get haptics, notifications and
  store discovery through the adapters.
- If a future feature needs something the wrapper cannot do, it must first be expressed as an adapter
  interface and be covered by a web fallback, or it waits for a new ADR.

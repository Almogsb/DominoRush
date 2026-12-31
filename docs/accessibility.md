# Accessibility, keyboard and touch review (Phase 5)

Date: 2026-12-08. Scope: the game page (`wwwroot/index.html`, `css/app.css`, `css/combos.css`, `css/dev-strip.css`, `js/app.js`), the visual lab (`lab.html`) and the dev panel (`dev/index.html`, read only in this review). Target: WCAG 2.2 AA, plus the 44 px touch targets of the UI style guide for primary controls. Method: reading the markup, styles and scripts, WCAG contrast computed from the CSS tokens, headless screenshots of the focus rings (console buttons, animation modes, retry bar, settings select, dialog close button) in the approved Edge, and a static spec suite that keeps the results (A11Y-01..04).

## Results

| Check | Result | Evidence |
|---|---|---|
| Language and title | `lang="en"` and a title on all three pages | A11Y-01 |
| Zoom | Viewport allows zoom (no `user-scalable=no`, no `maximum-scale=1`); sizes in `rem` | A11Y-01 |
| Landmarks | One `<main>`, a `<header>` banner, every `<section>` named by `aria-label` or `aria-labelledby` | A11Y-01 |
| Headings | One `<h1>` on the game page (visually hidden "Domino track") and on the lab; `h2`/`h3` for panels and the dialog | A11Y-01 |
| Ids and references | Ids unique; every `aria-labelledby`, `aria-describedby`, `aria-controls` and `for` resolves; no positive `tabindex` | A11Y-01 |
| Accessible names | Every button, link and form field is named (text, `aria-label` or a wrapping `<label>`); radio groups have a legend | A11Y-02 |
| Canvases | The track is `role="img"` with a label kept equal to the caption text; effect overlays are `aria-hidden` | A11Y-02 |
| Live regions | `#status` (`role="status"`, polite) announces PLACE and TOPPLE results; the retry bar is `role="alert"` and focuses Retry; the stone inspector is `aria-live="polite"` | A11Y-02 |
| Dialog | Native modal `<dialog>` labelled by its title, Continue autofocused, Escape closes it; on close, focus goes to the first enabled action (PLACE, else TOPPLE) instead of the page | A11Y-02 (fixed) |
| Keyboard | Every control is a native button, radio, checkbox, select or link in DOM order; the placed-stones grid is focusable and uses the arrow keys, Escape returns to its toggle; the clickable stone strip has the same function on the "Placed stones" toggle | Code review |
| Visible focus | `:focus-visible` outline 3 px on buttons, radios (on their visible pill), checkbox, select, grid and links; no rule removes an outline; ring contrast 3:1 against every background it sits on (table below) | A11Y-03, A11Y-04 (fixed) |
| Touch targets | PLACE and TOPPLE 60 px high, animation modes 44 px (was about 35 px), Retry 44 px (was 40 px), Continue 46 px, dialog close 46 x 46 px; every other button at least 24 px high (WCAG 2.5.8) | A11Y-03 (fixed) |
| Reduced motion | `prefers-reduced-motion: reduce` removes every CSS animation and transition; the game starts in Skip mode and the presentation drops shake, focus, slow motion and flashes; HUD bumps are skipped | A11Y-03, JS-DIR-06 |
| Colour alone | Animation mode is a radio group (state exposed); Mystery and combo lines carry text, not only colour | Code review |
| Text contrast | At least 4.5:1 for every text pair in use; outlined lettering at least 4.5:1 against its outline | A11Y-04 (fixed) |

## Changes made (all minimal and targeted)

| File | Change | Why |
|---|---|---|
| `css/app.css` `:root` | `--color-focus` is now `var(--sea-ink)` (was `#ff2e93`); new `--color-focus-on-dark: var(--gold-light)` | The pink ring had 1.1:1 to 2.8:1 against berry, sky, night and paper |
| `css/app.css` after the focus rule | `.controls :focus-visible`, `.modes input:focus-visible + span`, `.retry-bar :focus-visible`, `.dialog-close :focus-visible` use `outline-color: var(--color-focus-on-dark)` | Light ring on the dark console |
| `css/app.css` after the focus rule | `#retry-button:focus-visible, .retry-bar button:focus-visible, button.close-x:focus-visible { box-shadow: 0 0 0 9px var(--color-focus); }` | The retry bar and the dialog corner run from light to dark, so one ring colour cannot reach 3:1 everywhere; a light ring between two dark bands does |
| `css/app.css` `.hud-label` | Adds `-webkit-text-stroke: 3px var(--wood-ink); paint-order: stroke fill;` | No light colour reaches 4.5:1 on the light wood; the outline (as on the HUD values) gives 12.4:1 |
| `css/app.css` `.modes span` | `display: flex; align-items: center; min-height: 44px;` (was `display: block`) | 44 px primary touch target |
| `css/app.css` | New rule `#retry-button { min-height: 44px; }` | 44 px primary touch target |
| `css/combos.css` | Combo lines `color: var(--gold-ink)` (was the raw `#b86b00`) | 3.3:1 on paper failed 4.5:1; also a style guide token instead of a raw colour |
| `js/app.js` | The summary dialog's `close` handler calls a new `restoreFocus()` that focuses the first enabled of PLACE and TOPPLE | The control that opened the summary is usually disabled by then, so focus fell back to the page |

## Contrast (WCAG 2 relative luminance)

| Pair | Before | After |
|---|---:|---:|
| Body text `--ink` on `--paper` / `--paper-light` | 11.66 / 13.51 | unchanged |
| Muted text `--ink-soft` on `--paper` / `--paper-light` | 5.25 / 6.08 | unchanged |
| Preview card titles `--wood-dark` on `--paper-light` | 7.77 | unchanged |
| Mystery lines `--royal-dark` on `--paper` | 7.29 | unchanged |
| Combo lines on `--paper` | 3.28 (`#b86b00`) | 7.56 (`--gold-ink`) |
| Animation modes `#cfe0ff` on the console (text band, without the darker pill) | at least 5.2 | unchanged |
| Selected mode `--gold-ink` on the gold pill (centre / text bottom / bottom edge) | 6.25 / 5.28 / 4.23 | unchanged; the 4.23 edge has no text |
| HUD labels `#ffe7c2` on `--wood-light` / `--wood` | 2.40 / 3.74 | 12.43 against the new outline |
| Outlined lettering: HUD values, button labels (sea, leaf, hero), ribbons, summary title, retry text | 9.35 to 14.11 against their outlines | unchanged |
| Focus ring on paper, sky and night | 2.78, 1.59, 2.71 (`#ff2e93`) | sea-ink: 9.31 paper, 6.06 paper edge, 3.12 to 5.31 sky; gold-light: 4.88 to 12.87 console |
| Focus ring on the retry bar (top `#ff8b7e` / bottom `--berry-dark`) | 1.13 to 2.0 | two-tone: sea-ink 5.10 at the top, gold-light 6.72 at the bottom |

A11Y-04 recomputes these from the CSS on every run; its lowest values were 5.24:1 for text, 7.57:1 for outlined text and 3.12:1 for focus rings.

## Findings not fixed here

| Where | Finding | Note |
|---|---|---|
| `dev/index.html` (read only) | Fixed: the page now has one visually hidden `<h1>` and every generated table has a caption (`A11Y-06`) | Closed |
| `dev/dev.css` (read only) | One raw colour (`#1a1030`) | Style guide asks for tokens only |
| Game page | Secondary controls (Dismiss, All stones toggle at 38 px, settings checkbox row) are 24 to 40 px high | Meet WCAG 2.5.8 AA (24 px or spacing); below the style guide's 44 px aim for primary controls only |
| Game page | The canvas scene itself is described by its label and the caption, not stone by stone | The placed-stones grid gives a stone-by-stone keyboard and live-region description |
| All pages | Fixed: Windows high-contrast styles exist (`A11Y-05`) and the badge contrast is checked by the axe gate | Closed |

## Automated gate\n\n`scripts\check-a11y.ps1` starts a throwaway server, runs axe-core (WCAG 2.0/2.1 A+AA) against the real page in Edge and fails on any serious or critical finding. It runs after the offline check in both `verify` and `release` CI, and locally in about ten seconds. The current result is **0 violations, 22 pass rules**.\n\n## Manual checklist (run before a release candidate)

1. Keyboard only: Tab reaches the All stones toggle, PLACE, TOPPLE, then in Settings Sound, Graphics and the animation modes (arrow keys switch); PLACE and TOPPLE work with Enter and Space; every focused control shows a clearly visible ring.
2. TOPPLE with the keyboard: the summary opens with Continue focused, Tab cycles inside it, Escape or Continue closes it and focus lands on PLACE.
3. Placed stones: open the toggle with Enter, inspect stones with the arrow keys, Escape closes and returns to the toggle.
4. Narrator (Windows screen reader): the HUD, the status line after PLACE and TOPPLE, the retry alert and the summary title are announced.
5. Zoom to 200 % and 400 % (and a 360 px wide window): nothing is cut off; the HUD wraps to two columns.
6. Touch device or touch emulation: PLACE, TOPPLE and the mode pills are easy to hit; no double-tap zoom on the track.
7. Reduced motion on (Windows: Settings, Accessibility, Visual effects, Animation effects off): the game starts in Skip, no shine or bump animations.
8. High contrast theme: buttons, focus rings and text stay visible (forced colours replace the palette).

## Phase 4: progression panel and HUD Charge (2026-12-09)

Scope: `index.html` (`#hud-charge`, `#progress-panel`), `css/progression.css`, the progression parts of `js/app.js`, and the dev panel additions (`dev/index.html`, `dev/dev.js`). Built from the style guide's components and tokens only; A11Y-01..04 now load `css/progression.css` too.

| Check | Result | Evidence |
|---|---|---|
| Structure | The progression panel is a `<section>` labelled by its ribbon title; level, capacity, Perfect target and Freeze bank are cards with `h3` titles; the loadout and the inventory are lists labelled by their headings; the HUD Charge pill and the whole panel are hidden when the active config has no progression | A11Y-01 |
| Names | The upgrade button names its price ("Upgrade for 40 Charge"); each inventory tile is a button named by the item, its rank and its effect, with `aria-pressed` for equipped; each slot's Remove button is named "Remove {item} from the loadout"; the level meter is `role="img"` with a label ("Lifetime Charge 12 of 40 for level 2") | A11Y-02, code review |
| Keyboard | Every new control is a native button; changing the loadout keeps keyboard focus on the same tile after the panel re-renders; inventory tiles are disabled (not hidden) while the sequence has stones, with a note saying why, and Remove buttons appear only while the loadout can change | Code review |
| Status | Upgrade and loadout results are announced in `#status` ("Capacity upgraded to 35 turns...", "Legacy loadout saved: ..."); rule refusals show the server's message | Code review |
| Touch targets | Inventory tiles at least 44 px high; the upgrade button is a primary small button (44 px); Remove buttons 34 px (at least 24 px, WCAG 2.5.8) | A11Y-03 |
| Colour alone | Rarity frames and the equipped state are repeated in text (rank, `aria-pressed`, the slot list); progression preview lines carry text | Code review |
| Reduced motion | No new CSS animation; the TOPPLE bonus stages follow the existing reduced-motion rules of the presentation (Skip by default, no shake or flashes) | A11Y-03, JS-DIR-06 |

| New pair | Contrast |
|---|---:|
| Progression notes `--ink-soft` on `--paper` / `--paper-light` | 5.25 / 6.08 |
| Multiplier note `--gold-ink` on `--paper` / `--paper-light` | 7.56 / 8.76 |
| Perfect target `--ink` on `--paper` / `--paper-light` | 11.66 / 13.51 |
| Progression preview and summary lines `--sea-ink` on `--paper` / `--paper-light` | 9.31 / 10.79 |
| Legacy titles `--wood-dark` on `--paper` / `--paper-light` | 6.71 / 7.77 |
| Item names `--wood-dark` on the tile (`--paper-light`, equipped `--gold-light`, disabled `--paper`) | 7.77 / 7.41 / 6.71 |
| Item effects `--ink-soft` on the same tiles | 6.08 / 5.80 / 5.25 |
| Loadout slots `--ink` / empty slots `--ink-soft` on `--paper-light` | 13.51 / 6.08 |
| Outlined: level and capacity badges `--gold-light` against `--wood-ink`; Charge meter text white against `--sea-ink`; rank badges white against `--berry-dark` | 13.27 / 11.59 / 7.57 |

The dev panel additions (level odds table, incentive results, progression shortcuts) reuse the dev panel's labelled fields and tables; its findings above still apply.

## HOLD FOR AUTO, Legacy cards and the portrait single screen (2026-12-08, ADR-0015)

Scope: `index.html` (rails, panel sheet, console), `css/layout.css`, `js/ui/auto-place.js`, `js/ui/panel-sheets.js` and the Legacy card parts of `js/app.js`.

| Check | Result | Evidence |
|---|---|---|
| Structure | One `main`, one `h1`, one `dialog` (the summary). The rails are `nav` landmarks named "Game panels" and "Game screens"; the panel sheet is `role="dialog"` with `aria-modal`, labelled by its title; every panel is a named `section` | A11Y-01, A11Y-02 |
| Names | Rail tiles are native buttons named by their label (and count badge); their symbols are CSS content with empty alternative text, so they are not read; PLACE is described by its hint ("HOLD FOR AUTO", "AUTO ON"); card tiles are named by card, level, copies and effect | A11Y-02, code review |
| Keyboard | Holding Space or Enter on PLACE latches AUTO like a long press; any key press on the STOP button or Escape stops it; Escape, the close button or a tap outside closes a sheet and focus returns to its rail tile | JS-UI-01, code review |
| No surprises | AUTO starts only after a deliberate 1 s hold, shows STOP and a gold button while it runs, announces start and end in `#status`, and stops on any press elsewhere, a sheet, a hidden tab, TOPPLE or a PLACE that still fails after quiet resends; it never stops by itself while turns remain | JS-UI-01 |
| Touch targets | Rail tiles 58 px (48 px on screens below 640 px high); PLACE and TOPPLE 64 px (54 px); modes 44 px | Code review, A11Y-03 |
| Reduced motion | The hold bar shows a static half fill instead of filling; the AUTO pulse is removed | A11Y-03 |
| Zoom | The viewport still allows zoom; the page itself never scrolls, sheet bodies scroll | A11Y-01 |


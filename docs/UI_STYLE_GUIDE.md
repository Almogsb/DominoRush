# Domino Rush UI style guide

The look of every screen in this project. Later phases build their screens from these tokens and components, so the game keeps one consistent style.

> **Current look: Golden Boardwalk v4 (2026-12-30).** The live values are the `--dr-*` tokens in `css/theme-2.0.css` (aliased into `css/app.css`); the premium art layer is `css/premium.css`, loaded last. See section 11 for the current palette, fonts, sprites, state components, motion tokens and asset rules. Sections 3-5 below record the original v1 recipes; their values and font stacks were superseded in place by v4.

## 1. Source and limits

- The product owner chose the target look from screenshots of a casual mobile game he likes (Coin Master). The screenshots were reviewed on 2026-12-07 and are not stored in this repository: they contain third-party artwork and personal photos.
- We adopt the visual language only: chunky outlined lettering, glossy raised buttons, ribbon titles, wooden and paper panels, framed reward tiles, bright saturated colours and celebratory feedback.
- Nothing is copied: no logos, characters or mascots, item artwork, names, screenshots, sounds or exact layouts of that game. Every shape here is drawn with CSS or Canvas 2D and every colour value is our own.
- No font, image or audio file is added unless its exact version is `APPROVED` in `LICENSE_AND_APPROVALS.md`. Lettering uses the fonts that ship with Windows (section 4).
- The reference game also shows shops, prices, purchase "+" buttons, ads, friends, teams, gifts, passes, seasons and countdown offers. None of these are in the MVP (see `COPILOT_BUILD_SPEC_HE.md`), so none of them may appear here, not even as decoration. Timers show only game facts such as the next turn.

## 2. Principles

1. **Bright and saturated.** Daytime sky blue, leaf green, gold and wood. Deep blue or purple is reserved for surfaces that must make colourful content pop (the action console).
2. **Everything is tactile.** Interactive things look raised. They have a darker edge, a darker band underneath (the "lift"), a light inner top highlight and a small white gloss streak, and they press down when activated.
3. **Chunky, outlined lettering.** Titles, numbers and button labels use the heavy display face with a dark outline and a hard drop shadow, so they stay readable on any background.
4. **Generous rounding.** Pills for values, 14–22 px radii for buttons and cards, nothing sharp.
5. **One loud action per screen.** The orange-red hero button (TOPPLE) is the loudest thing on screen, green (PLACE) is the main safe action, blue is secondary and grey is unavailable.
6. **Rewards feel like rewards.** Gold frames, glows, pop-in, bump and confetti, always showing the committed amount only (presentation never invents a reward).
7. **Readable first.** Outlined text, colour plus shape plus label (never colour alone), visible focus rings and 44 px touch targets.

## 3. Colour tokens (`css/app.css` `:root`)

| Family | Tokens (light → base → dark → ink) | Use |
|---|---|---|
| Sky | `--sky-top #1f86ea`, `--sky-mid #56b7ff`, `--sky-low #c9efff` | page background, HUD band |
| Wood | `--wood-light #c98b4b`, `--wood #a9672e`, `--wood-dark #74411a`, `--wood-ink #3e1f08` | frames, HUD resource pills |
| Paper | `--paper-light #fff6e3`, `--paper #f8e4c2`, `--paper-edge #e0b47c` | panel and dialog bodies, cards |
| Leaf (primary) | `--leaf-light #a6f26a`, `--leaf #5cc626`, `--leaf-dark #349111`, `--leaf-ink #175207` | PLACE, Continue, Retry |
| Hero (loudest) | `--hero-light #ffc04d`, `--hero #ff6b1f`, `--hero-dark #d93a0d`, `--hero-ink #6e1a00` | TOPPLE only |
| Sea (secondary) | `--sea-light #9be2ff`, `--sea #2f9bff`, `--sea-dark #1663d6`, `--sea-ink #0b347f` | secondary buttons, toggles |
| Royal | `--royal-light #c995ff`, `--royal #8a3cf0`, `--royal-dark #5b1db8`, `--royal-ink #2c0b66` | Mystery, special highlights |
| Candy | `--candy-light #ff9fd0`, `--candy #ff4fa3`, `--candy-dark #c91c7d`, `--candy-ink #6b0a41` | ribbon titles |
| Gold | `--gold-light #fff3a8`, `--gold #ffcc33`, `--gold-dark #f39a00`, `--gold-ink #6b3a00` | frames, selected state, reward numbers |
| Berry | `--berry #ef3b3b`, `--berry-dark #a81414` | close button, count badges, errors |
| Energy | `--energy #2ee6ff`, `--energy-dark #0a9fc4` | meters (turns, later Charge) |
| Night | `--night #163f9e`, `--night-dark #0c2463` | action console behind the big buttons |
| Ink | `--ink #3b2412`, `--ink-soft #7a5636` | body text on paper |

Reward colours: Coins are gold (`--gold`), Gems are teal (`#2ec4b6`, the Gem stone's material), Mystery is royal purple.

Rarity frames, for Phase 4 inventories:

| Rarity | Colour |
|---|---|
| Common | steel `#9fb3c8` |
| Uncommon | leaf |
| Rare | sea |
| Epic | royal |
| Legendary | gold |

The older semantic tokens (`--color-text`, `--color-muted`, `--color-gold`, `--color-topple`, `--color-panel`, …) remain and point at this palette. Feature CSS files (`combos.css`, `dev-strip.css`, `dev/dev.css`) use only tokens, never raw colours, so they follow the theme.

## 4. Typography

- **Display:** `--font-display: "Segoe UI Black", "Arial Black", "Segoe UI", system-ui, sans-serif` at weight 900, for titles, numbers, button labels, chips and badges. Both faces ship with Windows.
- **Body:** `--font-ui: "Segoe UI", system-ui, …` at weight 600–700, for sentences on paper.
- **Outlined text recipe (CSS):** light fill colour, `-webkit-text-stroke: <2×outline> <ink>`, `paint-order: stroke fill`, and `text-shadow: 0 0.09em 0 <ink>` for the hard drop. The stroke is centred on the glyph edge; painting the fill over it leaves a clean outer outline.
- **Outlined text recipe (Canvas):** `lineJoin = 'round'`, stroke at `size × 0.2`, a darker copy offset down by `size × 0.08` for depth, then a gradient fill (gold-light → colour → gold-dark for titles, white for popups).

| Element | Fill | Outline |
|---|---|---|
| Numbers in wood pills | gold-light → gold | wood-ink |
| Button labels | white | the button's ink |
| Title ribbons | white | the ribbon's ink |

- **Sizes:**

  | Text | Size |
  |---|---|
  | Hero button | 1.5 rem |
  | Primary button | 1.3 rem |
  | HUD numbers | 1.3 rem |
  | Ribbon titles | 1.15–1.35 rem |
  | Labels | 0.7–0.95 rem |
  | Body | 0.95 rem |

- **Numbers:** tabular figures and thousands separators (`1,234`). The HUD pills grow with their numbers and abbreviate past a million (`1.2M`, `4.2B`), but full values stay in tooltips and summaries. Turns show the current count large, with the capacity and next-turn countdown on a small second line.

## 5. Components

Each recipe exists in `css/app.css`. New screens reuse these classes instead of inventing new ones.

| Component | Recipe | Where today |
|---|---|---|
| Raised button | Gradient (light → base → dark), 2 px border in the ink colour, `box-shadow: inset 0 2px 0 white 55%, inset 0 -4px 0 black 15%, 0 5px 0 <ink>`, gloss capsule (`::before`), pressed state moves down by the lift | `button`, `button.primary`, `.secondary` |
| Hero button | Raised button in hero colours, larger, slow shine sweep (`::after`) while enabled | TOPPLE |
| Disabled | Grey gradient, grey ink, no shine, no press | every button |
| Round icon button | 40 px circle, white ring, berry (close ×) or leaf (info i), glyph drawn with CSS | dialog close |
| Ribbon title | Candy (or gold) band with dark ink outline and folded tails behind it (`::before`/`::after`), centred and overlapping the top edge of its panel | dialog, preview panel |
| Wood frame | Wood gradient border with a light inner edge and a dark lift; content inside has paper or the scene | track panel, dialog |
| Paper panel | Paper background, paper-edge border, soft inner highlight | preview, settings, sequence panel |
| Card / tile | Paper-light inside, 3 px coloured frame (gold, or rarity colour), lift shadow, big outlined number in a corner | preview cards, placed-stone tiles |
| Resource pill | Wood pill, icon overlapping the left edge, outlined gold number, small cream label | HUD |
| Meter | Dark wood track, energy or leaf fill with a top highlight, outlined `current / max` centred on it | HUD turns |
| Badge | Berry circle with white ring and white number | placed-stones count |
| Chip | Paper-light pill, small icon, display-face label and count | stone-type chips |
| Segmented control | Night track, gold selected pill with gold-ink text | Normal / Fast / Skip |
| Console | Night gradient panel holding the big action buttons | controls |
| Status line | White outlined text on the sky | status messages |
| Dialog | Paper body in a wood frame, ribbon title, close × top-right, actions at the bottom (primary on the right), scrolling body | TOPPLE summary |
| Rail tile | 58 px raised square in a wood-ink frame (sea for game panels, leaf for feature screens, gold while open), a big outlined gold symbol and a short outlined label, berry count badge top-right | left and right rails |
| Sheet | Wood header with the title and the close ×, paper body that alone may scroll; never wider than the phone column | rail panels and feature screens |
| Hold progress | A gold bar along the bottom of PLACE fills while it is held; gold button with STOP while AUTO runs | HOLD FOR AUTO |

### Portrait single screen (ADR-0015)

The game page is one phone screen that never scrolls: a column at most 480 px wide and exactly the viewport height,
centred on wider screens with a night background around it. From top to bottom: the wooden HUD (Coins, Gems, Charge with
the level, Turns with the next-turn countdown), the scene with a left rail (game panels) and a right rail (feature
screens) over its edges, the placed-stones strip, and the console (status, PLACE and TOPPLE side by side). The topple
animation speed lives in the Settings sheet with sound and graphics. Everything else opens as a sheet over the game. A
new screen adds a rail tile and a sheet, never a section below the console.

## 6. Motion and feedback

- **Pop-in:** scale 0.85 → 1.04 → 1 with an overshoot curve (`cubic-bezier(0.3, 1.4, 0.5, 1)`), 180–320 ms. Used for dialogs, pop-overs and tiles.
- **Bump:** scale 1.12 with a brightness lift, 320 ms, when a shown value changes.
- **Hero shine:** a light band sweeps across TOPPLE every few seconds while it is enabled.
- **Celebration:** banner, confetti, rays and reward icons flying to the HUD happen on the canvas (`docs/VISUAL_ARCHITECTURE.md`).
- `prefers-reduced-motion` removes every CSS animation and transition, and the presentation layer removes shake, focus, slow motion and flashes.

## 7. The scene (Canvas 2D)

- **Day:** blue sky with sun and white puffy clouds, lush green hills and meadow, and a honey-wood boardwalk track with dark wood curbs. The palette is set in `visual/theme.default.json` and never depends on the time of day.
- **Stones:** chunky dominoes. The face seen in first person is 1:2 (depth 0.5 × height 1.0). They have a gloss highlight, a symbol medallion and a dark cartoon outline whose width scales with distance and fades with the haze.
- **Canvas lettering:** uses the display stack (`render/symbols.js` `FONT`) and the canvas outline recipe above.
- **Placed-stone tiles** in the panel follow the card recipe: type colour, white seal with the symbol, and a dark outline.

## 8. Recipes for the next phases

These are starting points; each phase still follows its spec and acceptance tests.

| Phase | Starting point |
|---|---|
| Phase 3 (chain reactions) | Chain depth as a hero-coloured banner (`CHAIN x3`) on the canvas. The summary gets a "Chain reactions" card with outlined counts. Reaching a safety cap is an informational paper note, never an error look. |
| Phase 4: Topple Charge | An energy meter with the next reward drawn at its end |
| Phase 4: Legacy inventory | A grid of framed tiles with rarity frames |
| Phase 4: loadout | Three large slots, dashed when empty |
| Phase 4: capacity upgrades | Cards with a level badge and a leaf button |
| Phase 4: Perfect Topple target | A gold-framed "target" card showing the stones to match |
| Phase 5 (hardening) | Check contrast of every fill/outline pair, focus order, keyboard and touch targets against this guide |

## 9. Checklist for a new screen

- [ ] Uses only tokens and the components above; no new raw colours or fonts.
- [ ] One hero action at most; every action is a raised button with a clear label.
- [ ] Titles and numbers use the outlined display face.
- [ ] Works at 360 px width and in landscape; touch targets are at least 44 px.
- [ ] Fits the portrait single screen: reached from a rail tile and shown in a sheet; the game page itself never scrolls.
- [ ] Visible focus ring; reduced motion respected.
- [ ] No purchase, price, ad, social or event element.
- [ ] Shows committed results only; never implies a reward the server has not granted.

## 10. Motion and toasts

- Motion is part of the game feel: spawns pop, merges bounce with a short gold ring, rewards float, the
  producer breathes, reached goals glow and the merge board has a slow light sweep. Keep every animation
  under half a second except ambient loops, and disable all of them under `prefers-reduced-motion`.
- Toasts are a last-resort, non-blocking layer at the top centre: at most two, 2.6 s, pointer events pass
  through, and PWA install/update is the only actionable kind. Do not toast routine successes (spawn,
  merge, exchange, purchase); show those in the board, the counter, a floating reward or the screen.
- Reserve toasts for errors, a completed collection/milestone and PWA actions.

## 11. Golden Boardwalk v4 (current)

**Art direction lock.** Toy-diorama warmth: sunny turquoise sky, lacquered candy, honey wood, minted gold and cream
parchment with crisp espresso ink outlines. One loud hero action/reward per screen (STRIKE, Claim, Collect, Upgrade,
Continue); everything else steps down by size, saturation and elevation. Every control is pressable: 3 px ink rim,
top gloss crescent, inner light rim, darker bottom bevel, contact shadow, pressed down-state. Gold = value/reward,
green = confirm/claim, coral-red = loud hero/danger, blue = info/secondary, violet = special/season. Rocco hosts and
empty/error states pair with a friendly illustration. No casino clutter, no patterned background behind gameplay
text, no tiny type, one icon family, and motion only where it clarifies or rewards.

**Palette (canonical tokens in css/theme-2.0.css).** Ink --dr-ink #3a1f08 / --dr-ink-soft #6b4420; cream
#fff9ea / #ffe9bd; gold #fff8d6 → #ffd85a → #f5a81f → #9c5206; sky #7be8ff / #23aaf5 / #0968c6;
grass #a7f26d / #44c052 / #1b8c3d; board #ffd477 / #f49a2a / #c2650f; actions green #d6ffb8/#63dc55/#198c36,
red #ff9a8a/#ef443c/#a91a22, blue #a8efff/#31b0f4/#0a5fa8, violet #e2c4ff/#8f57ec/#4c219b, pink
#ffc4e1/#f5579a/#a51b62; contrast panels --dr-night #102b50 / --dr-night-2 #0a1c38. Legacy aliases
(--wood-*, --paper*, --leaf*, --hero*, --sea*, --royal*, --candy*, --gold*, --berry*, --ink*,
--night*) point at the same family in css/app.css. --sky-top matches the page 	heme-color #23aaf5.
Gold text is never placed directly on cream; contrast checks live in A11Y-04.

**Typography.** Display: "Lilita One", "Arial Rounded MT Bold", "Segoe UI Rounded", system-ui, sans-serif.
Body/labels: "Sniglet", "Segoe UI", system-ui, sans-serif. The OFL fonts are vendored under
wwwroot/visual/fonts/ (with their OFL texts) and registered at runtime by js/fonts.js through the FontFace API
with display: 'swap' and a 1.2 s timeout, then silently fall back. CSS @font-face is forbidden by the URL scan;
CSP keeps ont-src 'self'; StaticHost maps .ttf/.woff2/.woff MIME types. Scale: hero/action label
clamp(1.15rem, 5vw, 1.55rem), page/sheet title clamp(1.35rem, 5vw, 1.85rem), card title 1.02-1.18rem, body
 .95rem, labels/micro-caps  .62-0.78rem. Outlined display text only over art/complex backgrounds; on cream cards
use solid ink text. Button labels stay clean.

**Sprites and illustration.**
- wwwroot/images/ui/icons.svg: one 48x48 icon family, 3-3.5 px espresso stroke, solid colour layers, white gloss,
  no gradients/filters; IDs coin, gem, olt, star, 	oken, shield, 	ower, ttack, help, 	ap, close,
  gift, settings, inbox, upgrades, empire, island, season, shop, ack, chest, crown, lock,
  check, clock, lame, sparkle, plus, minus, sound, efresh, cloud-offline, warning, compass,
  medal, more.
- wwwroot/visual/ui/art.svg: decorative illustrations only (empty-chest, empty-compass, occo-error,
  loading-medallion, ibbon-wings), always ria-hidden.
- wwwroot/visual/ui/merge-items.svg: the 13 Merge Island item sprites (shell, ish, starfish, crab, coins,
  gem, crown, gift, crystal, octopus, dolphin, statue, 	rophy). No emoji glyphs in UI code.

**Shared kit.** js/ui/art.js exposes icon, illustration, mergeIcon, loadingState, emptyState,
errorState and setBusy. Tower/Raid pages and feature toasts use the shared icon helper; every empty, loading and
error state is a framed .state-box with its own illustration and, on errors, a working retry route.

**Component recipes in css/premium.css (loaded last, flat selectors, no token redefinitions).**
- Boot splash: #boot-screen branded card with medallion, progress shimmer, status and an error panel with Retry;
  pp.js hides it only after the line or legacy view has rendered.
- Shell: glossy gold wallet pills with count bump; 44 px circular inbox/settings/level controls; five cream/gold HUD
  chips with icon medallions; 44 px blue/gold help medallion; rail tiles are honey-wood/gold medallions with category
  accents (coral for power, blue for rewards); Rocco dock with halo/shadow and parchment speech card; STRIKE hero orb
  with sunburst ring, coral-lacquer face, gloss crescent, tap icon, gold STRIKE plate and gold multiplier pill.
- Desktop frame at ≥700 px: top bar/HUD/help/rails/Rocco anchored to a centred min(100vw, 560px) frame over the
  full-bleed canvas with a subtle side vignette; below 700 px geometry is unchanged.
- Sheets and dialogs: centred 920 px dialog on desktop; ≤600 px and all line-mode feature sheets are bottom sheets
  (full width, max 94dvh, rounded top, slide-up, safe-area padding). Line pages keep their full-screen gold header
  and sky-to-cream body with a 220 ms enter animation.
- Toasts: icon + message (success check, error warning, info sparkle), at most two, 2.6 s.
- Offline page: same gold-framed card, Rocco illustration and retry button.

**Motion tokens.** --dr-motion-press 80ms, --dr-motion-pop 280ms (--dr-ease-pop cubic-bezier(0.2, 1.5, 0.4, 1)),
--dr-motion-enter 240ms, --dr-motion-bump 320ms, --dr-motion-sheen 5.5s. Animate 	ransform/opacity; enter
animations only; the global prefers-reduced-motion rule removes every animation and transition.

**Assets, CSP, cache.** New art/fonts live under /visual/ui/ and /visual/fonts/; icons stay at
/images/ui/icons.svg. js/fonts.js, js/ui/art.js, css/premium.css and the new sprites are in the service worker
SHELL; /visual/ is runtime-cached and dropped with the next build cache. No external URLs, no inline scripts,
no @font-face.

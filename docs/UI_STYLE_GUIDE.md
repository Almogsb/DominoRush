# Domino Rush UI style guide

The look of every screen in this project. Later phases build their screens from these tokens and components, so the game keeps one consistent style.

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

- **Numbers:** tabular figures and thousands separators (`1,234`). Where space is tight, later phases may abbreviate from 100,000 (`125K`, `4.2M`), but full values stay in tooltips and summaries.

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
screens) over its edges, the placed-stones strip, and the console (status, PLACE and TOPPLE side by side, the animation
modes under them). Everything else opens as a sheet over the game. A new screen adds a rail tile and a sheet, never a
section below the console.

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

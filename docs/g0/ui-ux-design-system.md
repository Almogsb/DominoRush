# Domino Rush: Tumble Kingdoms — UI/UX design system (v3 "Royal Storybook")

Date: 2026-12-28
Supersedes: v2 (2026-12-25). Source of truth for implementation: `unity/DominoRushTumble/Assets/Core/Boot/UI/` (`UiTheme.cs`, `UiSkin.cs`, `UiFactory.cs`, `UiMotion.cs`, `ProceduralTextures.cs`, `HudFx.cs`, `GameUiController.cs`), `Assets/Core/Boot/BuildModeController.cs`, `Assets/Editor/UiSkinBaker.cs`, `Assets/Resources/UiSkin/`, `Assets/Resources/Fonts/`.

## 1. Direction
- **Royal Storybook:** deep velvet navy/plum chrome with gold trim, warm parchment sheets, cream paper cards, and glossy candy buttons. The storybook framing replaces the flat v2 cards everywhere: top bar, play dock, rail medallions, sheets, and toasts.
- **One-tap, one-glance:** PUSH is the single dominant control on a velvet play dock; next goal + big-moment countdown sit in a parchment goal strip under the top bar; every reward answers in the HUD (coin flight into the coin chip, chip pulse, celebratory burst/confetti) as well as in the 3D world.
- **Honest, labelled systems:** Sparring / Guild Preview / League Preview / Simulated shop & ads remain explicit; no interstitials, paid random pulls, or countdown pressure.
- **Character-led:** Rocco appears as a gold-ringed medallion in the goal strip, hint bubble, FTUE/invite/offer modals, and in the 3D scene facing the camera.
- **Accessible by default:** >= 96 px reference touch targets, icon + caption + shape redundancy, persisted reduced motion / high contrast / text size / audio / haptics / consent settings, and a flat high-contrast fallback that bypasses the skin.

## 2. Layout grid and safe areas
- Reference canvas **1080 x 1920** portrait; `CanvasScaler` Scale With Screen Size, match 0.5; `SafeAreaFitter` wraps World overlay, HUD, Sheets, Modals, and Toasts.
- Vertical zoning (1080 x 1920): top bar velvet plate 0-150; goal strip 170-262; world stage 262-1450; landmark buttons clamped in x [-300, 300] with automatic vertical de-overlap (186 x 82 px collision box); right rail 11 medallions, 102 px pitch from y = -282; play dock velvet plate 1450-1920 with lane row, charge capsules + label, green PUSH, and Rocco hint.
- Small widths (320 / 390 / 540 x 960 / tablet 820 x 1180): same structure, rail and dock scale with the canvas; verified in the gallery.

## 3. Tokens (`UiTheme`, v3)
| Role | Normal | High contrast |
|---|---|---|
| Ink / Text | `#2A1430` (InkV3) | `#FFFFFF` |
| Parchment | `#FFF6E5` / hi `#FFFDF6` | black 98% |
| Velvet chrome | `#2A1554` / hi `#3F2480` | near-black |
| Gold | `#FFC53D` / hi `#FFEDB0` / lo `#E08F12` | `#FFF533` |
| Green (PUSH / positive) | `#29C666` / hi `#86F2A6` / lo `#169A4A` | high-contrast yellow / dark |
| Blue (secondary) | `#3B7BFF` / hi `#8FB4FF` / lo `#2449B8` | unchanged |
| Rose (destructive / close) | `#F0509E` / hi `#FF9CC8` / lo `#B3286B` | unchanged |
| Amber / Orange | `#FFA928` / `#FF8A2B` | unchanged |
| Plum / Red / Gem | `#A35BE8` / `#E5484D` / `#F0509E` | unchanged |
- Ramps: `ParchmentRamp`, `VelvetRamp`, `GoldRamp`, `AmberRamp`, `RoseRamp`, `InkRamp` drive gradients, rims, and text shadows.
- Text scale steps 0/1/2 = 0.88 / 1.00 / 1.18 via `UiTheme.Font`; live rebuild of the HUD keeps state.
- Icons and ambient textures remain 100% procedural (`ProceduralTextures`) as the runtime fallback; the baked skin atlas is the default normal-theme source.

## 4. Baked skin and typography
- **Fonts** (`UiFonts`): display = Lilita One (`Resources/Fonts/LilitaOne-Regular`), body = Sniglet ExtraBold (`Resources/Fonts/Sniglet-ExtraBold`, fallback Regular), legacy = built-in LegacyRuntime. `ForLabel(baseSize, bold)` picks display for bold or >= 40 px, body otherwise; `FloatingRewardText` and HUD banners use the display face.
- **Atlas** (`Assets/Resources/UiSkin/`; rebake with `Assets/Editor/UiSkinBaker.cs`): `components.png`, `components2.png` (9-slice panels, buttons, chips, bars, badges, toggles), `icons.png` (64 icon sprites: coin, gem, domino, shield, card, raid, wreck, guild, crown, pass, event, shop, settings, close, check, sound, info, heart, trophy, star, Rocco, lane, build, etc.). `UiSkin.Get(name)` returns sliced sprites; `UiSkin.Has` lets callers detect a baked atlas.
- **Fallback:** when the atlas is absent, or when High Contrast is on, `UiFactory` draws the v2-style procedural panels/buttons instead, so accessibility mode never depends on the skin.
- **Components** (`UiFactory`): `SkinPanel` (Parchment / Velvet / Gold, shadowed), `FramedPanel`, `Button` variants (primary green, secondary blue, rose, gold, ghost; pressed 0.96 scale; optional gloss/highlight), `CreateTopChip` (medallion + velvet pill + count-up value), `RichIcon` badges, `Label`/`Text` with display/body font + shadow, progress bars, toggle switches, steppers, tag chips, `Badge`.
- **Motion** (`UiMotion`): button press scale 0.96, `Pulse(rect, scale, time)`, value pop, sheet slide/fade 180 ms, count-up; all unscaled-time and reduced-motion aware.
- **Overlays** (`UiSheetAnimator`): sheets slide up 90 px + fade, dim backdrop, rose circular close, Esc/backdrop close.

## 5. HUD inventory (v3)
- **Top bar** (velvet plate, gold trim): level medallion ("Lv N") + XP ring on the left; velvet currency pills for Coins and Gems (glossy badges, cream values, count-up + pulse); shield pill appears only when shields > 0; round "more" (hub) medallion that opens the five meta sheets (album, events, quests, pass, shop) and a settings medallion on the right.
- **Goal strip** (parchment card, gold rim, Rocco medallion): "Next: <goal> • Big <= N" plus the progress bar and, on the right, unique-card count.
- **Landmark buttons** (world overlay): cream cards with a drop shadow, colour-coded actionable (gold border, ink text) vs idle (muted); two-line label (name + cost/step, Repair N, or Grand); vertical de-overlap pass prevents stacked labels on all six worlds.
- **Right rail**: 11 circular medallions — RAID, ALBUM, QUESTS, EVENTS, PASS, SHOP, GUILD, LEAGUE, BUILD, SETTINGS, AWARDS — with icon + count badge; SHOP is gated until the first resolved raid/wreck. HOW REWARDS WORK opens from Settings; the top-bar hub opens the five meta sheets.
- **Play dock**: three lane cards (Fortune/Coins, Relics/Cards, Guard/Shields) with glossy badge circles and gold selected state; five charge capsules + "Charged in N / CHARGED!" label; large glossy green PUSH with gold rim, inner gloss, pulsing gold glow when charged or during FTUE; "TAP TO SKIP" pill after 0.55 s; Rocco hint bubble above the dock (cream bubble, medallion, contextual coaching + 10 rotating tips).
- **Toast banner**: velvet pill with gold trim + star medallion under the goal strip, auto-dismiss 4.5 s.
- **HUD FX (`HudFx`, new in v3):** on `coins_fly`, 4-9 coin icons fly from the stage point along staggered bezier arcs into the coin chip; each landing pulses the chip. Big moments pop a gold glow + expanding ring at centre; Jackpot and CoinsLarge add 44 pastel confetti shards. All effects live on the toast layer with `raycastTarget = false`, destroy themselves, and are skipped under Reduced Motion.
- **Overlays:** FTUE bubble (Rocco medallion, title, bubble, GOT IT / SKIP TIPS), invite/value modal, Starter Pack offer, 3-target raid/wreck picker sheet with SPARRING / RECOMMENDED / REVENGE chips and USE HIGHLIGHTED / DECIDE LATER.

## 6. Sheet inventory (parchment + gold frame, velvet headers)
| Sheet | Content | Actions |
|---|---|---|
| Sparring Rivals (hub) | pending token notice, rival vault/shield/damage/steal previews, trail of rival cards | target picker from prompt; close |
| Relic Album | 2 live sets as named card tiles (owned warm/gold, locked dim with name teaser), unique counts, dust/craft/set reward rules | close |
| Quests | 3 daily slots, weekly quest, 7-day streak, progress bars, reward chips, CLAIM / IN PROGRESS / CLAIMED | idempotent claims (+ redeem chime) |
| Events | Tumble Rush / Vault Raid status, countdown, points, milestone rows | claim milestones |
| Tumble Pass | tier/XP/premium state, mock unlock, all 30 tiers with free and premium rewards | claim per tier |
| Shop | 8 deterministic SKUs, contents, price, ribbon badges (ONE TIME, MOST COINS, COSMETIC...), owned/locked states, gem spend cap, simulated rewarded ads | buy / watch ad (simulated) |
| Guild Preview | preview banner, 20-member roster, daily card request + 50-coin gift, guild chest, quick chat | request, gift |
| League Preview | rank, crowns, weekly tier reward, claim, top-10 ladder | weekly claim |
| World Map | all six worlds with status + lore, landmark step rows with cost + upgrade buttons | upgrade / repair |
| Awards | achievements with progress, rewards and claim states | claim |
| How Rewards Work | plain-language odds, pity counts, raid/sparring rules, spend/consent posture | close |
| Settings | Accessibility, Audio, Timeline, Privacy, Developer; toggles, steppers, consent, spend cap | live theme/text rebuild, reset save |
| DEV Overlay (F3 / Settings) | state snapshot, perf toggle, incoming wreck, daily cycle, +100 gems, reset | dev actions |
| STONE CODEX (Build) | all ten stone models, rules and scoring tips | close |

## 7. Build mode (v3 skin)
- **Level select:** parchment "trail" of 60 level cards (6 worlds x 10) with best stars, locked states, world headers, and a top bar matching the HUD medallions.
- **Level HUD:** level title card, star goals, Gems/Score pills, inventory tray as parchment chips, SPEED x1/x2/INSTANT selector, CLEAR / AUTO / TOPPLE buttons (green/blue/rose semantics), STONE CODEX entry.
- **Stage:** 3D board on the velvet-framed stage; slot pads, ghost previews, 3D stone models; TOPPLE commits the replay and shows the result sheet (stars, score, gems, stall guidance, RETRY / LEVELS / NEXT).

## 8. 3D world (`GreyboxWorldBuilder`, `GreyboxGame`)
- **Toon shader v3:** `DominoRush/ToonDiorama` adds `_SpecColor`, `_SpecPower`, `_SpecStrength` gloss (mapped from material metallic/smoothness: metals up to 1.4, smooth non-metals up to ~0.55) plus the existing 3-band ramp, warm shadow tint, rim light and emission. Gold, candy, water and shield discs now pick up specular highlights.
- **Sky v3:** `DominoRush/SkyGradient` adds a drifting 4-octave fbm cloud layer (`_CloudColor`, `_CloudCoverage`, `_CloudSoftness`, `_CloudScale`, `_CloudSpeed`) that fades at the horizon and picks up sun glow.
- **Blob contact shadows:** `DominoRush/BlobShadow` transparent radial-falloff quads under Rocco, all six landmarks, and every Sparring rival give soft contact shadows on top of the directional shadow pass.
- **Post-processing (`GreyboxGame.SetupPostProcessing`, desktop only):** runtime global `Volume` with Neutral tonemapping, Bloom (threshold 1.18, intensity 0.22, scatter 0.60, warm tint), Color Adjustments (exposure -0.12, contrast +5, saturation -8), Vignette (0.24, plum). Enables HDR + SMAA (medium) on Windows/macOS/Linux players and editor; skipped on mobile targets (Mobile RP asset unchanged). Requires `Unity.RenderPipelines.Core.Runtime` / `Universal.Runtime` references in `DominoRush.Core.Boot.asmdef` and in the compile-check project.
- **Six worlds:** Sunny Valley, Candy Harbor, Crystal Cavern, Sky Garden, Toy Factory, Moon Festival (palettes, themed landmarks, Rocco outfits, ambient clouds/butterflies/floaters/smoke, spinners).

## 9. VFX and audio (v3 additions)
- **VFX pools:** new procedural `VfxStar` 4-point star texture + `StarMaterial`; sparkles with size >= 0.7 use the star sprite. Existing dust, rings, beams, coin trail, flash, card aura, shield ripple, fireworks, floating reward text (display font) remain.
- **Audio (`AudioDirector`):** added procedural `ui_open` (soft up-sweep on sheet open), `ui_redeem` (four-note bell + shimmer on successful claims, brighter for doubled/free rewards and awards), and `charge_ready` (two-bell ping + shimmer when the Charge meter hits 5/5) with public `PlayUiOpen()`, `PlayRedeem(bool big = false)`, `PlayChargeReady()`. Existing clack ladder by material, coin/card/shield/raid/wreck/jackpot/quest/level/world stingers, ambient beds and music loop unchanged.
- **Haptics:** existing light push tap + Android haptic bridge unchanged.

## 10. Accessibility and privacy
- Reduced Motion skips `HudFx` (chip pulse still fires immediately), disables sheet slide, camera shake, hit-stop, and reduces VFX intensity; results are unchanged.
- High Contrast bypasses the baked skin, uses black panels / yellow + white accents, and marks interactive elements with icon + caption.
- Text size 3 steps rebuilds the HUD live via `RebuildHudForTheme` and re-targets `HudFx` to the rebuilt coin chip.
- Privacy unchanged: offline build, no network, simulated purchases/ads, local-only consent.

## 11. QA checklist (v3)
1. Gallery `scripts\g0-ui-shots.ps1` produces 37/37 captures (home 1080/540/390/320/tablet, push, 12 sheets, 390 variants, 7 build shots, 6 worlds) with no exception lines in the player logs.
2. All sheets (hub, raid, album, quests, events, pass, shop, guild, league, world, how, settings, dev, awards) plus Build select / level / result / Codex open and close via X, Esc, or backdrop; PUSH and target prompts stay reachable.
3. First-run FTUE flow, Charge 5/5 "CHARGED!" + `charge_ready`, skip after 0.55 s, and charged push reset still behave as in v2.
4. Claim buttons fire the redeem chime; charge fill fires the charge-ready cue; sheet open fires the UI-open cue.
5. Coin stream lands on the coin chip and pulses it; Jackpot / CoinsLarge show glow + ring + confetti; Reduced Motion path calls the pulse directly with no sprites.
6. Landmark labels never overlap on any world (vertical de-overlap pass, 186 x 82 px).
7. `scripts\g0-unity-verify.ps1 -EditorTests` is green: core 29/29, compile 0 warnings / 0 errors, project structure verify clean, EditMode 10/10, PlayMode 2/2.
8. `scripts\offline-check.ps1` green with server/web specs unchanged.

## 12. Known gaps / next
- Physical Android device pass (post-processing is desktop-only by design; mobile haptics/perf unmeasured) and a human playtest remain external gates.
- World 2 (Crystal Cavern) palette swap in the `-shotWorld 2` screenshot path still renders the valley palette (pre-existing screenshot-path quirk, not a skin regression).
- HUD coin-flight and confetti are verified by code + PlayMode smoke, not by a still capture (they live ~0.6-1.5 s around the push settle).

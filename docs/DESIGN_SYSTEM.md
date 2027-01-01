# Domino Rush: Tumble Kingdoms — UI/UX design system (v4.3 "Royal Blue")

Updated 2027-01-01. Source of truth: `unity/DominoRushTumble/Assets/Core/Boot/UI/` (`UiTheme.cs` tokens, `UiFactory.cs` components, `UiMotion.cs` motion, `GameUiController.cs` HUD and dialogs, `GameUiController.Sheets.cs` sheets, `HudFx.cs` reward effects) and `Assets/Core/Boot/BuildModeController.cs`.

## 1. Direction
- **A domino is the interface.** Deep blue tiles with a fine lit rim, white text, round pips for progress, and buttons that are thick tiles which compress when pressed.
- **The golden domino starts a topple.** PUSH and TOPPLE are yellow dominoes lying on their side (`ButtonGo`); nothing else looks like that. Green is every other action (Claim, Collect, Next level). Red is never a button, only a count badge. White means "selected". Everything else is blue.
- **The world supplies the colour.** Chrome stays calm so the 3D board is the brightest thing on screen; each sheet has one vivid hero tile in its own accent.
- **Yellow otherwise means coins, stars or "you can afford this".** It is not used as decoration.
- **Plain words.** No "300c", "Sparring segment" or "committed" in player text. Simulated systems still say so (Rivals: "not real players").

## 2. Layout
- Reference canvas 1080 x 1920 portrait, `CanvasScaler` match 0.5, `SafeAreaFitter` on HUD, sheets, dialogs and toasts; dims extend past the safe area to cover notches.
- Landscape and fullscreen PC windows: the UI stays a centred 3:4 column over the full-width world (`SafeAreaFitter`).
- Home: one top row (level, coins, gems, shields, Kingdom, Settings), one goal card, side tiles, Rocco hint, dock (lanes, pushes and charge, PUSH).
- Touch targets are at least 96 reference px.
- Row heights go through `UiFactory.Tall` so they grow with the text-size setting.

## 3. Tokens (`UiTheme`)
| Role | Normal | High contrast |
|---|---|---|
| Sheet (`Panel`) | Navy `#111D5E` | black |
| Card | Tile `#1B2C80`, hairline Rim `#3248B0` | dark grey, grey outline |
| Small tile on a card | Inset `#263A9A` | dark grey |
| Text / Muted | White / Fog `#B9C6FF` | white / light grey |
| PUSH, TOPPLE (`ButtonGo`) | Sun `#FFC21F`, Ink text | yellow, black text |
| Primary action | Leaf `#18A349`, white text | yellow, black text |
| Secondary action | Cobalt `#344EBB` | dark grey with yellow outline |
| `Selected` | White, Ink `#101A4A` text | solid yellow |
| Quiet action | Well `#2F46AE`, lip `#4C69DE` | dark grey |
| Progress tracks | Navy, so mint and gold fills stand out | grey |
| Accents | Gold `#FFB81F`, Violet `#6A3DF0`, Mint `#0A8F66`, Blue `#2468F2`, Pink `#DB2A7A`; `Tint` for plates, `OnTint` for text on them | icons only |
| Backdrop | navy at 68% | at 92% |

Type is Poppins SemiBold and Medium on TextMeshPro, with Lilita One and Sniglet as fallbacks. Sizes: Display 56, Title 42, Heading 34, Body 30, Caption 27, Tiny 25, multiplied by the text-size setting (`UiTheme.Font`).

## 4. Components (`UiFactory`)
| Component | Use |
|---|---|
| `Sheet` | The only full-height frame: icon, title, subtitle, close, scrolling content. Used by every game sheet, Build level select and the stone guide |
| `Dialog` | The only centred or docked dialog frame |
| `HeroSurface` / `Card` / `Panel` | One hero tile per sheet, blue cards, navy base |
| `ButtonGo` / `ButtonPrimary` / `ButtonDark` / `ButtonQuiet` / `IconButton` | Tile buttons; `SetButtonInteractable` gives the one disabled look |
| `IconPlate`, `Pill`, `CountBadge`, `ProgressBar`, `Switch` | Shared small parts |
| `IconSprite` | 124 icons in `Resources/UiIcons`, drawn by `Tools~/make_ui_icons.py`; no third-party art |

Row builders in `GameUiController.Sheets.cs` (`Hero`, `Section`, `Row`, `RewardRow`, `NavTile`, `TileRow`, `PersonRow`, `Note`) are the only way sheets lay out content.

States: default, pressed, selected, disabled, locked (padlock), claimed (mint tag), too expensive (shows how many more are needed), empty (a sentence and a next step), loading, load error with retry, confirm before reset.

## 5. Screens
| Screen | Main point |
|---|---|
| Home | PUSH; the goal card says what to build next |
| Rival choice, timing strike, reward, offer, first steps, error, confirm | Shared `Dialog` |
| Kingdom, Rivals, Relic album, Quests, Events, Tumble Pass, Shop, League, World map, Awards, How it works, Settings | Shared `Sheet` |
| Build level select, stone guide | Shared `Sheet` |
| Build board, result | Goals in three cards, stones in a dock, TOPPLE; the result shows stars, stats and the next step |
| Developer sheet | Debug builds only |

A postponed rival choice can be reopened from Rocco's hint or the Rivals sheet.

## 6. Motion
- Press 0.14 s, pop and slide 0.26 s, bounce 0.42 s (`UiStyle`). Sheet rows cascade for at most 12 rows, 0.018 s apart.
- Coins fly into the coin chip and pulse it; big wins add a glow, ring and confetti.
- Reduced Motion removes slides, cascades, flights and the timing strike. Outcomes never change.

## 7. 3D world (`GreyboxWorldBuilder`, `GreyboxGame`)
- **Toon shader v3:** `DominoRush/ToonDiorama` adds `_SpecColor`, `_SpecPower`, `_SpecStrength` gloss (mapped from material metallic/smoothness: metals up to 1.4, smooth non-metals up to ~0.55) plus the existing 3-band ramp, warm shadow tint, rim light and emission. Gold, candy, water and shield discs now pick up specular highlights.
- **Sky v3:** `DominoRush/SkyGradient` adds a drifting 4-octave fbm cloud layer (`_CloudColor`, `_CloudCoverage`, `_CloudSoftness`, `_CloudScale`, `_CloudSpeed`) that fades at the horizon and picks up sun glow.
- **Rocco:** hat, eyes, ears, arms and tail move on their own. He follows the falling stones with his head, blinks, waves now and then, and throws both arms up for a win or a building. All of it stops with reduced motion.
- **Building sites:** from the first step a building shows its colours. In Sunny Valley it starts low behind scaffolding; in the other worlds unfinished parts wear a pale undercoat.
- **Blob contact shadows:** `DominoRush/BlobShadow` transparent radial-falloff quads under Rocco, all six landmarks, and every Sparring rival give soft contact shadows on top of the directional shadow pass.
- **Post-processing:** the values live in `GreyboxGame.SetupPostProcessing`. Neutral tonemapping, because ACES turned white to grey and the candy colours to mud.
- **Shapes (`ShapeMeshes`):** every box and cylinder has cut, smoothly lit edges; crystals are faceted. Each world floor has its own drawn pattern (`_Pattern` in the toon shader), so it stays sharp at any size.
- **Course stones:** smooth, minimal slabs. They stand blank; each turns up its sign as it falls (`SignedStone` in the toon shader, one distance field texture, sharp at 4K). Small stones are ivory with the sign in the element colour; the big stone that ends each run is gold while hidden, then takes the colour itself. The signs are original art, drawn by `Tools~/make_element_signs.py`. Golden Dominoes turns the ivory to gold.
- **Puzzle stones:** the same ivory slab with one sign each in its own colour (`StoneSigns0..2`, drawn by `Tools~/make_stone_signs.py`). No words on a stone and no coloured stones. The board is royal blue with a gold edge and floats above the scenery.
- **Puzzles** have their own tile on the home screen. With no pushes left, the big button offers the next puzzle instead of going grey.
- **Between pushes:** the fallen line stands up again after 1.5 s, blank side out, from the far end to the player.
- **Words over the world:** texts and element signs keep their place on the screen while the camera moves. One verdict (PERFECT!, GOOD) shows at a time, with the sign under it.
- **Deleting:** the bright button keeps the progress; the deleting one is quiet.
- **Element combo:** while the line falls, a track with four circles replaces PUSH. A circle shows "?" until the wave enters its part of the line. Tap on touch down as the light crosses it. Each element has its own trail (grit, gusts, tongues, ripples). A tile under Build shows the four element meters; when one is full PUSH reads "FIRE STORM" (or the other element) and all four signs are shown from the start. When three caught beats can still become four of a kind or all four elements, "ONE MORE!" appears as the last element shows itself. A gold pill on the track shows what the push pays so far (x1.15), and the payout names the combo, its multiplier and its coins.
- **Materials:** a landmark step that takes shields or dust shows "have/need" beside its step dots, red while something is missing. The goal card then says what is missing, the landmark tag shows that icon, and the lane that gives it says "Needed".
- **Hint:** the wand in a puzzle places one right stone and says what the next hint costs.
- **Landmarks:** the whole building stands from the first step at 60% of its size and grows with each step; its crown or side props come with the last one. Before the first step a plot shows a ruin of its own world: gingerbread, mine cart, columns, toy blocks, fallen gate; the valley has the timber ruin.
- **Sharpness:** UI corners are drawn at twice the layout size and icons at 256 px. On phones the 3D picture is at most 1080 wide, or 1440 with 7 GB of memory or more; menus are always full size.
- **Six worlds:** Sunny Valley, Candy Harbor, Crystal Cavern, Sky Garden, Toy Factory, Moon Festival (palettes, themed landmarks, Rocco outfits, ambient clouds/butterflies/floaters/smoke, spinners).

## 8. VFX and audio (v3 additions)
- **VFX pools:** new procedural `VfxStar` 4-point star texture + `StarMaterial`; sparkles with size >= 0.7 use the star sprite. Existing dust, rings, beams, coin trail, flash, card aura, shield ripple, fireworks, floating reward text (display font) remain.
- **Audio (`AudioDirector`):** added procedural `ui_open` (soft up-sweep on sheet open), `ui_redeem` (four-note bell + shimmer on successful claims, brighter for doubled/free rewards and awards), and `charge_ready` (two-bell ping + shimmer when the Charge meter hits 5/5) with public `PlayUiOpen()`, `PlayRedeem(bool big = false)`, `PlayChargeReady()`. Existing clack ladder by material, coin/card/shield/raid/wreck/jackpot/quest/level/world stingers, ambient beds and music loop unchanged.
- **Haptics:** existing light push tap + Android haptic bridge unchanged.

## 9. Accessibility and privacy
- High Contrast swaps to black and yellow with outlines; state never relies on colour alone (padlock, tick, label).
- Text size has three steps and rebuilds the HUD live.
- Offline build, no network, no purchases, no ads.

## 10. Checking the UI
`DominoRushTumble.exe -shotTour <folder> [-shotPart 1|2] [-shotHighContrast] [-shotTextSize 0|1|2] [-shotReducedMotion]` runs silently on a throwaway session, never touches the save, photographs every screen, and logs a `LAYOUT` line for text that overflows, leaves the screen, or a button that is too small. Part 1 is home and sheets; part 2 is dialogs and Build.

## 11. Known gaps
- Not run on a physical phone or an Android build.
- Motion is checked by code and PlayMode tests, not by video.

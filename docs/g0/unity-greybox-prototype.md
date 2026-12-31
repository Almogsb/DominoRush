# G0 Unity greybox prototype brief

Date: 2026-12-24
Owner: product / client
Status: **IMPLEMENTED, COMPILE-VERIFIED; Editor run and external playtest pending license + device access** (see `docs/g0/unity6-device-spike.md` and `docs/g0/unity-implementation-verification.md`).
Update 2026-12-24: the prototype now exists in `unity/DominoRushTumble` as code-first greybox scripts under `Assets/Core` and `Assets/Features` (Unity 6000.3.31f1, URP 3D template). The mock timeline resolver, presentation director, lane selector, Push, scripted FTUE, kingdom upgrade/repair, Sparring Raid/Wreck, relic album, settings/reduced-motion and dev overlay are implemented. Verification without an Editor license: 11/11 headless core tests pass, all Unity scripts compile against Unity 6000.3.31f1 reference assemblies with 0 warnings/errors, and `unity projects verify` reports no structural errors.
Update 2026-12-24 (2): a **runnable browser greybox proxy** of the same loop is available at `prototype/tumble-greybox/` for immediate external playtest (`node tools\greybox\serve.mjs`; 73/73 mobile Edge smoke checks, 6/6 core tests, axe WCAG A/AA 0 serious/critical across 5 states, visual review at 390×844 and 320×568; evidence in `docs/g0/greybox-web-proxy-report.md`). The Unity HUD/builder were updated to the same bottom-row controls, actionable-chip declutter, 44pt-equivalent targets and rival positions.
Update 2026-12-24 (3): **Unity Editor unblocked and verified** — Unity Personal activated, project imported (Input System upgraded to 1.20.2), EditMode 8/8 and PlayMode 1/1 tests pass, Windows standalone built/run with no log exceptions after fixing IMGUI style init, Android debug APK built. Screenshot review in `%TEMP%\kilo\greybox-web\unity-player4.png` drove Unity primitive-scale and placement fixes. Still pending: mobile device profiling/on-device launch and the human 6-10 tester external playtest (`docs/g0/greybox-playtest-report.md` not yet produced; testers can use the browser proxy or the Windows build now).
Update 2026-12-24 (4): Android Studio 2026.2.3.7 installed; ARM64 IL2CPP APK `C:\UnityWork\Builds\DominoRushTumble-arm64.apk` and x86_64 IL2CPP APK built; x86_64 APK installed/launched on an Android 7.1.1 emulator (Unity IL2CPP started) but the emulator exposes only OpenGL ES 2.0 so Unity stopped at "Unable to initialize the Unity Engine Graphics API". Needs a physical device or admin-enabled WHPX/AEHD emulator; no performance numbers claimed.
Purpose: prove the core loop and the camera/input feel — Tumble → kingdom upgrade → Raid/Wreck — before any final art, server integration or content scale.

## 1. What the prototype must prove

| Question | Evidence |
|---|---|
| Does one tap produce instant, readable spectacle? | Players describe the domino chain unprompted; first Push lands within 15 s |
| Does every push feel like it builds a place? | Players complete a landmark upgrade in one tap and can point to the before/after |
| Do Raid/Wreck and shields create a social reason to return? | Players can explain raid → vault → shield → revenge after one session |
| Is the final camera and input feel right? | Camera framing, trigger timing, haptics/audio beats and lane selector feel shippable |
| Do device targets look reachable with greybox content? | Spike results in `docs/g0/unity6-device-spike.md` |

## 2. Scope

**In scope:**
- Portrait, one-handed 3D scene: toy-box island with six landmark plots, a domino course, three lane options above the Push button, Rocco stand-in.
- One Tumble commit consumed from a local **mock server timeline** (same JSON shape as the planned server contract) with three lanes, ordered presentation events, coin/ relic/ shield/ raid/ wreck/ jackpot outcomes, pity demonstration.
- Scripted first session: Push 1 (coins), Push 2 (upgrade), Push 3 (labeled Sparring Raid), Push 4 (relic card), Push 5 (shield). After that, random demo outcomes from a fixed seed so the session is repeatable.
- Kingdom upgrade: six landmarks, four steps each, three visible greybox states (ruin / repaired / grand), one-tap repair/upgrade, world completion modal.
- Raid/Wreck mini-flow against a labeled **Sparring** rival: rival board, vault coins, shield, raid steal fly-in, wreck damage/repair, revenge prompt.
- Minimal HUD: coins, pushes, shields, relics; lane selector; Push button; four side buttons max; events drawer placeholder.
- Dev overlay: seed, outcome, timeline event list, reset.
- Instrumented first-session timings (`first_push`, `first_upgrade`, `first_raid`, `first_relic`, `ftue_complete`).

**Out of scope:**
- Real server, real accounts, real IAP/ads, live events, guilds, trading, leagues, final art, final audio, full localization, shop.
- More than one world; more than one album set; multiple rival pools.
- DOTS/ECS; optimization beyond measured bottlenecks.

## 3. Scene and flow

1. **Boot → Home**: 1-2 s greybox splash; the kingdom is the home screen (no menu hub). Rocco stands near the domino course; top HUD shows coins/pushes/shields/relics; bottom shows lane selector and large Push button; side buttons: Raid, Album, Events, Settings.
2. **Lane select**: three pill buttons (Fortune / Relics / Guard) with icon shape and plain-language subtitle; selected lane highlighted; default Fortune.
3. **Push**: one tap consumes one Push; server/mock timeline commits first; camera pushes in slightly over the domino course; dominoes cascade; outcome resolves on the timeline; coin fly-in to the HUD; rare "big moment" stinger and short vignette.
4. **Landmark upgrade**: after a Push, if a step is affordable, the next landmark pulses with a cost chip; one tap pays, a 0.6-1.0 s build/transform beat plays, the landmark moves ruin → repaired → grand; crown/relic micro-celebration.
5. **Raid**: when the timeline says raid, a labeled Sparring rival is presented (not fake online activity); choose the rival (one or three), tap Raid; vault coins fly to the HUD; capped amount shown; victim gets a revenge invitation state.
6. **Wreck**: when the timeline says wreck, target choice highlights a rival shield; shield break or landmark damage is shown; the owner repair flow is a discounted one-tap repair with Rebuild reward.
7. **End of first session**: card "Add friends / join a guild" placeholder and a notifications prompt only after the first landmark upgrade and first raid (value moment). No shop modal.

## 4. Camera and input feel

- **Camera:** portrait, toy-box diorama, 35-45° downward tilt, slightly long lens (less perspective distortion, more readable "toy" layout), one smooth camera move per Push (max 0.25 s into the course, 0.35 s back); no shake at rest; reduced-motion mode disables shake and slow-motion but preserves the ordered timeline and result.
- **Input:** one thumb; Push button in the bottom third within thumb reach; lane selector directly above; 44-48 pt touch targets; no drag required for the core loop; drag-to-orbit optional for inspecting the kingdom, disabled during Push; no timing mini-game.
- **Feedback layers:** (1) domino line-up anticipation, (2) cascade with rising pitch ladder, (3) material clack accents, (4) outcome beat (coin shower, card flip, shield glow, raid whoosh, wreck thud, big-moment stinger), (5) HUD count-up and haptic tick. Haptics short and optional.
- **Pacing:** one Push animation target 4-7 s for a typical chain, skippable after the outcome beat; never block the Push button for more than ~1 s after the result lands; popups never interrupt an active chain.
- **Readability:** lane color + shape + label (never color alone); contrast-safe emblems; 320 px width support; safe-area aware.

## 5. Mock timeline contract

The client announces a Push with `{ lane }` and receives a committed result; it never rolls outcomes. Example shape (final field names locked in the G1 OpenAPI contract):

```json
{
  "outcomeId": "tum_01J...",
  "lane": "fortune",
  "configVersion": "g0-tumble-v1",
  "revision": 42,
  "pushBalance": 4,
  "outcome": "raid",
  "rewards": {
    "coins": 600,
    "relicCards": [],
    "shieldDelta": 0,
    "raid": { "targetId": "sparring-1", "sparring": true, "stolen": 600, "vaultAfter": 1800, "capped": false },
    "wreck": null
  },
  "timeline": [
    { "t": 0.0, "kind": "lineup" },
    { "t": 0.3, "kind": "chain", "stones": 42, "material": "wood" },
    { "t": 2.8, "kind": "outcome_banner", "outcome": "raid" },
    { "t": 3.1, "kind": "coins_fly", "amount": 600 },
    { "t": 3.8, "kind": "raid_prompt", "targetId": "sparring-1", "sparring": true }
  ],
  "state": {
    "coins": 1240,
    "shields": 1,
    "pushes": 4,
    "landmarks": [{ "id": "farm", "step": 1 }]
  }
}
```

The prototype can implement the same resolver locally in C# in a clearly marked mock service so the presentation code is already timeline-driven. Outcomes are seeded so QA and playtesters can replay the same session.

## 6. Greybox art

- Primitive dominoes (box + emissive dots), 3 materials/colors; a straight run, an S-curve and a pile-up segment; a small bridge/gate that collapses.
- Six landmark plots with stacked primitives and clear ruin / repaired / grand silhouettes; material/emissive differences plus a floating state badge so the three states read without color alone.
- Rocco stand-in: capsule or simple shapes with raccoon ear/tail silhouette; wave/Push animation placeholder.
- Rival board: small plot with 3-6 landmark blocks and a shield disc.
- VFX: pooled sparks, dust, coin sprites, card flip, shield ring, impact burst; placeholder audio for clack variants and stinger.

## 7. Playtest protocol (external testers)

- **Participants:** 6-10 external casual mobile players, 13+ / adult, mixed device familiarity; no internal team members in the first 6; timed 10-15 minute session with a moderator who does not explain the game.
- **Script:** install/open → observe first minute without hints → think-aloud prompts after the first Push ("what just happened?" "what do you want to do next?") → complete first session → ask them to explain Raid, shield, revenge and how to get a relic card → 5-minute free play → short survey.
- **Survey:** understand the loop unprompted (verbatim), recall of the domino fantasy, "would you play again?" (5-point), perceived fairness, clarity of rewards, favorite moment, friction points, device/connection issues.
- **Success signals for G0 exit:** external testers can explain the loop unprompted; testers want another session (≥70% would play again, per G1 gate calibration); ≥60% recall the domino fantasy unprompted; no tester mistakes the Tumble for a slot machine; no P0 defects.
- **Record:** timings per FTUE checkpoint, moderator notes, quotes (with consent), short screen recording where allowed, survey table.

## 8. Build and evidence checklist once Unity is available

- [x] Create Unity 6 project with the pinned version/packages from `unity6-device-spike.md`. (6000.3.31f1, URP 3D template, portrait, `unity/DominoRushTumble`.)
- [x] Implement mock timeline resolver + presentation director; import greybox scenes S1-S3. (Code-first runtime bootstrap builds the course, six landmarks, Rocco stand-in, three Sparring rival plots, pooled coins and card visual.)
- [x] Implement lane selector, Push, kingdom upgrade/repair, Raid/Wreck against Sparring, FTUE script, dev overlay. (All in `Assets/Core/Boot` with pure logic in `Assets/Features` and `Assets/Core/State`; 11/11 core tests; compile check 0 warnings/errors.)
- [ ] Activate a Unity license (`unity auth login` + `unity license activate --personal --accept-eula`). **Blocks Editor play-mode run and build (exit 198).**
- [ ] Open the project, set Game view to 1080×1920, press Play, verify camera/UI/audio/feel, fix any runtime issues.
- [ ] Build Android internal build (and iOS simulator/device build if signing is ready).
- [ ] Run the device spike protocol and attach results.
- [ ] Run the external playtest and write `docs/g0/greybox-playtest-report.md`.
- [ ] Update `docs/g0/README.md`: mark prototype and device spike complete (or list the exact blocking defects) and record the G0 exit gate verdict.
- [ ] If the loop fails the playtest: iterate before art scale; do not proceed to G1 art lock.

## 9. Design guardrails carried into the prototype

- No wagers, bet ladders, cash-out or paid random outcomes.
- Raid only steals a capped share of the rival vault, never their wallet.
- Wreck is temporary; repair is discounted; rebuild gives a reward; no permanent loss.
- Sparring is always labeled; no fake players or fake online counts.
- One modal at a time; no shop modal before the first reward; popups never interrupt an active chain.
- No per-frame managed allocations in the cascade; pool VFX and audio; reduced-motion and reduced-haptics options exist from day one.

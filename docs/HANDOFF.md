# Handoff: start here

For the developer who takes over Tumble Kingdoms. Written 2027-01-01.

## First hour

1. Install **Unity 6000.3.31f1** (Unity Hub, with Android Build Support) and the **.NET SDK 10.0.403**.
2. Open `unity/DominoRushTumble`, open the scene `TumbleKingdoms` and press Play. The scene is nearly empty: the game
   builds its world and screens in code at start.
3. Run `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1 -EditorTests`. Expected: 43 core, 10 EditMode and
   4 PlayMode tests pass. On a fresh copy open the project in Unity once first, because the compile check uses
   files that Unity generates.
4. Play the first ten minutes yourself, then read [GAME_RULES.md](GAME_RULES.md) and [ARCHITECTURE.md](ARCHITECTURE.md).
5. Start with step 1 of [ROADMAP.md](ROADMAP.md): put the game on a real phone.

## What works

- The full loop: push, element combo, storms, building, raids, shields, cards, quests, streak, events, pass, league,
  awards and a shop that takes earned gems only.
- Six worlds with six landmarks each, then endless tours at higher prices.
- 60 puzzles, each proven to have a three-star answer.
- Guided first five pushes; high contrast, text size and reduced motion settings.
- Local save with checksum, backup copy and protection against a changed clock.

## What is not done

- **Never run on a phone.** Speed, heat, sound, vibration, notches and touch are unproven.
- **No outside player** has tried it. All balance comes from simulated players.
- **Not signed for a store.** The Android build makes a test APK; there is no AAB and no iOS build.
- English only. No crash reports, no analytics, no cloud save.
- The 3D art is free models plus shapes made in code; it needs an artist to compete in the stores.

## Honest quality level

Software critics, not people, gave these scores on 2027-01-01, measured against top store games:

| Area | Score | What holds it back |
|---|---|---|
| Gameplay | 4.5 / 10 | The result is fixed before the stones fall, so skill changes little |
| Art | 5 / 10 | Looks built from simple shapes; the mascot is stiff |
| First ten minutes | 5.5 / 10 | Several prompts compete; ends in a text window |
| Rules and bugs | 7 / 10 | Careful, but no phone evidence |

Since then the four bugs were fixed, good taps were made worth more, and the first session was simplified. Nobody has
scored the game again. The roadmap handles the rest in order of value.

## Decisions the owner already made

- Offline, no ads, no real money in the first release.
- Royal blue menus, golden PUSH, green action buttons, no red buttons.
- Plain ivory stones with one element sign; the line is random and hidden until it falls.
- Changes to gameplay or balance go to the owner first.

## Known technical debt

- Names from the prototype: `GreyboxGame`, `PrototypeSession`, `DominoRushTumble`. Rename only together with the save tests.
- `GreyboxWorldBuilder.cs`, `GameUiController.cs` and `PrototypeSession.cs` are large (1,500 to 2,200 lines).
- `Features/Guild` is switched off in the config. Remove it or build it; today it is unused code.
- All text is written in code. Translation needs string tables first.

## Needed from the owner

- Access to the repository, plus the Google Play and Apple developer accounts.
- The Android signing key (create it once, back it up, never commit it).
- A support e-mail address and a place to publish the privacy policy.
- A decision on the name, after a trademark check.

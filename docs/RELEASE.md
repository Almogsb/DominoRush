# Release to the stores

Store rules were checked on 2027-01-01. They change: read the linked pages again before you submit.

## Builds

| Build | How | State |
|---|---|---|
| Windows, for testing | `scripts\build.ps1 -Target Windows` | works |
| Android test APK | `scripts\build.ps1 -Target Android` | last built in December 2026, debug key only, never installed on a phone |
| Android AAB for Play | to do: `EditorUserBuildSettings.buildAppBundle` and a release key in `GameLauncher.cs` | missing |
| iOS | to do: needs a Mac, Xcode and an Apple developer account | missing |

Package name `com.dominorush.tumblekingdoms`, version 0.1.0. Raise the version and build number for every upload.
The game is locked to portrait.

## Google Play

- New apps and updates must target Android 16 (API 36) since 31 August 2026: [target API rules](https://developer.android.com/google/play/requirements/target-sdk).
  The project says "automatic"; set it explicitly for the release.
- A personal account made after 13 November 2023 needs a closed test with at least 12 testers for 14 days in a row
  before release: [testing rules](https://support.google.com/googleplay/android-developer/answer/14151465). Start this early.
- [ ] Signed AAB, key backed up outside the repository
- [ ] Data safety form (today: no data collected)
- [ ] Content rating, target age, privacy policy address

## Apple App Store

- Uploads need a recent Xcode and iOS SDK: [upcoming requirements](https://developer.apple.com/news/upcoming-requirements/).
- [ ] Build on a Mac, test through TestFlight
- [ ] Privacy label (today: data not collected) and privacy manifest
- [ ] Age rating

## Store page

- [ ] Name cleared by a trademark check. "Tumble Kingdoms" is not cleared yet.
- [ ] Icon, feature picture, at least six screenshots, a short video of a full storm
- [ ] Short text, draft: "Topple dominoes in time, rebuild six magical worlds and outsmart your rivals."
- [ ] `PRIVACY.md` and `TERMS.md` completed and read by a lawyer

## Before pressing release

- [ ] `scripts\verify.ps1 -EditorTests` passes on the exact commit, which is then tagged
- [ ] The phone list in [TESTING.md](TESTING.md) is done on both phones
- [ ] The config version is frozen
- [ ] Staged release, for example 5%, 20%, 100%, watching crashes in the store console

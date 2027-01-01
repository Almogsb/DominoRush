# Roadmap to the stores

Goal: a small, polished first release (MVP) on Google Play and the App Store. Written 2027-01-01.

Times are rough estimates in working days for one developer. Steps are in order; 1 to 3 decide whether the rest is right.

## What the MVP is

- **In:** the push and combo, six worlds, raids on computer rivals, cards, 60 puzzles, quests, events, free pass.
- **Out:** ads, real money, accounts, real multiplayer, guilds.
- **Good enough to release:** holds 30 frames a second on a cheap phone, 8 of 10 new players understand it without help,
  no lost progress, and both stores accept it.

A hit cannot be promised. This plan is built to find out early and cheaply whether players like it.

## Phase 1: prove it (about 2 to 3 weeks)

| # | Step | Days | Done when | Needs |
|---|---|---|---|---|
| 1 | **Put it on real phones.** Measure speed, heat, tap timing and sound, and fix what is slow. Expect to merge meshes and cut shadows: a world draws about 840 to 1,040 calls today | 4 to 6 | A 4 GB Android and an older iPhone hold 30+ frames a second for 20 minutes | Two phones, a Mac for iPhone |
| 2 | **Signed test builds.** AAB with a release key, TestFlight, crash reporting decision | 4 to 6 | A tester installs from the Play test track and TestFlight | Store accounts from the owner |
| 3 | **Watch 8 to 10 strangers play** the first ten minutes without helping them | 3 to 4 | 8 of 10 can explain push, build and lanes; the top three confusions are fixed | Outside players |

## Phase 2: make it worth keeping (about 6 to 9 weeks)

| # | Step | Days | Done when | Needs |
|---|---|---|---|---|
| 4 | **A choice during the fall.** Good taps now matter (see Done); next, give the player a decision while the stones fall, and a use for spare coins | 4 to 6 | Testers can say what they decided in a push; no robot ends with more than ten buildings worth of coins | Owner decision |
| 5 | **Check the new rewards on people.** Prizes of goals now grow with the worlds | 1 | Testers in world 3 and later still collect their quests | Testers |
| 6 | **Finish the first session.** One message at a time is done; still to do: learn puzzles by playing one, and a stronger first wow moment | 2 to 3 | 8 of 10 new testers finish five pushes and one puzzle alone | New testers |
| 7 | **Art.** In this order: living mascot, painted first building step, one hero landmark per world, richer payout | 15 to 25 | Strangers prefer our screenshots to those of two rivals | 3D artist and animator, UI artist |
| 8 | **Puzzle curve.** One new visible idea per world, no sudden walls | 3 to 4 | The share of testers who win falls smoothly | Testers |

## Phase 3: release (about 4 weeks, partly waiting)

| # | Step | Days | Done when | Needs |
|---|---|---|---|---|
| 9 | **Languages.** Move the text out of the code; English plus the first markets, check right-to-left if Hebrew or Arabic is wanted | 5 to 8 | The game plays fully in each language with no cut text | Translators |
| 10 | **Store material and legal** from [RELEASE.md](RELEASE.md) | 4 to 6 | Both stores accept the build for review | Lawyer, artist, owner |
| 11 | **Closed test, then a small release** in one or two countries | 14+ of waiting | The numbers below are read from at least a few hundred players | Testers |

## Numbers that decide a wide release

These are common goals for casual games, not promises. Play Console and App Store Connect show them without extra code.

| Number | Keep improving below | Good sign |
|---|---|---|
| Back on day 1 | 30% | 40% |
| Back on day 7 | 10% | 18% |
| Sessions without a crash | 99% | 99.5% |
| Store rating | 4.0 | 4.5 |

If day 1 is weak, return to steps 3 and 6. If only day 7 is weak, work on steps 4, 5 and 8.

## After the MVP

Only when the numbers are good: cloud save, real friends and raids (needs a server; the old one in
`archive/web-game` shows one way), seasonal worlds, and the owner's choice of how the game earns money.

## Done

- 2027-01-01: perfect taps finish the game about 40% sooner at the same number of pushes; prizes of goals grow with the
  worlds; the first session shows one message at a time, without quest badges or text windows.
- 2027-01-01: full game with six worlds, tours, 60 puzzles and automatic players; repository reduced to this game.

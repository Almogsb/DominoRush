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
| 4 | **Make skill matter.** A perfect storm pays little today. Raise what good taps earn and give a real choice during the fall | 4 to 6 | At the same number of pushes an expert finishes 30% sooner than someone who never taps | Owner decision |
| 5 | **Rewards that grow.** League, pass and quests pay more in later worlds | 2 to 3 | A new config passes the tests; no prize is worth less than one push | Owner decision |
| 6 | **Better first session.** One prompt at a time, no quest badge before the third push, learn lanes and puzzles by doing | 3 to 4 | 8 of 10 new testers finish five pushes and one puzzle alone | New testers |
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

- 2027-01-01: full game with six worlds, tours, 60 puzzles and automatic players; repository reduced to this game.

# Seasons (monthly adventures)

Continuation spec 7 (and the monthly login collection of spec 6). Design decisions: [ADR-0017](adr/0017-season-engine.md).

## What a player sees

The **Season** screen (button under the HUD, with a badge counting claimable items) shows:

- the season name on a ribbon tinted by its theme, the season points and a countdown to the end;
- daily, weekly and season quests with progress bars, the time until daily and weekly quests are replaced, and Claim buttons;
- the free reward track (tiers with point thresholds and Coins/Gems);
- the login collection: one piece per daily gift day, and the set reward;
- the season completion reward with the relic it grants, the cosmetic unlocked by an earlier season's relic, and the player's relics;
- the leaderboard (top N of the current season, your rank, and in single-player mode the labelled practice rivals).

Everything shown comes from the server (`boot.meta.season` and `GET /api/v1/season/current`); every claim is an intent.

## Season files

One file per season: `config/seasons/<id>.json`, file name equal to the id. Loaded and validated at start-up; an
invalid file refuses the start. No folder or no files means no season.

```json
{
  "id": "frozen-kingdom-2026-12",
  "displayName": "Frozen Kingdom",
  "themeId": "frozen-kingdom",
  "startsAt": "2026-12-01T00:00:00Z",
  "endsAt": "2027-01-01T00:00:00Z",
  "collection": { "displayName": "Ice crystals", "pieces": [ { "id": "piece-1", "displayName": "Frost flake" } ], "rewards": [ { "rewardType": "Coins", "amount": 1500 } ] },
  "track": [ { "points": 50, "rewards": [ { "rewardType": "Coins", "amount": 200 } ] } ],
  "completion": { "points": 1000, "rewards": [ { "rewardType": "Gems", "amount": 25 } ] },
  "relic": { "id": "frost-crown", "displayName": "Frost Crown", "kind": "Cosmetic" },
  "linkedFrom": { "seasonId": "golden-temple-2026-11", "displayName": "Golden ice trim" }
}
```

Rules: identifiers `^[A-Za-z][A-Za-z0-9-]{0,39}$`; `themeId` one of meadow, golden-temple, frozen-kingdom,
space-invasion, dragon-awakening; UTC times (`Z`), `endsAt` after `startsAt` and at most 62 days later; seasons never
overlap; 1-31 collection pieces; 1-30 track tiers with strictly ascending points; rewards only Coins or Gems, positive;
relic kind Title, Cosmetic or Badge; `linkedFrom` names an installed earlier season. The premium track is a future stub
(no member, no purchase).

Shipped: Golden Temple (2026-11), Frozen Kingdom (2026-12), Space Invasion (2027-01), Dragon Awakening (2027-02), each
with 10 collection pieces, 10 track tiers (50 to 1,300 points), completion at 1,000 points and a relic.

## Season rules (`seasons` in `game-config.v5.json`)

| Member | Meaning |
|---|---|
| `leaderboardSize` | Rows of the leaderboard (1-100) |
| `endingSoonHours` | SeasonEnding is queued this many hours before the end (once) |
| `questSlots` | Quests per period: `daily` (UTC day), `weekly` (ISO week), `monthly` (once per season) |
| `questTemplates` | `id`, `kind`, `period`, `description` (placeholders `{target}`, `{stone}`, `{minStones}`), `minTarget`..`maxTarget`, `points`, optional `stoneIds` (CollectStones), `minStones` (ToppleWithStones), `rewards` (Coins/Gems), `weight` |
| `practiceRivals` | Single-player mode: `names`, `minPointsPerDay`..`maxPointsPerDay` |

Quest kinds: `CollectStones` (stones of a type in toppled sequences), `ToppleWithStones` (TOPPLEs with at least Y
stones), `ChainReactions` (reaction firings), `EarnSeasonPoints` (points from claims), `Attacks`, `PerfectHits`
(attacker only) and `CollectShields` (shields gained from SHIELD stones). Stone quests may only name enabled stones that
every player can draw from the starting level, and the battle kinds need the battle section, so every quest is
achievable by everyone.

## Engine

- **Tick** (every meta intent, TOPPLE, and reads for display): a different running season replaces `state.Season` with
  fresh progress; daily and weekly quests are regenerated when their period key changes. Nothing outside
  `state.Season` changes, so the Machine, the Empire, Coins, Gems, the ledger and relics are kept.
- **Generation**: deterministic from (player, season, period, period key) with a pure integer hash; never from Machine
  power, level or wallet. A generated quest is frozen.
- **Progress**: TOPPLE, attacks and the daily gift advance quests and the collection; no hook changes a balance.
- **Points**: only claimed quests add points; the leaderboard ties go to whoever reached the points first, then to the
  player id.

## API

| Call | Body | Pays |
|---|---|---|
| `GET /api/v1/season/current` | — | the season view plus `leaderboard` (`entries`, `you`, `players`, `size`, `practiceRivals`) |
| `POST /api/v1/season/quest/claim` | `expectedRevision`, `questId` | quest points, `QuestReward` |
| `POST /api/v1/season/track/claim` | `expectedRevision`, `tier` (1-based) | `SeasonReward` |
| `POST /api/v1/season/collection/claim` | `expectedRevision` | `LoginCollection` (once per season) |
| `POST /api/v1/season/complete/claim` | `expectedRevision` | `SeasonReward` and the relic (once) |

Claims need the `Idempotency-Key` header; a replay returns the stored answer. Errors (422): `NotReady`,
`AlreadyClaimed`, `FeatureUnavailable` (no running season); `NotFound` (unknown quest, 404); `ValidationFailed` (400).
Bootstrap carries the season view (without the leaderboard) as `meta.season`; it is null when no season runs.

## Tests

`SEA-01`..`SEA-11` in `tests/DominoRush.SpecRunner/Specs/SeasonSpecs.cs`: shipped files, reset keeps permanent
progress, deterministic quests and period refresh, no scaling with Machine power, TOPPLE progress with an intact audit,
claim once / NotReady / AlreadyClaimed / replay, collection and attack progress, leaderboard order and ties with practice
rivals, catalog and rule refusals, HTTP, and the once-only notices.

## Integration notes

- `scripts/package-release.ps1` copies only `config/game-config.v*.json` and the schema; it must also copy
  `config/seasons/*.json`, or packaged servers run without seasons.
- The daily gift track must call `MetaEvents.AfterDailyClaim` in its claim so the collection fills.
- The dev sandbox config has no `seasons` section, so the season screen is hidden in `--dev`.

## Balancing questions

1. Quest points: daily 10, weekly 40, monthly 100 (about 1,700 points in a full month); track 50..1,300 and completion
   at 1,000 points. Are these the intended pace?
2. Quest targets (for example 15-25 Gold stones a day, 2-3 TOPPLEs of 8+ stones) are guesses; they should be tuned with
   the incentive simulation once the battle track (attacks, PERFECT hits, shields) is merged.
3. Unclaimed completed daily/weekly quests are replaced with their period, and unclaimed season rewards are lost at the
   season end (a tick never pays). Should the client warn more, or should the server keep them claimable for a grace
   period?
4. Collection: 10 pieces per month, one per daily gift day; the set pays 1,500 Coins + 15 Gems. Should missed days be
   recoverable?
5. `CollectShields` counts shields gained (`ShieldsAfter - ShieldsBefore`); with a full shield bank no progress is made.
   Should overflow shields (converted to Coins) count too?
6. Practice rivals earn 10-40 points per season day (about 750 a month). Is that a good single-player benchmark?
7. All quest points are equal within a period regardless of the drawn target. Should points scale with the target?

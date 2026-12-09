# ADR-0017: Season engine — data-file seasons, generated quests and quest-only scoring

- Status: Accepted (2026-12-08)
- Context: Continuation spec 7 asks for monthly adventures (Golden Temple, Frozen Kingdom, Space Invasion, Dragon
  Awakening) on one engine: a theme, a seasonal collection (spec 6: one piece per daily login), daily, weekly and
  monthly quests generated from templates, a free reward track (premium only as a stub), a leaderboard, a completion
  reward and a permanent relic with no power. A season reset must keep the Machine, the Empire, Coins, Gems and relics,
  and seasonal scoring must not scale with permanent Machine power. A new month must need data only, no code.

## Decision

1. **Seasons are data files.** `config/seasons/<id>.json` holds one season: `id`, `displayName`, `themeId` (meadow,
   golden-temple, frozen-kingdom, space-invasion, dragon-awakening), UTC `startsAt` (inclusive) and `endsAt`
   (exclusive), `collection` (pieces and the set reward), `track` (ascending point thresholds with rewards),
   `completion` (points and reward), `relic` (id, name, kind Title/Cosmetic/Badge) and an optional `linkedFrom`
   (a cosmetic unlocked by the relic of an earlier season). `FileSeasonCatalog` reads every file strictly (no unknown
   or missing members) at start-up and validates it (`GameConfigValidator.ValidateSeasonDefinition`) and the set
   (`ValidateSeasonCatalog`: unique ids, no overlaps, links only to earlier seasons). One invalid file refuses the start
   with a `ConfigLoadException` naming the file, path and problem. No folder or no files means no season. Every reward
   is Coins or Gems. Four seasons ship, 2026-11 to 2027-02, back to back.
2. **Global rules in the versioned config.** `seasons` in `game-config.v5.json` holds `leaderboardSize`,
   `endingSoonHours`, `questSlots` (daily, weekly, monthly), `questTemplates` and `practiceRivals`. A config without the
   section has no seasons. The schema definition is strict; the validator also checks cross references (a stone quest
   only names enabled stones every player can draw from the starting level; battle quests need the battle section;
   every period with slots has templates).
3. **Tick, not a reset job.** `SeasonEngine.Tick` runs first in every meta intent, in TOPPLE and (display only) in
   reads. When `state.Season.SeasonId` differs from the running season it replaces `state.Season` with fresh progress;
   nothing outside `state.Season` is touched, so Machine, Empire, wallet, ledger and `state.Relics` survive by
   construction. Between seasons the old progress is kept untouched until the next season starts. There is no global
   reset job: each player's reset is committed with their next action, and the leaderboard only counts players whose
   progress has the current season id.
4. **Deterministic generated quests.** `QuestGenerator` draws, per period, `questSlots` templates by weight without
   replacement, a target uniformly in `minTarget..maxTarget` and a stone from `stoneIds`, from a pure integer hash
   (FNV-1a 64 of player, season, period and period key, then SplitMix64). Period keys: the UTC day `yyyyMMdd`, the ISO
   week `yyyy'w'ww` and `season`. Daily and weekly quests are replaced when their key changes; monthly quests are
   generated once per season. A quest is frozen when generated (kind, stone, target, points, rewards), so a config
   change never alters it. No permanent progress is an input, so targets never scale with Machine power.
5. **Hooks record progress only.** `AfterTopple` counts stones of a type, TOPPLEs with at least `minStones`, chain
   reactions (`run.Reactions`) and shields gained (`ShieldsAfter - ShieldsBefore`); `AfterAttack` counts attacks and
   PERFECT hits for the attacker; `AfterDailyClaim` adds one collection piece per UTC day. Progress is capped at the
   target and a completion queues QuestCompleted. No hook changes an audited balance.
6. **Points only from claims.** Seasonal points come only from claiming completed quests (`EarnSeasonPoints` quests
   count them). The leaderboard is therefore fair: the same target distribution for everyone and no Machine scaling.
7. **Four idempotent claims.** `POST /api/v1/season/quest/claim {questId}` (`season-quest-claim`, `QuestReward`),
   `/season/track/claim {tier}` (`season-track-claim`, `SeasonReward`), `/season/collection/claim` (`LoginCollection`)
   and `/season/complete/claim` (`SeasonReward` plus the relic into `PlayerState.Relics`, once). They use
   `MetaMutation` (key, revision, tick, commit with the stored answer) and pay only through `Economy.Apply`. Errors:
   `NotReady` before completion, `AlreadyClaimed` after, `FeatureUnavailable` without a running season, `NotFound` for
   an unknown quest, `ValidationFailed` for an unknown tier.
8. **Leaderboard on read.** `GET /api/v1/season/current` reads every player without locks (an unreadable file is
   skipped), ranks the current season's players by points, then by the earlier `PointsReachedAt`, then by ordinal
   player id, returns the top `leaderboardSize` and the requester's own rank. Other players appear as stable
   `Player ####` tags, never their ids. In the single-player `local` mode, labelled practice rivals with deterministic
   points per started season day are listed separately and never mixed into the real ranks.
9. **Notifications.** SeasonStarted and SeasonEnding are queued once per season (flags in `SeasonProgress`);
   SeasonEnding when fewer than `endingSoonHours` remain.

## Consequences

- A new month is a new JSON file; overlapping or broken files cannot start a server.
- Unclaimed rewards of a finished season are not paid automatically (a tick never pays); the screen shows a countdown
  and SeasonEnding is queued in time. Daily and weekly quests that were completed but not claimed are replaced with
  their period.
- Reading the leaderboard is O(players) per request (pilot scale, like attack targets); a database adapter can make it
  an indexed query (ADR-0011).
- The premium track is a documented stub only: no file member, no purchase.
- `scripts/package-release.ps1` must copy `config/seasons/*.json` into packages (see `docs/seasons.md`).

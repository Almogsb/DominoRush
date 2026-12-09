# Daily gift and notifications

Continuation spec sections 6 (daily gift and login streak) and 10 (notifications). Design decisions:
[ADR-0018](adr/0018-daily-gift-and-notifications.md). Specs: `DAY-01`..`DAY-07`, `NOT-01`..`NOT-05`
(`tests/DominoRush.SpecRunner/Specs/DailySpecs.cs`).

## Player view

- **Daily gift screen** (`js/features/daily.js`): a 7-day calendar (claimed days carry a check, today is framed in
  gold, upcoming days show their rewards; day 7 shows its chest), the streak ribbon, a big claim button, the time of
  the next gift and the grace rule. The screen button shows `!` while a gift is waiting. After a claim a toast shows
  exactly what the server granted (and how many turns fit when the turn wallet was nearly full).
- **Inbox** (`js/features/notifications.js`): newest first, unread items framed in gold with a red dot, "Read",
  "Mark all read" and a shortcut to the related screen (gift, battle revenge, season). The screen button shows the
  unread count. New unread messages are announced with a toast (at most two per refresh); messages that arrived in
  quiet hours are listed but never announced.
- **Break reminder**: after `breakReminderMinutes` of continuous visible play a gentle toast suggests a break; hiding
  the game for `breakResetMinutes` restarts the count.

## Rules

| Rule | Where |
|---|---|
| One claim per server day; the day starts at `daily.resetHour` UTC | `DailyCalendar`, `DailyGift.Status` |
| 7-day cycle, restarts at day 1 after day 7 | `DailyGift.Status` |
| Gap since the last claim <= 1 + `streakGraceDays`: the streak continues and records grace; otherwise day 1 | `DailyGift.Status`, `DailyGift.Claimed` |
| Coins and Gems via `Economy.Apply` (`DailyGift`), one transaction per currency | `DailyFeature.Claim` |
| Turns: settle regeneration, then `min(turns, capacity - current)` | `DailyFeature.Claim` |
| `MetaEvents.AfterDailyClaim` after the claim (season login collection) | `DailyFeature.Claim` |
| Per-type and per-day caps, bounded queue keeping the newest, quiet hours queue silently | `NotificationQueue.Push` |
| `TurnsFull`, `DailyGiftAvailable`, `StreakAtRisk` at most once per day; never changes a balance | `NotificationQueue.Tick` |

## API

| Method and path | Body | Answers |
|---|---|---|
| `POST /api/v1/daily/claim` | `{ "expectedRevision": n }` + `Idempotency-Key` | `200` `DailyClaimResponse`; `422 AlreadyClaimed` (details `nextClaimAt`); `422 FeatureUnavailable`; `409 RevisionConflict`; `400` without key or with extra fields |
| `POST /api/v1/notifications/read` | `{ "expectedRevision": n, "notificationId"?: "ntf-3" }` + `Idempotency-Key` | `200 { revision, marked, unread }`; `404 NotFound` for an unknown id |
| `GET /api/v1/daily` | | `DailyView` |
| `GET /api/v1/notifications` | | `NotificationsView` |

Bootstrap carries the same views as `meta.daily` and `meta.notifications` (null when the active config has no such
section).

## Config (`config/game-config.v5.json`)

```json
"daily": {
  "resetHour": 0,
  "streakGraceDays": 1,
  "days": [ { "day": 1, "rewards": [ { "rewardType": "Coins", "amount": 50 } ] }, "... 7 days; optional turns and chest" ]
},
"notifications": {
  "maxItems": 30, "maxPerDay": 10, "defaultMaxPerType": 2,
  "perType": [ { "type": "DailyGiftAvailable", "maxPerDay": 1 }, { "type": "StreakAtRisk", "maxPerDay": 1 } ],
  "quietHours": { "startHour": 22, "endHour": 7 },
  "streakAtRiskHour": 20, "breakReminderMinutes": 120, "breakResetMinutes": 15
}
```

Validation: the strict schema (`additionalProperties: false`, hours 0-23, exactly 7 days, positive amounts, caps
>= 0) plus semantic checks in `GameConfigValidator.Daily.cs`: days listed in order 1-7, each day gives something,
reward types must be configured and creditable by `DailyGift` (Coins or Gems only), each reward type once per
bundle, notification types are identifiers listed once.

### v5 values

| Day | Coins | Gems | Turns | Chest |
|---|---|---|---|---|
| 1 | 50 | | | |
| 2 | 75 | | 5 | |
| 3 | 100 | 2 | | |
| 4 | 150 | | 10 | |
| 5 | 200 | 3 | | |
| 6 | 300 | | 15 | |
| 7 | 400 + 600 | 5 + 5 | 20 | Grand chest (600 Coins, 5 Gems, 20 turns) |

A full week gives 1,875 Coins, 15 Gems and up to 50 turns.

## Balancing questions

1. Daily rewards: are 50/75/100/150/200/300 Coins plus a 1,000-Coin day 7 right next to TOPPLE income (a typical
   qualifying TOPPLE gives tens to hundreds of Coins)? Should rewards grow with the player's level?
2. Gems: 2, 3 and 10 Gems on days 3, 5 and 7 (15 per week) against Gem packs costing 5-50 Gems.
3. Turns on days 2, 4, 6 and 7 (5/10/15/20) are lost when the turn wallet is full. Should the excess convert to
   something (like shield overflow) or should the gift wait until there is room?
4. Grace: 1 day, unlimited per streak. Should grace be limited per cycle (for example once per week)?
5. Reset hour 0 UTC and quiet hours 22-7 UTC for everyone: player time zones are not modelled yet.
6. Caps: 2 per type per day (1 for gift and streak reminders), 10 per day overall, inbox of 30.
7. Streak at risk from 20:00 UTC on the last day the streak can continue (not on every unclaimed day).
8. Break reminder after 120 minutes of continuous play; 15 minutes hidden restarts the count.

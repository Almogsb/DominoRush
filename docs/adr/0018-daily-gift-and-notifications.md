# ADR-0018: Daily gift, login streak and in-app notifications

- Status: Accepted (2026-12-08)
- Context: Continuation spec 6 (daily gift and login streak) and 10 (notifications). Every reward must go through the
  single currency ledger, every mutation must be idempotent and revision checked, ticks and hooks must never change
  an audited balance, and all numbers live in the versioned config (v5).

## Decision

1. **Server day.** A gift day starts at `daily.resetHour` (UTC, 0-23) and is stored as `yyyy-MM-dd`
   (`DailyCalendar.DayOf`). One claim per server day; a second claim is `422 AlreadyClaimed` with `nextClaimAt`. A
   clock that moves back behind the last claimed day never opens a second claim for that day. Notification "per
   day" counters use the same day, so "once per day" means the same thing everywhere.
2. **7-day cycle and grace.** `daily.days` lists exactly 7 days in order. A claim continues the streak when the gap
   since the last claimed day is at most `1 + streakGraceDays` (the missed days are added to `GraceUsed`), and gives
   the next cycle day (day 7 is followed by day 1). A longer gap restarts the streak at day 1 and clears `GraceUsed`.
   `DailyRewardState` stores `StreakDay` (1-7), `LastClaimDate`, `GraceUsed`, `TotalClaims` and `Streak` (claims in a
   row, not wrapped at 7). Grace is unlimited per streak: only the gap between two claims counts.
3. **Rewards.** A day gives Coins and Gems (`rewards`), turns and an optional `chest` bundle on top (v5: day 7). Coins
   and Gems are one `Economy.Apply` transaction per currency with reason `DailyGift` and source
   `daily-<day>-day<n>`. Turns settle regeneration first (`TurnMath.Regenerate`) and then add
   `min(turns, capacity - current)`, so the wallet never exceeds capacity; the answer reports `turnsOffered` and
   `turnsGranted`. The claim then marks the gift reminders read and calls `MetaEvents.AfterDailyClaim` (the season
   track's monthly login collection).
4. **Protocol.** `POST /api/v1/daily/claim {expectedRevision}` (operation `daily-claim`) and
   `POST /api/v1/notifications/read {expectedRevision, notificationId?}` (operation `notifications-read`; omitted or
   null marks all, an unknown id is `404 NotFound`) run through `MetaMutation`: Idempotency-Key, revision check, meta
   tick, one atomic commit with the stored answer; a retry gets the stored answer. Both are `422 FeatureUnavailable`
   when the active config has no such section. `GET /api/v1/daily` and `GET /api/v1/notifications` read the views.
5. **Notification queue.** `NotificationQueue.Push` drops a message when its type has reached its per-day cap
   (`perType`, else `defaultMaxPerType`) or the day has reached `maxPerDay`. The queue keeps the newest `maxItems`
   (ids `ntf-<serial>` are never reused). **Quiet hours queue silently**: a message created inside
   `quietHours` (UTC, wraps past midnight, equal hours mean none) is stored with `Silent = true`; the inbox lists it,
   the client never toasts it, and it counts toward the caps. Suppressing would lose information the player needs
   later (for example "You were attacked"), and an in-app queue never wakes anyone.
6. **Tick.** `NotificationQueue.Tick` (inside `MetaTick.Apply`) adds, each at most once per day: `TurnsFull` when the
   stored wallet was not full but regeneration has filled it (a wallet that was already full when stored is not
   news); `DailyGiftAvailable` while today's gift is unclaimed; `StreakAtRisk` on the last day a claim still
   continues the streak, from `streakAtRiskHour` (UTC) until that day ends. Earlier days are not "at risk" because a
   grace day would still keep the streak. The tick is pure: regeneration is computed only to decide, and only the
   queue changes. Bootstrap shows the ticked queue without storing it; the next meta intent or TOPPLE commits it.
7. **Views.** `DailyView` (7 days with Claimed/Today/Upcoming, today's day, streak, can-claim, next claim time,
   streak expiry, grace allowance and use) and `NotificationsView` (newest first, unread count,
   `breakReminderMinutes`, `breakResetMinutes`) are `boot.meta.daily` and `boot.meta.notifications`; null hides them.
8. **Break reminder.** A client timer (`notifications.js`) counts continuous visible play and shows a gentle toast
   after `breakReminderMinutes` (v5: 120); hiding the game for `breakResetMinutes` (v5: 15) or longer restarts the
   count. It is presentation only and changes nothing on the server.

## Consequences

- Daily gifts are fully explained by the currency ledger; the audit (`Other` kind) checks the wallet moved by
  exactly the ledger. Turns from the gift never fill above capacity.
- Days and quiet hours are UTC for every player until player time zones exist.
- Other features queue messages with `NotificationQueue.Push`; caps and quiet hours apply to them automatically.
- Push notifications outside the app need approved services and stay a future phase.

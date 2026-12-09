using System.Globalization;

namespace DominoRush.Domain;

// Owned by the daily gift and notifications track. Other features push messages through NotificationQueue.Push and the
// meta tick calls NotificationQueue.Tick; keep these signatures.

public static class NotificationTypes
{
    public const string TurnsFull = "TurnsFull";
    public const string DailyGiftAvailable = "DailyGiftAvailable";
    public const string StreakAtRisk = "StreakAtRisk";
    public const string Attacked = "Attacked";
    public const string ShieldConsumed = "ShieldConsumed";
    public const string SeasonEnding = "SeasonEnding";
    public const string SeasonStarted = "SeasonStarted";
    public const string QuestCompleted = "QuestCompleted";
}

/// <summary>
/// The in-app notification queue (continuation spec 10). Per-type and per-day caps count the messages queued on the
/// current server day; a capped message is dropped. During quiet hours a message is still queued, but silently (inbox
/// only, never announced). The queue is bounded and keeps the newest. Nothing here changes an audited balance.
/// </summary>
public static class NotificationQueue
{
    /// <summary>Queues a message unless a cap suppresses it; never changes anything else.</summary>
    public static PlayerState Push(PlayerState state, GameConfig active, string type, string title, string body, DateTimeOffset now)
    {
        if (active.Notifications is not { } rules || string.IsNullOrEmpty(type))
        {
            return state;
        }

        var queue = Rolled(state.Notifications, active, now);
        int ofType = SentOfType(queue, type);
        if (ofType >= rules.MaxPerDayOf(type) || queue.SentToday.Sum(c => c.Count) >= rules.MaxPerDay)
        {
            return state;
        }

        long serial = queue.Serial + 1;
        var item = new NotificationItem(IdOf(serial), type, title, body, now) { Silent = rules.QuietHours?.Contains(now) ?? false };
        var items = queue.Items.Append(item).ToList();
        int max = Math.Max(1, rules.MaxItems);
        if (items.Count > max)
        {
            items.RemoveRange(0, items.Count - max);
        }

        var counts = queue.SentToday.Where(c => !string.Equals(c.Type, type, StringComparison.Ordinal))
            .Append(new NotificationCount(type, ofType + 1))
            .OrderBy(c => c.Type, StringComparer.Ordinal)
            .ToList();
        return state with { Notifications = queue with { Items = items, Serial = serial, SentToday = counts } };
    }

    /// <summary>
    /// Time-based messages, each at most once per day: turns became full since the last commit, the daily gift is
    /// available, and the streak is at risk. Pure: regeneration is computed only to decide, never stored.
    /// </summary>
    public static PlayerState Tick(PlayerState state, GameConfig active, DateTimeOffset now)
    {
        if (active.Notifications is not { } rules)
        {
            return state;
        }

        var stored = state.TurnWallet;
        if (stored.Current < stored.Capacity
            && stored.RegenerationIntervalSeconds > 0
            && TurnMath.Regenerate(stored, now).Current >= stored.Capacity
            && !SentToday(state, active, NotificationTypes.TurnsFull, now))
        {
            state = Push(state, active, NotificationTypes.TurnsFull, "Turns are full", "Your turn wallet is full. PLACE stones so no turn goes to waste.", now);
        }

        if (active.Daily is { Days.Count: > 0 } daily)
        {
            var status = DailyGift.Status(state.Daily, daily, now);
            if (status.CanClaim && !SentToday(state, active, NotificationTypes.DailyGiftAvailable, now))
            {
                string body = string.Create(CultureInfo.InvariantCulture, $"Day {status.Day} of your daily gift is waiting.");
                state = Push(state, active, NotificationTypes.DailyGiftAvailable, "Daily gift ready", body, now);
            }

            if (DailyGift.StreakAtRisk(state.Daily, daily, status, rules.StreakAtRiskHour, now)
                && !SentToday(state, active, NotificationTypes.StreakAtRisk, now))
            {
                string body = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Claim today's gift before {status.StreakExpiresAt:HH:mm} UTC to keep your {state.Daily.Streak}-day streak.");
                state = Push(state, active, NotificationTypes.StreakAtRisk, "Streak at risk", body, now);
            }
        }

        return state;
    }

    /// <summary>Marks one message (by id) or every message as read; null when the id is unknown.</summary>
    public static (PlayerState State, int Marked)? MarkRead(PlayerState state, string? notificationId)
    {
        var items = state.Notifications.Items;
        if (notificationId is not null && !items.Any(i => string.Equals(i.NotificationId, notificationId, StringComparison.Ordinal)))
        {
            return null;
        }

        int marked = 0;
        var next = items.Select(i =>
        {
            if (i.Read || (notificationId is not null && !string.Equals(i.NotificationId, notificationId, StringComparison.Ordinal)))
            {
                return i;
            }

            marked++;
            return i with { Read = true };
        }).ToList();
        return (marked == 0 ? state : state with { Notifications = state.Notifications with { Items = next } }, marked);
    }

    /// <summary>Marks every message of <paramref name="types"/> as read (a claimed gift answers its reminders).</summary>
    public static PlayerState MarkTypesRead(PlayerState state, params string[] types)
    {
        if (!state.Notifications.Items.Any(i => !i.Read && types.Contains(i.Type, StringComparer.Ordinal)))
        {
            return state;
        }

        var items = state.Notifications.Items.Select(i => !i.Read && types.Contains(i.Type, StringComparer.Ordinal) ? i with { Read = true } : i).ToList();
        return state with { Notifications = state.Notifications with { Items = items } };
    }

    public static string IdOf(long serial) => string.Create(CultureInfo.InvariantCulture, $"ntf-{serial}");

    /// <summary>Whether a message of <paramref name="type"/> was already queued on today's server day.</summary>
    public static bool SentToday(PlayerState state, GameConfig active, string type, DateTimeOffset now) =>
        SentOfType(Rolled(state.Notifications, active, now), type) > 0;

    /// <summary>The queue with its day counters moved to today's server day.</summary>
    private static NotificationState Rolled(NotificationState queue, GameConfig active, DateTimeOffset now)
    {
        string today = DailyCalendar.Format(DailyCalendar.DayOf(now, DailyCalendar.ResetHourOf(active)));
        return string.Equals(queue.Day, today, StringComparison.Ordinal) ? queue : queue with { Day = today, SentToday = [] };
    }

    private static int SentOfType(NotificationState queue, string type) =>
        queue.SentToday.FirstOrDefault(c => string.Equals(c.Type, type, StringComparison.Ordinal))?.Count ?? 0;
}

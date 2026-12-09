namespace DominoRush.Domain;

// Owned by the daily gift and notifications track. The GameConfig properties Daily and Notifications keep these types.
// A null section switches the feature off.

/// <summary>Daily gift and login streak (continuation spec 6).</summary>
public sealed record DailyRules
{
    /// <summary>Hour (0-23, UTC) at which a new gift day starts.</summary>
    public int ResetHour { get; init; }

    /// <summary>Missed days forgiven between two claims before the streak restarts at day 1.</summary>
    public int StreakGraceDays { get; init; } = 1;

    /// <summary>The cycle, exactly 7 days in order; after the last day the cycle restarts at day 1.</summary>
    public IReadOnlyList<DailyDayReward> Days { get; init; } = [];
}

/// <summary>One day of the cycle: Coins and Gems (ledgered as DailyGift), turns (never above capacity) and an optional chest.</summary>
public sealed record DailyDayReward(int Day)
{
    public IReadOnlyList<RewardAmount> Rewards { get; init; } = [];

    public int Turns { get; init; }

    /// <summary>A bigger bundle granted on top of the day's rewards (day 7 in v5).</summary>
    public DailyChest? Chest { get; init; }

    /// <summary>The day's rewards plus the chest, one amount per currency in ordinal order.</summary>
    public IReadOnlyList<RewardAmount> TotalRewards() =>
        Rewards.Concat(Chest?.Rewards ?? [])
            .GroupBy(r => r.RewardType, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new RewardAmount(g.Key, g.Sum(r => r.Amount)))
            .Where(r => r.Amount > 0)
            .ToList();

    public int TotalTurns() => Turns + (Chest?.Turns ?? 0);
}

public sealed record DailyChest(string DisplayName)
{
    public IReadOnlyList<RewardAmount> Rewards { get; init; } = [];

    public int Turns { get; init; }
}

/// <summary>In-app notifications (continuation spec 10). Days follow the daily gift's reset hour (0 without a daily section).</summary>
public sealed record NotificationRules
{
    /// <summary>Messages kept in the inbox; the oldest are dropped first.</summary>
    public int MaxItems { get; init; } = 30;

    /// <summary>Messages queued per day over all types.</summary>
    public int MaxPerDay { get; init; } = 10;

    /// <summary>Messages queued per day of a type without its own entry in <see cref="PerType"/>.</summary>
    public int DefaultMaxPerType { get; init; } = 2;

    public IReadOnlyList<NotificationTypeCap> PerType { get; init; } = [];

    /// <summary>UTC hours in which messages are queued silently (inbox only, no toast); null for none.</summary>
    public QuietHours? QuietHours { get; init; }

    /// <summary>UTC hour from which a streak that ends today is reported as at risk.</summary>
    public int StreakAtRiskHour { get; init; } = 20;

    /// <summary>Minutes of continuous play after which the client suggests a break.</summary>
    public int BreakReminderMinutes { get; init; } = 120;

    /// <summary>Minutes the game may stay hidden before the client restarts the play-time count.</summary>
    public int BreakResetMinutes { get; init; } = 15;

    public int MaxPerDayOf(string type) =>
        PerType.FirstOrDefault(c => string.Equals(c.Type, type, StringComparison.Ordinal))?.MaxPerDay ?? DefaultMaxPerType;
}

public sealed record NotificationTypeCap(string Type, int MaxPerDay);

/// <summary>From <see cref="StartHour"/> (inclusive) to <see cref="EndHour"/> (exclusive), UTC; wraps past midnight. Equal hours mean none.</summary>
public sealed record QuietHours(int StartHour, int EndHour)
{
    public bool Contains(DateTimeOffset now)
    {
        int hour = now.UtcDateTime.Hour;
        return StartHour < EndHour
            ? hour >= StartHour && hour < EndHour
            : StartHour > EndHour && (hour >= StartHour || hour < EndHour);
    }
}

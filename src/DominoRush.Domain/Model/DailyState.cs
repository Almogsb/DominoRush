namespace DominoRush.Domain;

// Owned by the daily gift and notifications track; the PlayerState properties Daily and Notifications keep these types.

/// <summary>Daily gift and login streak (continuation spec 6). Owned by the daily track.</summary>
public sealed record DailyRewardState
{
    /// <summary>Day of the 7-day cycle claimed last (1-7); 0 before the first claim.</summary>
    public int StreakDay { get; init; }

    /// <summary>Server day (yyyy-MM-dd, after the reset hour) of the last claim; null before the first claim.</summary>
    public string? LastClaimDate { get; init; }

    /// <summary>Grace days spent (missed days forgiven) in the current streak; 0 after a reset.</summary>
    public int GraceUsed { get; init; }

    public long TotalClaims { get; init; }

    /// <summary>Claims in a row in the current streak (not wrapped at 7); 0 before the first claim.</summary>
    public long Streak { get; init; }
}

/// <summary>In-app notification queue (continuation spec 10). Owned by the notifications track.</summary>
public sealed record NotificationState
{
    /// <summary>Oldest first; bounded by the config, the oldest are dropped first.</summary>
    public IReadOnlyList<NotificationItem> Items { get; init; } = [];

    /// <summary>Last issued notification number; ids are never reused.</summary>
    public long Serial { get; init; }

    /// <summary>Server day (yyyy-MM-dd) that <see cref="SentToday"/> counts; null before the first message.</summary>
    public string? Day { get; init; }

    /// <summary>Messages queued on <see cref="Day"/> by type, for the per-type and per-day caps (ordinal order).</summary>
    public IReadOnlyList<NotificationCount> SentToday { get; init; } = [];
}

public sealed record NotificationCount(string Type, int Count);

public sealed record NotificationItem(string NotificationId, string Type, string Title, string Body, DateTimeOffset CreatedAt)
{
    public bool Read { get; init; }

    /// <summary>Queued during quiet hours: shown in the inbox, never announced with a toast.</summary>
    public bool Silent { get; init; }
}

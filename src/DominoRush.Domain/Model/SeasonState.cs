namespace DominoRush.Domain;

// The PlayerState properties Season and Relics keep these types.

/// <summary>
/// Progress in the current monthly season (continuation spec 7). Everything here belongs to <see cref="SeasonId"/>: when
/// another season is running, the season tick replaces it with fresh progress. Permanent progress (Machine, Empire, Coins,
/// Gems, Relics) lives elsewhere and is never touched by that reset.
/// </summary>
public sealed record SeasonProgress
{
    /// <summary>The season this progress belongs to; a different current season resets everything here.</summary>
    public string? SeasonId { get; init; }

    /// <summary>Seasonal points; only claimed quests add points, so the leaderboard does not scale with Machine power.</summary>
    public long Points { get; init; }

    /// <summary>When <see cref="Points"/> reached its current value: the leaderboard's first tie-break.</summary>
    public DateTimeOffset? PointsReachedAt { get; init; }

    /// <summary>Daily, weekly and monthly quests, in period order.</summary>
    public IReadOnlyList<QuestInstance> Quests { get; init; } = [];

    /// <summary>The UTC day (yyyyMMdd) the daily quests were generated for.</summary>
    public string? DailyKey { get; init; }

    /// <summary>The ISO week (yyyy'w'ww) the weekly quests were generated for.</summary>
    public string? WeeklyKey { get; init; }

    /// <summary>UTC days (yyyy-MM-dd) on which a daily claim earned a collection piece; piece n is the n-th day.</summary>
    public IReadOnlyList<string> CollectionDays { get; init; } = [];

    public bool CollectionClaimed { get; init; }

    /// <summary>Claimed tiers of the free reward track (1-based).</summary>
    public IReadOnlyList<int> ClaimedTiers { get; init; } = [];

    public bool CompletionClaimed { get; init; }

    /// <summary>SeasonStarted was queued for this season (once).</summary>
    public bool StartNotified { get; init; }

    /// <summary>SeasonEnding was queued for this season (once).</summary>
    public bool EndingNotified { get; init; }
}

/// <summary>
/// A generated quest, frozen when generated: a later config change never alters its target, points or rewards.
/// </summary>
/// <param name="QuestId">Stable id: <c>{period}-{periodKey}-{slot}</c> (for example <c>daily-20261208-1</c>).</param>
/// <param name="Period">One of <see cref="QuestPeriods"/>.</param>
public sealed record QuestInstance(string QuestId, string TemplateId, string Period, string Description, long Target)
{
    public string Kind { get; init; } = string.Empty;

    public string? StoneId { get; init; }

    public int? MinStones { get; init; }

    public long Points { get; init; }

    public IReadOnlyList<RewardAmount> Rewards { get; init; } = [];

    /// <summary>Never above <see cref="Target"/>.</summary>
    public long Progress { get; init; }

    public DateTimeOffset? CompletedAt { get; init; }

    public bool Claimed { get; init; }
}

/// <summary>A permanent cosmetic, title or achievement from a completed season; never competitive power.</summary>
public sealed record Relic(string RelicId, string SeasonId, string DisplayName, DateTimeOffset EarnedAt)
{
    /// <summary>One of <see cref="RelicKinds"/>.</summary>
    public string Kind { get; init; } = RelicKinds.Title;
}

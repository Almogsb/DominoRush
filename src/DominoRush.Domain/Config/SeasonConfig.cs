namespace DominoRush.Domain;

// The GameConfig property Seasons keeps the SeasonRules type. Season definitions themselves are data files
// (config/seasons/*.json, ADR-0017). A null section switches seasons off.

/// <summary>
/// Global season rules (continuation spec 7): leaderboard size, quest slots per period, the quest templates every season
/// draws from, the ending-soon notice and the practice rivals of the single-player mode.
/// </summary>
public sealed record SeasonRules
{
    public int LeaderboardSize { get; init; } = 20;

    /// <summary>Hours before a season ends when the SeasonEnding notice is queued (once per season).</summary>
    public int EndingSoonHours { get; init; } = 48;

    public QuestSlots QuestSlots { get; init; } = new();

    /// <summary>Quests are generated from these templates; targets never depend on Machine power or level.</summary>
    public IReadOnlyList<QuestTemplate> QuestTemplates { get; init; } = [];

    /// <summary>Labelled rivals shown next to (never inside) the real ranks when only one player plays; null shows none.</summary>
    public PracticeRivalRules? PracticeRivals { get; init; }
}

/// <summary>How many quests each period offers. Daily quests refresh every UTC day, weekly every ISO week, monthly once per season.</summary>
public sealed record QuestSlots
{
    public int Daily { get; init; } = 3;

    public int Weekly { get; init; } = 3;

    public int Monthly { get; init; } = 3;
}

/// <summary>
/// One quest template. A quest draws its target uniformly from <see cref="MinTarget"/>..<see cref="MaxTarget"/> and, for
/// <see cref="QuestKinds.CollectStones"/>, one of <see cref="StoneIds"/>. <see cref="Description"/> may use the
/// placeholders <c>{target}</c>, <c>{stone}</c> and <c>{minStones}</c>. Claiming the quest grants <see cref="Points"/>
/// seasonal points (the only source of points) and the optional Coins/Gems <see cref="Rewards"/>.
/// </summary>
public sealed record QuestTemplate(string Id, string Kind, string Period, string Description, int MinTarget, int MaxTarget, long Points)
{
    public IReadOnlyList<string> StoneIds { get; init; } = [];

    /// <summary><see cref="QuestKinds.ToppleWithStones"/>: stones a TOPPLE needs to count.</summary>
    public int? MinStones { get; init; }

    public IReadOnlyList<RewardAmount> Rewards { get; init; } = [];

    /// <summary>Relative chance of the template among the templates of its period.</summary>
    public int Weight { get; init; } = 1;
}

public static class QuestKinds
{
    /// <summary>Collect X {stone} stones (counted in toppled sequences).</summary>
    public const string CollectStones = "CollectStones";

    /// <summary>Complete X TOPPLEs with at least Y stones.</summary>
    public const string ToppleWithStones = "ToppleWithStones";

    /// <summary>Trigger X chain reactions (reaction firings of toppled sequences).</summary>
    public const string ChainReactions = "ChainReactions";

    /// <summary>Earn X seasonal points (from claiming other quests).</summary>
    public const string EarnSeasonPoints = "EarnSeasonPoints";

    /// <summary>Perform X attacks.</summary>
    public const string Attacks = "Attacks";

    /// <summary>Achieve X PERFECT hits in the timing game.</summary>
    public const string PerfectHits = "PerfectHits";

    /// <summary>Collect X shields from SHIELD stones.</summary>
    public const string CollectShields = "CollectShields";

    public static readonly IReadOnlyList<string> All = [CollectStones, ToppleWithStones, ChainReactions, EarnSeasonPoints, Attacks, PerfectHits, CollectShields];

    /// <summary>Kinds that need the battle section: without battles they could never complete.</summary>
    public static readonly IReadOnlyList<string> NeedBattles = [Attacks, PerfectHits, CollectShields];
}

public static class QuestPeriods
{
    public const string Daily = "Daily";
    public const string Weekly = "Weekly";
    public const string Monthly = "Monthly";

    public static readonly IReadOnlyList<string> All = [Daily, Weekly, Monthly];

    public static int Order(string period) => period switch
    {
        Daily => 0,
        Weekly => 1,
        _ => 2,
    };
}

/// <summary>Practice rivals earn a deterministic number of points per season day, drawn from the range below.</summary>
public sealed record PracticeRivalRules(IReadOnlyList<string> Names, long MinPointsPerDay, long MaxPointsPerDay);

/// <summary>
/// One monthly adventure, loaded from <c>config/seasons/&lt;id&gt;.json</c> (continuation spec 7). A new month needs a new
/// data file only. Every reward is Coins or Gems, paid through the currency ledger by explicit claims.
/// </summary>
/// <param name="ThemeId">The visual environment of the season (one of <see cref="SeasonThemes.All"/>).</param>
/// <param name="StartsAt">Inclusive start (UTC).</param>
/// <param name="EndsAt">Exclusive end (UTC); seasons never overlap.</param>
public sealed record SeasonDefinition(string Id, string DisplayName, string ThemeId, DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    /// <summary>The monthly login collection (continuation spec 6): one piece per daily gift claim.</summary>
    public SeasonCollection? Collection { get; init; }

    /// <summary>The free reward track: point thresholds in ascending order; tier n is entry n - 1.</summary>
    public IReadOnlyList<SeasonTrackTier> Track { get; init; } = [];

    public SeasonCompletion? Completion { get; init; }

    /// <summary>The permanent cosmetic the completion claim grants; never competitive power.</summary>
    public SeasonRelic? Relic { get; init; }

    /// <summary>A cosmetic unlocked for players who hold the relic of an earlier season.</summary>
    public SeasonLink? LinkedFrom { get; init; }

    public bool IsRunning(DateTimeOffset now) => StartsAt <= now && now < EndsAt;
}

public sealed record SeasonCollection(string DisplayName, IReadOnlyList<CollectionPiece> Pieces, IReadOnlyList<RewardAmount> Rewards);

public sealed record CollectionPiece(string Id, string DisplayName);

public sealed record SeasonTrackTier(long Points, IReadOnlyList<RewardAmount> Rewards);

/// <summary>The season counts as completed at <see cref="Points"/> seasonal points.</summary>
public sealed record SeasonCompletion(long Points, IReadOnlyList<RewardAmount> Rewards);

public sealed record SeasonRelic(string Id, string DisplayName, string Kind);

/// <param name="SeasonId">The earlier season whose relic unlocks <paramref name="DisplayName"/>.</param>
public sealed record SeasonLink(string SeasonId, string DisplayName);

public static class RelicKinds
{
    public const string Title = "Title";
    public const string Cosmetic = "Cosmetic";
    public const string Badge = "Badge";

    public static readonly IReadOnlyList<string> All = [Title, Cosmetic, Badge];
}

public static class SeasonThemes
{
    public static readonly IReadOnlyList<string> All = ["meadow", "golden-temple", "frozen-kingdom", "space-invasion", "dragon-awakening"];
}

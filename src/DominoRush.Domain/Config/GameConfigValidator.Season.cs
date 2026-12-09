namespace DominoRush.Domain;

/// <summary>Validation of the season rules section (continuation spec 7). Season files are validated by <see cref="SeasonDefinitionValidator"/>.</summary>
public static partial class GameConfigValidator
{
    public const int MaxLeaderboardSize = 100;

    public const int MaxQuestSlots = 10;

    public const int MaxQuestTemplates = 100;

    public const int MaxQuestTarget = 100_000;

    public const long MaxQuestPoints = 100_000;

    static partial void ValidateSeasons(GameConfig config, Action<string, string> add)
    {
        if (config.Seasons is not { } rules)
        {
            return;
        }

        RequireRange(rules.LeaderboardSize, 1, MaxLeaderboardSize, "seasons.leaderboardSize", add);
        RequireRange(rules.EndingSoonHours, 1, 720, "seasons.endingSoonHours", add);
        RequireRange(rules.QuestSlots.Daily, 0, MaxQuestSlots, "seasons.questSlots.daily", add);
        RequireRange(rules.QuestSlots.Weekly, 0, MaxQuestSlots, "seasons.questSlots.weekly", add);
        RequireRange(rules.QuestSlots.Monthly, 0, MaxQuestSlots, "seasons.questSlots.monthly", add);
        if (rules.QuestTemplates.Count > MaxQuestTemplates)
        {
            add("seasons.questTemplates", F($"must have at most {MaxQuestTemplates} templates."));
        }

        UniqueIds(rules.QuestTemplates.Select(t => t.Id), "seasons.questTemplates", add);
        var currencies = new HashSet<string>(config.RewardTypes.Select(r => r.Id).Where(id => id is Currencies.Coins or Currencies.Gems), StringComparer.Ordinal);
        for (int i = 0; i < rules.QuestTemplates.Count; i++)
        {
            ValidateQuestTemplate(config, rules.QuestTemplates[i], F($"seasons.questTemplates[{i}]"), currencies, add);
        }

        foreach (string period in QuestPeriods.All)
        {
            if (QuestGenerator.Slots(rules, period) > 0 && !rules.QuestTemplates.Any(t => t.Period == period))
            {
                add("seasons.questTemplates", $"needs at least one {period} template for the {period} quest slots.");
            }
        }

        if (rules.PracticeRivals is { } rivals)
        {
            if (rivals.Names.Count is < 1 or > 10)
            {
                add("seasons.practiceRivals.names", "needs 1 to 10 names.");
            }

            if (rivals.Names.Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 40) || rivals.Names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != rivals.Names.Count)
            {
                add("seasons.practiceRivals.names", "names must be unique, non-empty and at most 40 characters.");
            }

            RequireRange(rivals.MinPointsPerDay, 0, MaxQuestPoints, "seasons.practiceRivals.minPointsPerDay", add);
            RequireRange(rivals.MaxPointsPerDay, rivals.MinPointsPerDay, MaxQuestPoints, "seasons.practiceRivals.maxPointsPerDay", add);
        }
    }

    private static void ValidateQuestTemplate(GameConfig config, QuestTemplate template, string path, HashSet<string> currencies, Action<string, string> add)
    {
        if (!QuestKinds.All.Contains(template.Kind))
        {
            add(path + ".kind", $"unknown quest kind '{template.Kind}'.");
        }

        if (!QuestPeriods.All.Contains(template.Period))
        {
            add(path + ".period", $"unknown period '{template.Period}'.");
        }

        if (string.IsNullOrWhiteSpace(template.Description) || template.Description.Length > 120)
        {
            add(path + ".description", "must be 1 to 120 characters.");
        }

        RequireRange(template.MinTarget, 1, MaxQuestTarget, path + ".minTarget", add);
        RequireRange(template.MaxTarget, Math.Max(1, template.MinTarget), MaxQuestTarget, path + ".maxTarget", add);
        RequireRange(template.Points, 1, MaxQuestPoints, path + ".points", add);
        RequireRange(template.Weight, 1, 1_000, path + ".weight", add);
        PositiveAmounts(template.Rewards, path + ".rewards", currencies, add, required: false);

        if (template.Kind == QuestKinds.CollectStones)
        {
            if (template.StoneIds.Count == 0)
            {
                add(path + ".stoneIds", "CollectStones needs at least one stone id.");
            }

            foreach (string stoneId in template.StoneIds)
            {
                // Uniform targets: every player must be able to draw the stone from the first level on.
                if (config.FindStone(stoneId) is not { Enabled: true } stone || stone.UnlockLevel > config.Progression.StartingLevel)
                {
                    add(path + ".stoneIds", $"'{stoneId}' must be an enabled stone every player can draw from the starting level.");
                }
            }
        }
        else if (template.StoneIds.Count > 0)
        {
            add(path + ".stoneIds", "only CollectStones uses stone ids.");
        }

        if (template.Kind == QuestKinds.ToppleWithStones)
        {
            if (template.MinStones is not { } minStones || minStones < 1 || minStones > config.Sequence.MaxTechnicalLength)
            {
                add(path + ".minStones", "ToppleWithStones needs minStones between 1 and sequence.maxTechnicalLength.");
            }
        }
        else if (template.MinStones is not null)
        {
            add(path + ".minStones", "only ToppleWithStones uses minStones.");
        }

        if (QuestKinds.NeedBattles.Contains(template.Kind) && config.Battle is null)
        {
            add(path + ".kind", $"{template.Kind} needs the battle section.");
        }
    }

    public const int MaxCollectionPieces = 31;

    public const int MaxTrackTiers = 30;

    public static readonly TimeSpan MaxSeasonLength = TimeSpan.FromDays(62);

    /// <summary>
    /// Semantic rules of one season file (<c>config/seasons/&lt;id&gt;.json</c>): identifiers, a known theme, UTC times, a
    /// collection, a strictly ascending free track, a completion reward and a relic. Rewards are Coins or Gems only.
    /// </summary>
    public static IReadOnlyList<ConfigIssue> ValidateSeasonDefinition(SeasonDefinition season)
    {
        var issues = new List<ConfigIssue>();
        void Add(string path, string message) => issues.Add(new ConfigIssue(path, message));
        var currencies = new HashSet<string>([Currencies.Coins, Currencies.Gems], StringComparer.Ordinal);

        if (!IsId(season.Id))
        {
            Add("id", "must be an identifier such as 'frozen-kingdom-2026-12'.");
        }

        if (string.IsNullOrWhiteSpace(season.DisplayName) || season.DisplayName.Length > 60)
        {
            Add("displayName", "must be 1 to 60 characters.");
        }

        if (!SeasonThemes.All.Contains(season.ThemeId))
        {
            Add("themeId", $"must be one of {string.Join(", ", SeasonThemes.All)}.");
        }

        if (season.StartsAt.Offset != TimeSpan.Zero || season.EndsAt.Offset != TimeSpan.Zero)
        {
            Add("startsAt", "startsAt and endsAt must be UTC times (ending in Z).");
        }

        if (season.EndsAt <= season.StartsAt || season.EndsAt - season.StartsAt > MaxSeasonLength)
        {
            Add("endsAt", F($"must be after startsAt and at most {MaxSeasonLength.TotalDays} days later."));
        }

        if (season.Collection is not { } collection)
        {
            Add("collection", "is required.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(collection.DisplayName) || collection.DisplayName.Length > 60)
            {
                Add("collection.displayName", "must be 1 to 60 characters.");
            }

            if (collection.Pieces.Count is < 1 or > MaxCollectionPieces)
            {
                Add("collection.pieces", F($"needs 1 to {MaxCollectionPieces} pieces."));
            }

            UniqueIds(collection.Pieces.Select(p => p.Id), "collection.pieces", Add);
            if (collection.Pieces.Any(p => string.IsNullOrWhiteSpace(p.DisplayName) || p.DisplayName.Length > 60))
            {
                Add("collection.pieces", "every piece needs a display name of 1 to 60 characters.");
            }

            PositiveAmounts(collection.Rewards, "collection.rewards", currencies, Add, required: true);
        }

        if (season.Track.Count is < 1 or > MaxTrackTiers)
        {
            Add("track", F($"needs 1 to {MaxTrackTiers} tiers."));
        }

        for (int i = 0; i < season.Track.Count; i++)
        {
            string path = F($"track[{i}]");
            RequireRange(season.Track[i].Points, 1, 10_000_000, path + ".points", Add);
            if (i > 0 && season.Track[i].Points <= season.Track[i - 1].Points)
            {
                Add(path + ".points", "must be above the previous tier.");
            }

            PositiveAmounts(season.Track[i].Rewards, path + ".rewards", currencies, Add, required: true);
        }

        if (season.Completion is not { } completion)
        {
            Add("completion", "is required.");
        }
        else
        {
            RequireRange(completion.Points, 1, 10_000_000, "completion.points", Add);
            PositiveAmounts(completion.Rewards, "completion.rewards", currencies, Add, required: true);
        }

        if (season.Relic is not { } relic)
        {
            Add("relic", "is required.");
        }
        else
        {
            if (!IsId(relic.Id))
            {
                Add("relic.id", "must be an identifier.");
            }

            if (string.IsNullOrWhiteSpace(relic.DisplayName) || relic.DisplayName.Length > 60)
            {
                Add("relic.displayName", "must be 1 to 60 characters.");
            }

            if (!RelicKinds.All.Contains(relic.Kind))
            {
                Add("relic.kind", $"must be one of {string.Join(", ", RelicKinds.All)}.");
            }
        }

        if (season.LinkedFrom is { } link && (!IsId(link.SeasonId) || link.SeasonId == season.Id || string.IsNullOrWhiteSpace(link.DisplayName) || link.DisplayName.Length > 60))
        {
            Add("linkedFrom", "needs another season's id and a display name of 1 to 60 characters.");
        }

        return issues;
    }

    /// <summary>Rules across all season files: unique ids, no overlapping times, links only to earlier seasons.</summary>
    public static IReadOnlyList<ConfigIssue> ValidateSeasonCatalog(IReadOnlyList<SeasonDefinition> seasons)
    {
        var issues = new List<ConfigIssue>();
        void Add(string path, string message) => issues.Add(new ConfigIssue(path, message));
        UniqueIds(seasons.Select(s => s.Id), "seasons", Add);
        var ordered = seasons.OrderBy(s => s.StartsAt).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
        for (int i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].StartsAt < ordered[i - 1].EndsAt)
            {
                Add(ordered[i].Id, $"overlaps season '{ordered[i - 1].Id}'.");
            }
        }

        foreach (var season in seasons)
        {
            if (season.LinkedFrom is { } link
                && seasons.FirstOrDefault(s => s.Id == link.SeasonId) is var earlier
                && (earlier is null || earlier.StartsAt >= season.StartsAt))
            {
                Add(season.Id + ".linkedFrom", $"'{link.SeasonId}' must be an installed earlier season.");
            }
        }

        return issues;
    }
}

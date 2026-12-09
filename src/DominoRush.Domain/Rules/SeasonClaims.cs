namespace DominoRush.Domain;

/// <summary>What a season claim changed: the new state, the points and the Coins/Gems it paid, and a relic when granted.</summary>
public sealed record SeasonClaimResult(PlayerState State, long PointsGained, IReadOnlyList<RewardAmount> Rewards, Relic? Relic);

/// <summary>
/// The season claims (continuation spec 7). Each pays exactly once: a claimed item answers AlreadyClaimed, an unfinished
/// one NotReady, and every Coin and Gem goes through <see cref="Economy.Apply"/> with its ledger reason. Callers pass the
/// ticked state, so the progress always belongs to <paramref name="season"/>.
/// </summary>
public static class SeasonClaims
{
    public static GameResult<SeasonClaimResult> Quest(PlayerState state, GameConfig active, SeasonDefinition? season, string questId, string idempotencyKey, DateTimeOffset now)
    {
        if (Unavailable(state, active, season) is { } unavailable)
        {
            return unavailable;
        }

        var quest = state.Season.Quests.FirstOrDefault(q => string.Equals(q.QuestId, questId, StringComparison.Ordinal));
        if (quest is null)
        {
            return new GameError(GameErrorCode.NotFound, "No such quest in the current periods.");
        }

        if (quest.Claimed)
        {
            return new GameError(GameErrorCode.AlreadyClaimed, "This quest was already claimed.");
        }

        if (!SeasonEngine.IsComplete(quest))
        {
            return NotReady($"The quest is at {quest.Progress} of {quest.Target}.");
        }

        var progress = state.Season with
        {
            Points = checked(state.Season.Points + quest.Points),
            PointsReachedAt = now,
            Quests = state.Season.Quests.Select(q => ReferenceEquals(q, quest) ? q with { Claimed = true } : q).ToList(),
        };
        var next = SeasonEngine.AfterPoints(state with { Season = progress }, quest.Points, active, now);
        return Pay(next, active, quest.Rewards, LedgerReasons.QuestReward, quest.QuestId, idempotencyKey, now, quest.Points, null);
    }

    public static GameResult<SeasonClaimResult> Tier(PlayerState state, GameConfig active, SeasonDefinition? season, long tier, string idempotencyKey, DateTimeOffset now)
    {
        if (Unavailable(state, active, season) is { } unavailable)
        {
            return unavailable;
        }

        if (tier < 1 || tier > season!.Track.Count)
        {
            return new GameError(GameErrorCode.ValidationFailed, $"tier must be between 1 and {season!.Track.Count}.");
        }

        int index = (int)tier;
        if (state.Season.ClaimedTiers.Contains(index))
        {
            return new GameError(GameErrorCode.AlreadyClaimed, "This reward tier was already claimed.");
        }

        var definition = season.Track[index - 1];
        if (state.Season.Points < definition.Points)
        {
            return NotReady($"Tier {index} needs {definition.Points} season points.");
        }

        var next = state with { Season = state.Season with { ClaimedTiers = [.. state.Season.ClaimedTiers.Append(index).Order()] } };
        return Pay(next, active, definition.Rewards, LedgerReasons.SeasonReward, $"{season.Id}:tier-{index}", idempotencyKey, now, 0, null);
    }

    public static GameResult<SeasonClaimResult> Collection(PlayerState state, GameConfig active, SeasonDefinition? season, string idempotencyKey, DateTimeOffset now)
    {
        if (Unavailable(state, active, season) is { } unavailable)
        {
            return unavailable;
        }

        if (season!.Collection is not { } collection)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "This season has no login collection.");
        }

        if (state.Season.CollectionClaimed)
        {
            return new GameError(GameErrorCode.AlreadyClaimed, "The collection reward was already claimed.");
        }

        if (state.Season.CollectionDays.Count < collection.Pieces.Count)
        {
            return NotReady($"The collection has {state.Season.CollectionDays.Count} of {collection.Pieces.Count} pieces.");
        }

        var next = state with { Season = state.Season with { CollectionClaimed = true } };
        return Pay(next, active, collection.Rewards, LedgerReasons.LoginCollection, $"{season.Id}:collection", idempotencyKey, now, 0, null);
    }

    public static GameResult<SeasonClaimResult> Completion(PlayerState state, GameConfig active, SeasonDefinition? season, string idempotencyKey, DateTimeOffset now)
    {
        if (Unavailable(state, active, season) is { } unavailable)
        {
            return unavailable;
        }

        if (season!.Completion is not { } completion)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "This season has no completion reward.");
        }

        if (state.Season.CompletionClaimed)
        {
            return new GameError(GameErrorCode.AlreadyClaimed, "The season completion reward was already claimed.");
        }

        if (state.Season.Points < completion.Points)
        {
            return NotReady($"Completing the season needs {completion.Points} season points.");
        }

        Relic? relic = null;
        var relics = state.Relics;
        if (season.Relic is { } definition && !relics.Any(r => r.RelicId == definition.Id && r.SeasonId == season.Id))
        {
            relic = new Relic(definition.Id, season.Id, definition.DisplayName, now) { Kind = definition.Kind };
            relics = [.. relics, relic];
        }

        var next = state with { Season = state.Season with { CompletionClaimed = true }, Relics = relics };
        return Pay(next, active, completion.Rewards, LedgerReasons.SeasonReward, $"{season.Id}:completion", idempotencyKey, now, 0, relic);
    }

    private static GameError? Unavailable(PlayerState state, GameConfig active, SeasonDefinition? season) =>
        active.Seasons is null || season is null || !string.Equals(state.Season.SeasonId, season.Id, StringComparison.Ordinal)
            ? new GameError(GameErrorCode.FeatureUnavailable, "No season is running.")
            : null;

    private static GameError NotReady(string message) => new(GameErrorCode.NotReady, message);

    private static GameResult<SeasonClaimResult> Pay(
        PlayerState state,
        GameConfig active,
        IReadOnlyList<RewardAmount> rewards,
        string reason,
        string source,
        string idempotencyKey,
        DateTimeOffset now,
        long points,
        Relic? relic)
    {
        var changes = rewards.Where(r => r.Amount > 0).Select(r => new CurrencyChange(r.RewardType, r.Amount, reason, source)).ToList();
        var paid = Economy.Apply(state, changes, idempotencyKey, now, active.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
        return paid.IsSuccess
            ? GameResult<SeasonClaimResult>.Ok(new SeasonClaimResult(paid.Value, points, rewards, relic))
            : paid.Error;
    }
}

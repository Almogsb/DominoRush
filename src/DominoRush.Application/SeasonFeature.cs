using System.Globalization;
using DominoRush.Domain;

namespace DominoRush.Application;

// MetaViews.Build calls SeasonViews.Build; the signature is fixed (null hides the feature).

/// <summary>The season screen (continuation spec 6, 7); bootstrap carries it as <c>meta.season</c> without the leaderboard.</summary>
/// <param name="Claimable">Completed quests, reached tiers, a full collection and a reached completion not yet claimed.</param>
public sealed record SeasonView(
    string SeasonId,
    string DisplayName,
    string ThemeId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool EndingSoon,
    long Points,
    IReadOnlyList<SeasonQuestView> Quests,
    DateTimeOffset DailyResetAt,
    DateTimeOffset WeeklyResetAt,
    IReadOnlyList<SeasonTierView> Track,
    SeasonCollectionView? Collection,
    SeasonCompletionView? Completion,
    SeasonRelicView? Relic,
    SeasonLinkView? Linked,
    IReadOnlyList<Relic> Relics,
    int Claimable);

public sealed record SeasonQuestView(
    string QuestId,
    string Kind,
    string Period,
    string Description,
    long Progress,
    long Target,
    long Points,
    IReadOnlyList<RewardAmount> Rewards,
    bool Completed,
    bool Claimed);

public sealed record SeasonTierView(int Tier, long Points, IReadOnlyList<RewardAmount> Rewards, bool Reached, bool Claimed);

/// <param name="CollectedToday">A piece was already earned today (the next one comes with tomorrow's daily gift).</param>
public sealed record SeasonCollectionView(
    string DisplayName,
    IReadOnlyList<SeasonPieceView> Pieces,
    IReadOnlyList<RewardAmount> Rewards,
    int Collected,
    bool CollectedToday,
    bool Complete,
    bool Claimed);

public sealed record SeasonPieceView(string Id, string DisplayName, bool Collected);

public sealed record SeasonCompletionView(long Points, IReadOnlyList<RewardAmount> Rewards, bool Reached, bool Claimed);

public sealed record SeasonRelicView(string RelicId, string DisplayName, string Kind, bool Owned);

/// <param name="Unlocked">The player holds a relic of <paramref name="SeasonId"/>; the unlock is cosmetic only.</param>
public sealed record SeasonLinkView(string SeasonId, string DisplayName, bool Unlocked);

/// <summary>GET /api/v1/season/current: the season view plus the leaderboard.</summary>
public sealed record SeasonCurrentResponse(SeasonView Season, SeasonLeaderboardView Leaderboard);

/// <param name="Entries">The top <paramref name="Size"/> real players of the current season.</param>
/// <param name="You">The requester's own rank among all real players of the season.</param>
/// <param name="Players">Real players with points in the season (the requester always counts).</param>
/// <param name="PracticeRivals">Single-player mode only: labelled practice rivals, never mixed into the real ranks.</param>
public sealed record SeasonLeaderboardView(
    int Size,
    IReadOnlyList<SeasonLeaderboardEntry> Entries,
    SeasonLeaderboardEntry You,
    int Players,
    IReadOnlyList<PracticeRivalStanding> PracticeRivals);

public sealed record SeasonLeaderboardEntry(int Rank, string Name, long Points, bool IsYou);

/// <summary>The answer of a season claim: the new revision, what it paid and the season afterwards.</summary>
/// <param name="Claim">quest, tier, collection or completion.</param>
public sealed record SeasonClaimResponse(
    long Revision,
    string Claim,
    string Id,
    long PointsGained,
    long Points,
    IReadOnlyList<RewardAmount> Rewards,
    Relic? Relic,
    IReadOnlyList<RewardAmount> Wallet);

public static class SeasonViews
{
    public static SeasonView? Build(PlayerState state, GameConfig active, SeasonDefinition? season, DateTimeOffset now)
    {
        if (active.Seasons is not { } rules || season is null || !season.IsRunning(now))
        {
            return null;
        }

        // The caller passes the ticked state; an unticked one from another season shows fresh progress.
        var progress = string.Equals(state.Season.SeasonId, season.Id, StringComparison.Ordinal) ? state.Season : new SeasonProgress { SeasonId = season.Id };
        var quests = progress.Quests
            .Select(q => new SeasonQuestView(q.QuestId, q.Kind, q.Period, q.Description, q.Progress, q.Target, q.Points, q.Rewards, SeasonEngine.IsComplete(q), q.Claimed))
            .ToList();
        var track = season.Track
            .Select((t, i) => new SeasonTierView(i + 1, t.Points, t.Rewards, progress.Points >= t.Points, progress.ClaimedTiers.Contains(i + 1)))
            .ToList();
        SeasonCollectionView? collection = null;
        if (season.Collection is { } definition)
        {
            int collected = Math.Min(progress.CollectionDays.Count, definition.Pieces.Count);
            string today = now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            collection = new SeasonCollectionView(
                definition.DisplayName,
                definition.Pieces.Select((p, i) => new SeasonPieceView(p.Id, p.DisplayName, i < collected)).ToList(),
                definition.Rewards,
                collected,
                progress.CollectionDays.Contains(today, StringComparer.Ordinal),
                collected >= definition.Pieces.Count,
                progress.CollectionClaimed);
        }

        var completion = season.Completion is { } c ? new SeasonCompletionView(c.Points, c.Rewards, progress.Points >= c.Points, progress.CompletionClaimed) : null;
        var relic = season.Relic is { } r ? new SeasonRelicView(r.Id, r.DisplayName, r.Kind, state.Relics.Any(x => x.RelicId == r.Id && x.SeasonId == season.Id)) : null;
        var linked = season.LinkedFrom is { } link ? new SeasonLinkView(link.SeasonId, link.DisplayName, state.Relics.Any(x => x.SeasonId == link.SeasonId)) : null;
        int claimable = quests.Count(q => q.Completed && !q.Claimed)
            + track.Count(t => t.Reached && !t.Claimed)
            + (collection is { Complete: true, Claimed: false } ? 1 : 0)
            + (completion is { Reached: true, Claimed: false } ? 1 : 0);

        var today0 = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        int daysToMonday = ((int)DayOfWeek.Monday - (int)today0.DayOfWeek + 7) % 7;
        return new SeasonView(
            season.Id,
            season.DisplayName,
            season.ThemeId,
            season.StartsAt,
            season.EndsAt,
            SeasonEngine.EndingSoon(season, rules, now),
            progress.Points,
            quests,
            today0.AddDays(1),
            today0.AddDays(daysToMonday == 0 ? 7 : daysToMonday),
            track,
            collection,
            completion,
            relic,
            linked,
            state.Relics.OrderByDescending(x => x.EarnedAt).ToList(),
            claimable);
    }
}

/// <summary>Seasons, quests, the reward track, the login collection, relics and the leaderboard (continuation spec 6, 7).</summary>
public sealed class SeasonFeature(GameContext context)
{
    public const string QuestClaimOperation = "season-quest-claim";
    public const string TrackClaimOperation = "season-track-claim";
    public const string CollectionClaimOperation = "season-collection-claim";
    public const string CompletionClaimOperation = "season-complete-claim";

    public GameContext Context { get; } = context;

    public Task<GameResult<SeasonClaimResponse>> ClaimQuestAsync(string playerId, string idempotencyKey, long expectedRevision, string questId, CancellationToken cancellationToken) =>
        RequestValidation.IsValidEntityId(questId)
            ? ExecuteAsync(playerId, idempotencyKey, expectedRevision, QuestClaimOperation, "quest", questId, input => SeasonClaims.Quest(input.State, input.Active, input.Season, questId, input.IdempotencyKey, input.Now), cancellationToken)
            : Task.FromResult<GameResult<SeasonClaimResponse>>(GameErrors.Validation("questId has an invalid format."));

    public Task<GameResult<SeasonClaimResponse>> ClaimTierAsync(string playerId, string idempotencyKey, long expectedRevision, long tier, CancellationToken cancellationToken) =>
        ExecuteAsync(playerId, idempotencyKey, expectedRevision, TrackClaimOperation, "tier", tier.ToString(CultureInfo.InvariantCulture), input => SeasonClaims.Tier(input.State, input.Active, input.Season, tier, input.IdempotencyKey, input.Now), cancellationToken);

    public Task<GameResult<SeasonClaimResponse>> ClaimCollectionAsync(string playerId, string idempotencyKey, long expectedRevision, CancellationToken cancellationToken) =>
        ExecuteAsync(playerId, idempotencyKey, expectedRevision, CollectionClaimOperation, "collection", null, input => SeasonClaims.Collection(input.State, input.Active, input.Season, input.IdempotencyKey, input.Now), cancellationToken);

    public Task<GameResult<SeasonClaimResponse>> ClaimCompletionAsync(string playerId, string idempotencyKey, long expectedRevision, CancellationToken cancellationToken) =>
        ExecuteAsync(playerId, idempotencyKey, expectedRevision, CompletionClaimOperation, "completion", null, input => SeasonClaims.Completion(input.State, input.Active, input.Season, input.IdempotencyKey, input.Now), cancellationToken);

    /// <summary>
    /// The season view and the leaderboard of the CURRENT season. Other players are read without their locks (a reader
    /// never blocks a commit; an unreadable file is skipped); the requester's own entry comes from its ticked state.
    /// </summary>
    /// <param name="practiceRivals">Single-player mode: add the labelled practice rivals.</param>
    public async Task<GameResult<SeasonCurrentResponse>> CurrentAsync(string playerId, bool practiceRivals, CancellationToken cancellationToken)
    {
        var now = Context.Clock.UtcNow;
        if (Context.Configs.Active.Seasons is null || Context.Seasons.Current(now) is not { } season)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "No season is running.");
        }

        var others = new List<SeasonStanding>();
        foreach (string id in await Context.Repository.ListPlayerIdsAsync(cancellationToken))
        {
            if (string.Equals(id, playerId, StringComparison.Ordinal))
            {
                continue;
            }

            PlayerDocument? document;
            try
            {
                document = await Context.Repository.LoadAsync(id, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // An unreadable player never breaks everybody's leaderboard; its own requests report the problem.
                continue;
            }

            if (document?.State.Season is { } progress && progress.SeasonId == season.Id && progress.Points > 0)
            {
                others.Add(new SeasonStanding(id, progress.Points, progress.PointsReachedAt));
            }
        }

        var result = await MetaRead.ExecuteAsync(Context, playerId, input => Build(input, season, others, playerId, practiceRivals), cancellationToken);
        return !result.IsSuccess ? result.Error
            : result.Value is { } response ? GameResult<SeasonCurrentResponse>.Ok(response)
            : new GameError(GameErrorCode.FeatureUnavailable, "No season is running.");
    }

    /// <summary>The label of another player on the leaderboard: a stable tag, never the internal id.</summary>
    public static string PlayerLabel(string playerId) =>
        string.Create(CultureInfo.InvariantCulture, $"Player {SeasonHash.Of("leaderboard-name", playerId) % 10_000:D4}");

    private static SeasonCurrentResponse? Build(MetaInput input, SeasonDefinition season, List<SeasonStanding> others, string playerId, bool practiceRivals)
    {
        if (input.Active.Seasons is not { } rules || SeasonViews.Build(input.State, input.Active, season, input.Now) is not { } view)
        {
            return null;
        }

        var you = new SeasonStanding(playerId, view.Points, input.State.Season.SeasonId == season.Id ? input.State.Season.PointsReachedAt : null);
        var ranked = SeasonLeaderboard.Rank([.. others, you]);
        SeasonLeaderboardEntry Entry(RankedStanding r)
        {
            bool isYou = r.Standing.PlayerId == playerId;
            return new SeasonLeaderboardEntry(r.Rank, isYou ? "You" : PlayerLabel(r.Standing.PlayerId), r.Standing.Points, isYou);
        }

        IReadOnlyList<PracticeRivalStanding> rivals = practiceRivals && rules.PracticeRivals is { } rivalRules ? SeasonLeaderboard.Rivals(rivalRules, season, input.Now) : [];
        return new SeasonCurrentResponse(
            view,
            new SeasonLeaderboardView(
                rules.LeaderboardSize,
                ranked.Take(rules.LeaderboardSize).Select(Entry).ToList(),
                Entry(ranked.Single(r => r.Standing.PlayerId == playerId)),
                ranked.Count,
                rivals));
    }

    private Task<GameResult<SeasonClaimResponse>> ExecuteAsync(
        string playerId,
        string idempotencyKey,
        long expectedRevision,
        string operation,
        string claim,
        string? id,
        Func<MetaInput, GameResult<SeasonClaimResult>> apply,
        CancellationToken cancellationToken) =>
        MetaMutation.ExecuteAsync(
            Context,
            playerId,
            idempotencyKey,
            expectedRevision,
            operation,
            id is null ? MetaFingerprint.Of(operation, expectedRevision) : MetaFingerprint.Of(operation, expectedRevision, id),
            input =>
            {
                var result = apply(input);
                if (!result.IsSuccess)
                {
                    return result.Error;
                }

                var claimed = result.Value;
                var response = new SeasonClaimResponse(
                    input.NextRevision,
                    claim,
                    id ?? input.Season!.Id,
                    claimed.PointsGained,
                    claimed.State.Season.Points,
                    claimed.Rewards,
                    claimed.Relic,
                    claimed.State.Wallet);
                return GameResult<MetaChange<SeasonClaimResponse>>.Ok(new MetaChange<SeasonClaimResponse>(claimed.State, response));
            },
            cancellationToken);
}

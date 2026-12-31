using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>One level as the world map lists it. Stars come from committed build runs; sequential levels unlock one by one.</summary>
/// <summary>A daily rival target: beat this best score on the level for a crown bounty once per day.</summary>
public sealed record BuildRivalView(
    string Name,
    int Score,
    int Reward,
    bool ClaimedToday,
    bool Practice);

public sealed record BuildLevelSummary(
    string LevelId,
    int LevelVersion,
    int Chapter,
    string DisplayName,
    int StoneBudget,
    IReadOnlyList<BuildStarGoal> Goals,
    IReadOnlyDictionary<string, int> Inventory,
    int Stars,
    bool Unlocked,
    int BestScore,
    BuildRivalView? Rival);

public sealed record BuildWorldSummary(string WorldId, IReadOnlyList<BuildLevelSummary> Levels);

public sealed record BuildChestSummary(string Id, int Stars, int Crowns, bool Opened);

/// <summary>The daily crown chest: whether it is available now and what the next claim pays.</summary>
public sealed record BuildDailyView(bool Available, int NextStreak, int NextReward, bool ClaimedToday);

/// <summary>One stored daily claim, keyed by the client's Idempotency-Key.</summary>
public sealed record BuildDailyClaim(string IdempotencyKey, string Day, int Crowns, int Streak);

public sealed record BuildDailyClaimResponse(int Crowns, int CrownsAwarded, int Streak, string Day);

/// <summary>One ranked best run. <see cref="Name"/> is a server-masked label, never a player id.</summary>
public sealed record BuildLeaderboardEntry(string Name, int Score, int Stars, bool You);

public sealed record BuildLeaderboardView(
    string LevelId,
    IReadOnlyList<BuildLeaderboardEntry> Entries,
    int YourRank,
    int Participants);

/// <summary>One weekly league row: the UTC ISO week's stars, topples and gems. <see cref="Name"/> is masked.</summary>
public sealed record BuildLeagueEntry(string Name, int Stars, int Topples, int Gems, bool You);

/// <summary>The open weekly league for the current UTC ISO week, top ten and your rank.</summary>
public sealed record BuildLeagueView(
    string Week,
    IReadOnlyList<BuildLeagueEntry> Entries,
    int YourRank,
    int Participants);

/// <summary>One board theme in the crown shop as the player sees it: owned and equipped are per player.</summary>
public sealed record BuildShopItemView(
    string Id,
    string Name,
    int Cost,
    bool Owned,
    bool Equipped,
    string SkyTop,
    string SkyBottom,
    string Track);

/// <summary>One weekly goal with this week's progress and whether it was already claimed.</summary>
public sealed record BuildWeeklyGoalView(
    string Id,
    string Title,
    string Kind,
    int Target,
    int Progress,
    int Crowns,
    bool Claimed,
    bool Claimable);

/// <summary>One stored weekly goal claim, keyed by the client's Idempotency-Key.</summary>
public sealed record BuildWeeklyClaim(string IdempotencyKey, string GoalId, string Week, int Crowns);

/// <summary>This week's counters; a new UTC ISO week starts from zero.</summary>
public sealed record BuildWeeklyProgress(string Week, int Stars, int Topples, int Gems);

/// <summary>One season-pass tier as the player sees it: claimed and claimable are per player.</summary>
public sealed record BuildPassTierView(
    int Tier,
    int Stars,
    int Crowns,
    string? ItemId,
    string? ItemName,
    bool Claimed,
    bool Claimable);

/// <summary>The free launch season pass: earned stars, claimed tiers and what is claimable now.</summary>
public sealed record BuildSeasonPassView(
    string Id,
    string Name,
    int Stars,
    IReadOnlyList<BuildPassTierView> Tiers);

/// <summary>One stored season-pass claim, keyed by the client's Idempotency-Key.</summary>
public sealed record BuildPassClaim(string IdempotencyKey, int Tier, int Crowns, string? ItemId);

/// <summary>The opt-in rewarded ad: remaining views today and what one view pays in cosmetic crowns.</summary>
public sealed record BuildAdsView(
    bool Enabled,
    bool Available,
    int Remaining,
    int Crowns,
    int WatchedToday);

/// <summary>One stored rewarded-ad claim, keyed by the client's Idempotency-Key.</summary>
public sealed record BuildAdClaim(string IdempotencyKey, string Day, int Crowns);

/// <summary>The world map: installed worlds in order, with stars, locks, crowns and the star-chest track.</summary>
public sealed record BuildStoneCard(string StoneId, string Role, int Count, bool Owned);

/// <summary>The world map: worlds, stars, locks, crowns, star chests, shop, goals, pass and ads.</summary>
public sealed record BuildWorldView(
    IReadOnlyList<BuildWorldSummary> Worlds,
    int Stars,
    int MaxStars,
    int Crowns,
    IReadOnlyList<BuildChestSummary> Chests,
    IReadOnlyList<BuildStoneCard> Collection,
    bool CollectionComplete,
    bool CollectionRewardClaimed,
    BuildDailyView Daily,
    IReadOnlyList<BuildShopItemView> Shop,
    string? EquippedTheme,
    IReadOnlyList<BuildWeeklyGoalView> Weekly,
    BuildSeasonPassView? Pass,
    BuildAdsView Ads);

public static class BuildViews
{
    /// <summary>
    /// Levels form one ordered ladder across worlds and chapters. The first is always open; every later level
    /// opens when the level before it has at least one star. The server enforces the same rule for intents.
    /// </summary>
    public static IReadOnlyList<BuildLevel> Ordered(IReadOnlyList<BuildLevel> levels) =>
        levels.OrderBy(l => BuildWorlds.OrderOf(l.WorldId))
            .ThenBy(l => l.WorldId, StringComparer.Ordinal)
            .ThenBy(l => l.Chapter)
            .ThenBy(l => l.LevelId, StringComparer.Ordinal)
            .ToList();

    public static bool IsUnlocked(IReadOnlyList<BuildLevel> levels, string levelId, IReadOnlyDictionary<string, int>? stars)
    {
        var ordered = Ordered(levels);
        int index = ordered.ToList().FindIndex(l => string.Equals(l.LevelId, levelId, StringComparison.Ordinal));
        if (index <= 0)
        {
            return index == 0;
        }

        string previous = ordered[index - 1].LevelId;
        return stars is not null && stars.TryGetValue(previous, out int best) && best >= 1;
    }

    public static BuildWorldView World(
        IReadOnlyList<BuildLevel> levels,
        IReadOnlyDictionary<string, int>? stars = null,
        BuildRewardTrack? rewards = null,
        IReadOnlyCollection<string>? openedChests = null,
        int crowns = 0,
        IReadOnlyDictionary<string, int>? collection = null,
        bool collectionRewardClaimed = false,
        BuildDailyView? daily = null,
        IReadOnlyDictionary<string, int>? bestScores = null,
        IReadOnlyDictionary<string, BuildRivalView>? rivals = null,
        IReadOnlyCollection<string>? unlockedShop = null,
        string? equippedTheme = null,
        IReadOnlyList<BuildWeeklyGoalView>? weekly = null,
        BuildSeasonPassView? pass = null,
        BuildAdsView? ads = null)
    {
        var ordered = Ordered(levels);
        var unlocked = new Dictionary<string, bool>(StringComparer.Ordinal);
        string? previous = null;
        foreach (var level in ordered)
        {
            unlocked[level.LevelId] = previous is null
                || (stars is not null && stars.TryGetValue(previous, out int best) && best >= 1);
            previous = level.LevelId;
        }

        var worlds = ordered
            .GroupBy(l => l.WorldId, StringComparer.Ordinal)
            .OrderBy(g => BuildWorlds.OrderOf(g.Key))
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new BuildWorldSummary(
                g.Key,
                g.Select(l => Summary(l, stars, unlocked[l.LevelId], bestScores, rivals)).ToList()))
            .ToList();
        int totalStars = levels.Sum(l => stars is not null && stars.TryGetValue(l.LevelId, out int best) ? Math.Clamp(best, 0, 3) : 0);
        var opened = new HashSet<string>(openedChests ?? [], StringComparer.Ordinal);
        var chests = (rewards?.Chests ?? [])
            .OrderBy(c => c.Stars)
            .Select(c => new BuildChestSummary(c.Id, c.Stars, c.Crowns, opened.Contains(c.Id)))
            .ToList();
        var cards = BuildStones.All
            .Select(s => new BuildStoneCard(
                s.Id,
                s.BuildRole,
                collection is not null && collection.TryGetValue(s.Id, out int count) ? count : 0,
                collection is not null && collection.TryGetValue(s.Id, out int owned) && owned > 0))
            .ToList();
        bool complete = cards.All(c => c.Owned);
        var ownedThemes = new HashSet<string>(unlockedShop ?? [], StringComparer.Ordinal);
        var shop = (rewards?.ShopItems ?? [])
            .Select(item => new BuildShopItemView(
                item.Id,
                item.Name,
                item.Cost,
                ownedThemes.Contains(item.Id),
                string.Equals(equippedTheme, item.Id, StringComparison.Ordinal),
                item.SkyTop,
                item.SkyBottom,
                item.Track))
            .ToList();
        return new BuildWorldView(worlds, totalStars, levels.Count * 3, crowns, chests, cards, complete, collectionRewardClaimed, daily ?? new BuildDailyView(false, 0, 0, false), shop, equippedTheme, weekly ?? [], pass, ads ?? new BuildAdsView(false, false, 0, 0, 0));
    }

    private static BuildLevelSummary Summary(
        BuildLevel level,
        IReadOnlyDictionary<string, int>? stars,
        bool unlocked,
        IReadOnlyDictionary<string, int>? bestScores,
        IReadOnlyDictionary<string, BuildRivalView>? rivals) =>
        new(
            level.LevelId,
            level.LevelVersion,
            level.Chapter,
            level.DisplayName,
            level.StoneBudget,
            level.Goals,
            level.Inventory,
            stars is not null && stars.TryGetValue(level.LevelId, out int best) ? Math.Clamp(best, 0, 3) : 0,
            unlocked,
            bestScores is not null && bestScores.TryGetValue(level.LevelId, out int score) ? score : 0,
            rivals is not null && rivals.TryGetValue(level.LevelId, out var rival) ? rival : null);
}

/// <summary>One committed session mutation, kept so an idempotent retry returns the same answer.</summary>
public sealed record BuildMutationRecord(
    string IdempotencyKey,
    string Fingerprint,
    long Revision,
    IReadOnlyList<BuildPlacement> Snapshot);

/// <summary>A server-owned build: the validated placements, a fixed seed and the run identity.</summary>
public sealed record BuildSessionDocument(
    int SchemaVersion,
    string PlayerId,
    string RunId,
    string LevelId,
    int LevelVersion,
    string Seed,
    long Revision,
    IReadOnlyList<BuildPlacement> Placements,
    IReadOnlyList<BuildMutationRecord> Mutations)
{
    public const int CurrentSchemaVersion = 1;
}

/// <summary>A committed topple: the authoritative result Unity replays. Runs are immutable.</summary>
public sealed record BuildRunDocument(int SchemaVersion, string PlayerId, BuildToppleResult Result)
{
    public const int CurrentSchemaVersion = 1;
}

/// <summary>One committed topple for idempotent retries.</summary>
public sealed record BuildCommitRecord(string IdempotencyKey, string Fingerprint, long Revision, string RunId);

public sealed record BuildRivalClaim(string LevelId, string Day, int Crowns);

/// <summary>One stored shop purchase, keyed by the client's Idempotency-Key, so a retry returns the same answer.</summary>
public sealed record BuildShopClaim(string IdempotencyKey, string ItemId, int Crowns);

/// <summary>Permanent build progress: best stars, crowns, collections, daily claims, rival bounties and the shop.</summary>
public sealed record BuildProgressDocument(
    int SchemaVersion,
    string PlayerId,
    IReadOnlyDictionary<string, int> Stars,
    IReadOnlyDictionary<string, string> LastRuns,
    IReadOnlyList<BuildCommitRecord> Commits,
    int Crowns = 0,
    IReadOnlyList<string>? OpenedChests = null,
    IReadOnlyDictionary<string, int>? Collection = null,
    bool CollectionRewardClaimed = false,
    IReadOnlyDictionary<string, int>? BestScores = null,
    string? LastDailyDay = null,
    int DailyStreak = 0,
    IReadOnlyList<BuildDailyClaim>? DailyClaims = null,
    IReadOnlyList<BuildRivalClaim>? RivalClaims = null,
    IReadOnlyList<string>? UnlockedThemes = null,
    string? EquippedTheme = null,
    IReadOnlyList<BuildShopClaim>? ShopClaims = null,
    BuildWeeklyProgress? Weekly = null,
    IReadOnlyList<BuildWeeklyClaim>? WeeklyClaims = null,
    IReadOnlyList<BuildPassClaim>? PassClaims = null,
    string? AdDay = null,
    int AdCount = 0,
    IReadOnlyList<BuildAdClaim>? AdClaims = null)
{
    public const int CurrentSchemaVersion = 1;

    public static BuildProgressDocument Initial(string playerId) =>
        new(CurrentSchemaVersion, playerId,
            new Dictionary<string, int>(StringComparer.Ordinal),
            new Dictionary<string, string>(StringComparer.Ordinal),
            []);
}

/// <summary>The live build as the client may see it: validated placements, the revision and what is left.</summary>
public sealed record BuildSessionView(
    string RunId,
    string LevelId,
    int LevelVersion,
    string Seed,
    long Revision,
    IReadOnlyList<BuildPlacement> Placements,
    IReadOnlyDictionary<string, int> Remaining,
    bool ReadyToTopple);

public sealed record BuildPlaceCommand(
    string IdempotencyKey,
    long ExpectedRevision,
    string LevelId,
    int Slot,
    string StoneId,
    string Orientation,
    bool Remove);

public sealed record BuildToppleCommand(string IdempotencyKey, long ExpectedRevision, string LevelId);

/// <summary>Buys (or re-equips) one crown-shop board theme. The server owns the price and the deduction.</summary>
public sealed record BuildShopBuyCommand(string IdempotencyKey, long ExpectedRevision, string ItemId);

/// <summary>What a shop purchase changed: the new balance, what was paid, and the item's owned/equipped state.</summary>
public sealed record BuildShopBuyResponse(int Crowns, int CrownsSpent, string ItemId, bool Owned, bool Equipped);

/// <summary>Claims one completed weekly goal for its crown reward.</summary>
public sealed record BuildWeeklyClaimCommand(string IdempotencyKey, long ExpectedRevision, string GoalId);

public sealed record BuildWeeklyClaimResponse(int Crowns, int CrownsAwarded, string GoalId, int Progress, int Target);

/// <summary>Claims one earned free season-pass tier for its crowns and optional board theme.</summary>
public sealed record BuildPassClaimCommand(string IdempotencyKey, long ExpectedRevision, int Tier);

public sealed record BuildPassClaimResponse(int Crowns, int CrownsAwarded, int Tier, string? ItemId, bool Unlocked, int Stars);

/// <summary>Watches one opt-in rewarded ad for cosmetic crowns, bounded by the daily cap.</summary>
public sealed record BuildAdClaimCommand(string IdempotencyKey, long ExpectedRevision, bool OptIn);

public sealed record BuildAdClaimResponse(int Crowns, int CrownsAwarded, int Remaining, int WatchedToday);

public sealed record BuildToppleResponse(
    long Revision,
    BuildToppleResult Result,
    int Stars,
    int BestStars,
    int Crowns,
    int CrownsAwarded,
    IReadOnlyList<BuildChestSummary> ChestsOpened,
    IReadOnlyList<string> NewStones,
    bool CollectionCompleted,
    int CollectionBonusCrowns,
    bool RivalWon,
    int RivalReward,
    string RivalName);

/// <summary>
/// The build/topple use cases (ADR-0043): server-owned placements, one idempotent and revision-checked commit, a
/// hash-verified replay and best stars. The client sends intents only; the server owns the seed and the outcome.
/// </summary>
public sealed class BuildFeature(GameContext context)
{
    public const string PlaceOperation = "build-place";
    public const string ToppleOperation = "build-topple";
    public const string ShopOperation = "build-shop-buy";
    public const string WeeklyClaimOperation = "build-weekly-claim";
    public const string PassClaimOperation = "build-pass-claim";
    public const string AdClaimOperation = "build-ad-claim";
    public const int MaxMutations = 200;
    public const int MaxCommits = 200;

    public async Task<GameResult<BuildWorldView>> WorldAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var progress = await context.BuildStore.LoadProgressAsync(playerId, cancellationToken);
        var all = await context.BuildStore.ListProgressAsync(cancellationToken);
        var rivals = RivalsFor(progress, all, Day(0));
        return GameResult<BuildWorldView>.Ok(
            BuildViews.World(
                context.BuildLevels.All,
                progress.Stars,
                context.BuildRewards,
                progress.OpenedChests,
                progress.Crowns,
                progress.Collection,
                progress.CollectionRewardClaimed,
                DailyView(progress),
                progress.BestScores,
                rivals,
                progress.UnlockedThemes,
                progress.EquippedTheme,
                WeeklyViews(progress),
                PassView(progress),
                AdsView(progress)));
    }

    /// <summary>This week's UTC ISO-week key, e.g. 2026-W51.</summary>
    private string Week(int offset)
    {
        DateTime day = context.Clock.UtcNow.UtcDateTime.Date.AddDays(7 * offset);
        return string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{System.Globalization.ISOWeek.GetYear(day)}-W{System.Globalization.ISOWeek.GetWeekOfYear(day):D2}");
    }

    private static int WeeklyCount(BuildWeeklyProgress? weekly, string week, string kind)
    {
        if (weekly is null || !string.Equals(weekly.Week, week, StringComparison.Ordinal))
        {
            return 0;
        }

        return kind switch
        {
            "stars" => weekly.Stars,
            "topples" => weekly.Topples,
            "gems" => weekly.Gems,
            _ => 0,
        };
    }

    private IReadOnlyList<BuildWeeklyGoalView> WeeklyViews(BuildProgressDocument progress)
    {
        string week = Week(0);
        var claimed = new HashSet<string>(
            (progress.WeeklyClaims ?? [])
                .Where(c => string.Equals(c.Week, week, StringComparison.Ordinal))
                .Select(c => c.GoalId),
            StringComparer.Ordinal);
        return context.BuildRewards.Weekly
            .Select(goal =>
            {
                int count = WeeklyCount(progress.Weekly, week, goal.Kind);
                bool isClaimed = claimed.Contains(goal.Id);
                return new BuildWeeklyGoalView(
                    goal.Id,
                    goal.Title,
                    goal.Kind,
                    goal.Target,
                    Math.Min(count, goal.Target),
                    goal.Crowns,
                    isClaimed,
                    !isClaimed && count >= goal.Target);
            })
            .ToList();
    }

    private BuildSeasonPassView? PassView(BuildProgressDocument progress)
    {
        if (context.BuildRewards.SeasonPass is not { } pass)
        {
            return null;
        }

        int totalStars = progress.Stars.Values.Sum(stars => Math.Clamp(stars, 0, 3));
        var claimed = new HashSet<int>(progress.PassClaims?.Select(c => c.Tier) ?? []);
        var names = context.BuildRewards.ShopItems.ToDictionary(i => i.Id, i => i.Name, StringComparer.Ordinal);
        var tiers = pass.Tiers
            .OrderBy(t => t.Tier)
            .Select(tier => new BuildPassTierView(
                tier.Tier,
                tier.Stars,
                tier.Crowns,
                tier.ItemId,
                tier.ItemId is not null && names.TryGetValue(tier.ItemId, out string? name) ? name : null,
                claimed.Contains(tier.Tier),
                !claimed.Contains(tier.Tier) && totalStars >= tier.Stars))
            .ToList();
        return new BuildSeasonPassView(pass.Id, pass.Name, totalStars, tiers);
    }

    private BuildAdsView AdsView(BuildProgressDocument progress)
    {
        if (context.BuildRewards.Ads is not { } ads)
        {
            return new BuildAdsView(false, false, 0, 0, 0);
        }

        int watched = string.Equals(progress.AdDay, Day(0), StringComparison.Ordinal) ? progress.AdCount : 0;
        return new BuildAdsView(true, watched < ads.DailyCap, Math.Max(0, ads.DailyCap - watched), ads.Crowns, watched);
    }

    /// <summary>Claims the daily crown chest once per UTC day, with a seven-day streak ladder.</summary>
    public async Task<GameResult<BuildDailyClaimResponse>> DailyClaimAsync(string playerId, string idempotencyKey, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(idempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        var rewards = context.BuildRewards.Daily;
        if (rewards.Count == 0)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "This build has no daily chest.");
        }

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var progress = await context.BuildStore.LoadProgressAsync(playerId, cancellationToken);
        if (progress.DailyClaims?.FirstOrDefault(c => string.Equals(c.IdempotencyKey, idempotencyKey, StringComparison.Ordinal)) is { } previous)
        {
            return GameResult<BuildDailyClaimResponse>.Ok(
                new BuildDailyClaimResponse(progress.Crowns, 0, previous.Streak, previous.Day));
        }

        string today = Day(0);
        if (string.Equals(progress.LastDailyDay, today, StringComparison.Ordinal))
        {
            return new GameError(GameErrorCode.AlreadyClaimed, "The daily chest was already claimed today.");
        }

        int streak = string.Equals(progress.LastDailyDay, Day(-1), StringComparison.Ordinal)
            ? Math.Min(progress.DailyStreak + 1, rewards.Count)
            : 1;
        int reward = rewards[Math.Clamp(streak - 1, 0, rewards.Count - 1)];
        var claims = (progress.DailyClaims ?? []).ToList();
        claims.Add(new BuildDailyClaim(idempotencyKey, today, reward, streak));
        if (claims.Count > 30)
        {
            claims.RemoveRange(0, claims.Count - 30);
        }

        await context.BuildStore.SaveProgressAsync(
            playerId,
            progress with
            {
                Crowns = progress.Crowns + reward,
                LastDailyDay = today,
                DailyStreak = streak,
                DailyClaims = claims,
            },
            cancellationToken);

        await AuditCrownsAsync(playerId, "daily", reward, progress.Crowns + reward);
        return GameResult<BuildDailyClaimResponse>.Ok(
            new BuildDailyClaimResponse(progress.Crowns + reward, reward, streak, today));
    }

    /// <summary>
    /// Buys one crown-shop board theme, or re-equips an owned one for free. Buying unlocks and equips in the same
    /// idempotent write; the price comes from the shipped content, never from the client.
    /// </summary>
    public async Task<GameResult<BuildShopBuyResponse>> ShopBuyAsync(string playerId, BuildShopBuyCommand command, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(command.IdempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (command.ExpectedRevision < 0)
        {
            return GameErrors.Validation("expectedRevision must be at least 0.");
        }

        if (!RequestValidation.IsValidEntityId(command.ItemId))
        {
            return GameErrors.Validation("itemId has an invalid format.");
        }

        var item = context.BuildRewards.ShopItems.FirstOrDefault(i => string.Equals(i.Id, command.ItemId, StringComparison.Ordinal));
        if (item is null)
        {
            return new GameError(GameErrorCode.NotFound, "Shop item not found.");
        }

        string fingerprint = MetaFingerprint.Of(ShopOperation, command.ExpectedRevision, command.ItemId);

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var progress = await context.BuildStore.LoadProgressAsync(playerId, cancellationToken);
        var unlocked = new List<string>(progress.UnlockedThemes ?? []);
        if (progress.ShopClaims?.FirstOrDefault(c => string.Equals(c.IdempotencyKey, command.IdempotencyKey, StringComparison.Ordinal)) is { } previous)
        {
            if (!string.Equals(previous.ItemId, command.ItemId, StringComparison.Ordinal))
            {
                return GameErrors.IdempotencyConflict();
            }

            bool owned = unlocked.Contains(command.ItemId, StringComparer.Ordinal);
            bool equipped = string.Equals(progress.EquippedTheme, command.ItemId, StringComparison.Ordinal);
            return GameResult<BuildShopBuyResponse>.Ok(
                new BuildShopBuyResponse(progress.Crowns, 0, command.ItemId, owned, equipped));
        }

        bool alreadyOwned = unlocked.Contains(item.Id, StringComparer.Ordinal);
        int spent = 0;
        if (!alreadyOwned)
        {
            if (progress.Crowns < item.Cost)
            {
                return new GameError(
                    GameErrorCode.NotEnoughCurrency,
                    $"Not enough crowns: {item.Name} costs {item.Cost}.",
                    new Dictionary<string, object?> { ["currency"] = "crowns", ["balance"] = progress.Crowns, ["required"] = item.Cost });
            }

            spent = item.Cost;
            unlocked.Add(item.Id);
        }

        var claims = (progress.ShopClaims ?? []).ToList();
        claims.Add(new BuildShopClaim(command.IdempotencyKey, item.Id, spent));
        if (claims.Count > 50)
        {
            claims.RemoveRange(0, claims.Count - 50);
        }

        int crowns = progress.Crowns - spent;
        await context.BuildStore.SaveProgressAsync(
            playerId,
            progress with
            {
                Crowns = crowns,
                UnlockedThemes = unlocked,
                EquippedTheme = item.Id,
                ShopClaims = claims,
            },
            cancellationToken);

        if (spent > 0)
        {
            await AuditCrownsAsync(playerId, "shop:" + item.Id, -spent, crowns);
        }

        return GameResult<BuildShopBuyResponse>.Ok(
            new BuildShopBuyResponse(crowns, spent, item.Id, true, true));
    }

    /// <summary>
    /// Claims one completed weekly goal for its crown reward. Progress is earned only by committed runs in the current
    /// UTC ISO week; each goal pays once per week and a retry with the same key pays nothing.
    /// </summary>
    public async Task<GameResult<BuildWeeklyClaimResponse>> WeeklyClaimAsync(string playerId, BuildWeeklyClaimCommand command, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(command.IdempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (command.ExpectedRevision < 0)
        {
            return GameErrors.Validation("expectedRevision must be at least 0.");
        }

        if (!RequestValidation.IsValidEntityId(command.GoalId))
        {
            return GameErrors.Validation("goalId has an invalid format.");
        }

        var goal = context.BuildRewards.Weekly.FirstOrDefault(g => string.Equals(g.Id, command.GoalId, StringComparison.Ordinal));
        if (goal is null)
        {
            return new GameError(GameErrorCode.NotFound, "Weekly goal not found.");
        }

        string week = Week(0);
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var progress = await context.BuildStore.LoadProgressAsync(playerId, cancellationToken);
        if (progress.WeeklyClaims?.FirstOrDefault(c => string.Equals(c.IdempotencyKey, command.IdempotencyKey, StringComparison.Ordinal)) is { } previous)
        {
            if (!string.Equals(previous.GoalId, goal.Id, StringComparison.Ordinal))
            {
                return GameErrors.IdempotencyConflict();
            }

            int previousCount = WeeklyCount(progress.Weekly, week, goal.Kind);
            return GameResult<BuildWeeklyClaimResponse>.Ok(
                new BuildWeeklyClaimResponse(progress.Crowns, 0, goal.Id, Math.Min(previousCount, goal.Target), goal.Target));
        }

        var claims = (progress.WeeklyClaims ?? []).ToList();
        if (claims.Any(c => string.Equals(c.GoalId, goal.Id, StringComparison.Ordinal) && string.Equals(c.Week, week, StringComparison.Ordinal)))
        {
            return new GameError(GameErrorCode.AlreadyClaimed, $"Weekly goal '{goal.Title}' was already claimed this week.");
        }

        int count = WeeklyCount(progress.Weekly, week, goal.Kind);
        if (count < goal.Target)
        {
            return new GameError(GameErrorCode.NotReady, $"Weekly goal '{goal.Title}' is at {count} of {goal.Target}.");
        }

        claims.Add(new BuildWeeklyClaim(command.IdempotencyKey, goal.Id, week, goal.Crowns));
        if (claims.Count > 60)
        {
            claims.RemoveRange(0, claims.Count - 60);
        }

        int crowns = progress.Crowns + goal.Crowns;
        await context.BuildStore.SaveProgressAsync(
            playerId,
            progress with { Crowns = crowns, WeeklyClaims = claims },
            cancellationToken);

        await AuditCrownsAsync(playerId, "weekly:" + goal.Id, goal.Crowns, crowns);
        return GameResult<BuildWeeklyClaimResponse>.Ok(
            new BuildWeeklyClaimResponse(crowns, goal.Crowns, goal.Id, Math.Min(count, goal.Target), goal.Target));
    }

    /// <summary>
    /// Claims one earned tier of the free season pass: pays its crowns and unlocks its board theme (if it names one).
    /// <c>Unlocked</c> is true when a theme was granted and is now owned by the player.
    /// </summary>
    public async Task<GameResult<BuildPassClaimResponse>> PassClaimAsync(string playerId, BuildPassClaimCommand command, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(command.IdempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (command.ExpectedRevision < 0)
        {
            return GameErrors.Validation("expectedRevision must be at least 0.");
        }

        if (command.Tier < 1)
        {
            return GameErrors.Validation("tier must be at least 1.");
        }

        if (context.BuildRewards.SeasonPass is not { } pass)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "This build has no season pass.");
        }

        var tier = pass.Tiers.FirstOrDefault(t => t.Tier == command.Tier);
        if (tier is null)
        {
            return new GameError(GameErrorCode.NotFound, "Season pass tier not found.");
        }

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var progress = await context.BuildStore.LoadProgressAsync(playerId, cancellationToken);
        var unlocked = new List<string>(progress.UnlockedThemes ?? []);
        int totalStars = progress.Stars.Values.Sum(stars => Math.Clamp(stars, 0, 3));
        if (progress.PassClaims?.FirstOrDefault(c => string.Equals(c.IdempotencyKey, command.IdempotencyKey, StringComparison.Ordinal)) is { } previous)
        {
            if (previous.Tier != tier.Tier)
            {
                return GameErrors.IdempotencyConflict();
            }

            bool previousUnlocked = previous.ItemId is not null && unlocked.Contains(previous.ItemId, StringComparer.Ordinal);
            return GameResult<BuildPassClaimResponse>.Ok(
                new BuildPassClaimResponse(progress.Crowns, 0, tier.Tier, tier.ItemId, previousUnlocked, totalStars));
        }

        var claims = (progress.PassClaims ?? []).ToList();
        if (claims.Any(c => c.Tier == tier.Tier))
        {
            return new GameError(GameErrorCode.AlreadyClaimed, $"Season pass tier {tier.Tier} was already claimed.");
        }

        if (totalStars < tier.Stars)
        {
            return new GameError(GameErrorCode.NotReady, $"Season pass tier {tier.Tier} needs {tier.Stars} stars; you have {totalStars}.");
        }

        if (tier.ItemId is not null && !unlocked.Contains(tier.ItemId, StringComparer.Ordinal))
        {
            unlocked.Add(tier.ItemId);
        }

        claims.Add(new BuildPassClaim(command.IdempotencyKey, tier.Tier, tier.Crowns, tier.ItemId));
        int crowns = progress.Crowns + tier.Crowns;
        await context.BuildStore.SaveProgressAsync(
            playerId,
            progress with
            {
                Crowns = crowns,
                UnlockedThemes = unlocked,
                PassClaims = claims,
            },
            cancellationToken);

        await AuditCrownsAsync(
            playerId,
            "pass:" + tier.Tier.ToString(System.Globalization.CultureInfo.InvariantCulture),
            tier.Crowns,
            crowns);
        bool nowOwned = tier.ItemId is not null && unlocked.Contains(tier.ItemId, StringComparer.Ordinal);
        return GameResult<BuildPassClaimResponse>.Ok(
            new BuildPassClaimResponse(crowns, tier.Crowns, tier.Tier, tier.ItemId, nowOwned, totalStars));
    }

    /// <summary>
    /// Watches one opt-in rewarded ad for cosmetic crowns. The daily cap comes from the shipped content; the endpoint
    /// is only the server-side cap and idempotent payout (the ad SDK and ATT prompt are external to this server).
    /// </summary>
    public async Task<GameResult<BuildAdClaimResponse>> AdClaimAsync(string playerId, BuildAdClaimCommand command, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(command.IdempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (command.ExpectedRevision < 0)
        {
            return GameErrors.Validation("expectedRevision must be at least 0.");
        }

        if (context.BuildRewards.Ads is not { } ads)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "This build has no rewarded ads.");
        }

        if (!command.OptIn)
        {
            return GameErrors.Validation("Rewarded ads are opt-in; optIn must be true.");
        }

        string today = Day(0);
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var progress = await context.BuildStore.LoadProgressAsync(playerId, cancellationToken);
        if (progress.AdClaims?.FirstOrDefault(c => string.Equals(c.IdempotencyKey, command.IdempotencyKey, StringComparison.Ordinal)) is { } previous)
        {
            int previousWatched = string.Equals(progress.AdDay, today, StringComparison.Ordinal) ? progress.AdCount : 0;
            return GameResult<BuildAdClaimResponse>.Ok(
                new BuildAdClaimResponse(progress.Crowns, 0, Math.Max(0, ads.DailyCap - previousWatched), previousWatched));
        }

        int watched = string.Equals(progress.AdDay, today, StringComparison.Ordinal) ? progress.AdCount : 0;
        if (watched >= ads.DailyCap)
        {
            return new GameError(GameErrorCode.LimitReached, $"The daily rewarded-ad cap ({ads.DailyCap}) is reached; come back tomorrow.");
        }

        var claims = (progress.AdClaims ?? []).ToList();
        claims.Add(new BuildAdClaim(command.IdempotencyKey, today, ads.Crowns));
        if (claims.Count > 60)
        {
            claims.RemoveRange(0, claims.Count - 60);
        }

        int nextWatched = watched + 1;
        int crowns = progress.Crowns + ads.Crowns;
        await context.BuildStore.SaveProgressAsync(
            playerId,
            progress with
            {
                Crowns = crowns,
                AdDay = today,
                AdCount = nextWatched,
                AdClaims = claims,
            },
            cancellationToken);

        await AuditCrownsAsync(playerId, "ad", ads.Crowns, crowns);
        return GameResult<BuildAdClaimResponse>.Ok(
            new BuildAdClaimResponse(crowns, ads.Crowns, Math.Max(0, ads.DailyCap - nextWatched), nextWatched));
    }

    /// <summary>Top best runs for one level, with server-masked names.</summary>
    public async Task<GameResult<BuildLeaderboardView>> LeaderboardAsync(string playerId, string levelId, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidEntityId(levelId))
        {
            return GameErrors.Validation("levelId has an invalid format.");
        }

        var level = context.BuildLevels.Find(levelId);
        if (level is null)
        {
            return new GameError(GameErrorCode.NotFound, "Build level not found.");
        }

        var progresses = await context.BuildStore.ListProgressAsync(cancellationToken);
        var mine = progresses.FirstOrDefault(p => string.Equals(p.PlayerId, playerId, StringComparison.Ordinal))
            ?? BuildProgressDocument.Initial(playerId);
        var ranked = progresses
            .Where(p => !string.Equals(p.PlayerId, playerId, StringComparison.Ordinal))
            .Select(p => new
            {
                Progress = p,
                Score = p.BestScores is not null && p.BestScores.TryGetValue(level.LevelId, out int best) ? best : 0,
                Stars = p.Stars.TryGetValue(level.LevelId, out int stars) ? stars : 0,
            })
            .Where(p => p.Score > 0)
            .Append(new
            {
                Progress = mine,
                Score = mine.BestScores is not null && mine.BestScores.TryGetValue(level.LevelId, out int best) ? best : 0,
                Stars = mine.Stars.TryGetValue(level.LevelId, out int stars) ? stars : 0,
            })
            .OrderByDescending(p => p.Score)
            .ThenByDescending(p => p.Stars)
            .ThenBy(p => p.Progress.PlayerId, StringComparer.Ordinal)
            .ToList();

        int rank = ranked.FindIndex(p => string.Equals(p.Progress.PlayerId, playerId, StringComparison.Ordinal)) + 1;
        var entries = ranked
            .Take(10)
            .Select(p => new BuildLeaderboardEntry(
                string.Equals(p.Progress.PlayerId, playerId, StringComparison.Ordinal) ? "You" : MaskedName(p.Progress.PlayerId),
                p.Score,
                p.Stars,
                string.Equals(p.Progress.PlayerId, playerId, StringComparison.Ordinal)))
            .ToList();

        return GameResult<BuildLeaderboardView>.Ok(new BuildLeaderboardView(level.LevelId, entries, rank, ranked.Count));
    }

    private static string MaskedName(string playerId)
    {
        byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(playerId));
        return "Rival " + Convert.ToHexStringLower(hash)[..6];
    }

    /// <summary>
    /// The open weekly league: every player with a committed run this UTC ISO week, ranked by weekly stars, then
    /// topples and gems. Names are server-masked, you are marked "You" and only the top ten are returned.
    /// </summary>
    public async Task<GameResult<BuildLeagueView>> LeagueAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        string week = Week(0);
        var progresses = await context.BuildStore.ListProgressAsync(cancellationToken);
        var mine = progresses.FirstOrDefault(p => string.Equals(p.PlayerId, playerId, StringComparison.Ordinal))
            ?? BuildProgressDocument.Initial(playerId);
        var ranked = progresses
            .Append(mine)
            .GroupBy(p => p.PlayerId, StringComparer.Ordinal)
            .Select(g => g.First())
            .Where(p => p.Weekly is not null && string.Equals(p.Weekly.Week, week, StringComparison.Ordinal))
            .Select(p => new { Progress = p, Weekly = p.Weekly! })
            .Where(p => p.Weekly.Stars > 0 || p.Weekly.Topples > 0 || p.Weekly.Gems > 0)
            .OrderByDescending(p => p.Weekly.Stars)
            .ThenByDescending(p => p.Weekly.Topples)
            .ThenByDescending(p => p.Weekly.Gems)
            .ThenBy(p => p.Progress.PlayerId, StringComparer.Ordinal)
            .ToList();

        int rank = ranked.FindIndex(p => string.Equals(p.Progress.PlayerId, playerId, StringComparison.Ordinal)) + 1;
        var entries = ranked
            .Take(10)
            .Select(p => new BuildLeagueEntry(
                string.Equals(p.Progress.PlayerId, playerId, StringComparison.Ordinal) ? "You" : MaskedName(p.Progress.PlayerId),
                p.Weekly.Stars,
                p.Weekly.Topples,
                p.Weekly.Gems,
                string.Equals(p.Progress.PlayerId, playerId, StringComparison.Ordinal)))
            .ToList();

        return GameResult<BuildLeagueView>.Ok(new BuildLeagueView(week, entries, rank, ranked.Count));
    }

    private IReadOnlyDictionary<string, BuildRivalView> RivalsFor(
        BuildProgressDocument mine,
        IReadOnlyList<BuildProgressDocument> all,
        string today)
    {
        var rivals = new Dictionary<string, BuildRivalView>(StringComparer.Ordinal);
        foreach (var level in context.BuildLevels.All)
        {
            var rival = RivalFor(level, mine, all, today);
            if (rival is not null)
            {
                rivals[level.LevelId] = rival;
            }
        }

        return rivals;
    }

    /// <summary>
    /// The next rival above your best on the level (or the highest rival when you lead); with no other player a
    /// practice rival at 60 points keeps the daily bounty meaningful. The name is always masked.
    /// </summary>
    private static BuildRivalView? RivalFor(
        BuildLevel level,
        BuildProgressDocument mine,
        IReadOnlyList<BuildProgressDocument> all,
        string today)
    {
        bool claimed = (mine.RivalClaims ?? []).Any(c => string.Equals(c.LevelId, level.LevelId, StringComparison.Ordinal) && string.Equals(c.Day, today, StringComparison.Ordinal));
        int myBest = mine.BestScores is not null && mine.BestScores.TryGetValue(level.LevelId, out int best) ? best : 0;
        var others = all
            .Where(p => !string.Equals(p.PlayerId, mine.PlayerId, StringComparison.Ordinal))
            .Select(p => new
            {
                p.PlayerId,
                Score = p.BestScores is not null && p.BestScores.TryGetValue(level.LevelId, out int score) ? score : 0,
            })
            .Where(p => p.Score > 0)
            .ToList();
        if (others.Count == 0)
        {
            return new BuildRivalView("Practice Rival", 60, 15, claimed, true);
        }

        var next = others
            .Where(p => p.Score > myBest)
            .OrderBy(p => p.Score)
            .ThenBy(p => p.PlayerId, StringComparer.Ordinal)
            .FirstOrDefault();
        var chosen = next ?? others
            .OrderByDescending(p => p.Score)
            .ThenBy(p => p.PlayerId, StringComparer.Ordinal)
            .First();
        return new BuildRivalView(MaskedName(chosen.PlayerId), chosen.Score, 25, claimed, false);
    }

    private BuildDailyView DailyView(BuildProgressDocument progress)
    {
        var rewards = context.BuildRewards.Daily;
        if (rewards.Count == 0)
        {
            return new BuildDailyView(false, 0, 0, false);
        }

        bool claimed = string.Equals(progress.LastDailyDay, Day(0), StringComparison.Ordinal);
        int nextStreak = claimed || string.Equals(progress.LastDailyDay, Day(-1), StringComparison.Ordinal)
            ? Math.Min(progress.DailyStreak + 1, rewards.Count)
            : 1;
        int reward = rewards[Math.Clamp(nextStreak - 1, 0, rewards.Count - 1)];
        return new BuildDailyView(!claimed, nextStreak, reward, claimed);
    }

    private string Day(int offset) =>
        context.Clock.UtcNow.UtcDateTime.AddDays(offset).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The active build for a level, or an empty revision-0 session view without creating one.</summary>
    public async Task<GameResult<BuildSessionView>> SessionAsync(string playerId, string levelId, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidEntityId(levelId))
        {
            return GameErrors.Validation("levelId has an invalid format.");
        }

        var level = context.BuildLevels.Find(levelId);
        if (level is null)
        {
            return new GameError(GameErrorCode.NotFound, "Build level not found.");
        }

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var progress = await context.BuildStore.LoadProgressAsync(playerId, cancellationToken);
        if (!BuildViews.IsUnlocked(context.BuildLevels.All, levelId, progress.Stars))
        {
            return GameErrors.Validation("Level is locked; earn a star on the previous level.");
        }

        var session = await LoadOpenSessionAsync(playerId, progress, cancellationToken);
        if (session is null || !string.Equals(session.LevelId, levelId, StringComparison.Ordinal))
        {
            return GameResult<BuildSessionView>.Ok(
                new BuildSessionView(string.Empty, level.LevelId, level.LevelVersion, string.Empty, 0, [], level.Inventory, false));
        }

        return GameResult<BuildSessionView>.Ok(View(level, session));
    }

    public async Task<GameResult<BuildSessionView>> PlaceAsync(string playerId, BuildPlaceCommand command, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(command.IdempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (command.ExpectedRevision < 0)
        {
            return GameErrors.Validation("expectedRevision must be at least 0.");
        }

        if (!RequestValidation.IsValidEntityId(command.LevelId))
        {
            return GameErrors.Validation("levelId has an invalid format.");
        }

        if (command.Slot < 0)
        {
            return GameErrors.Validation("slot must not be negative.");
        }

        if (!command.Remove)
        {
            if (!BuildStones.IsKnown(command.StoneId))
            {
                return GameErrors.Validation($"Stone '{command.StoneId}' is not one of the ten build stones.");
            }

            if (!BuildPlacement.Orientations.Contains(command.Orientation, StringComparer.Ordinal))
            {
                return GameErrors.Validation($"Orientation '{command.Orientation}' is not forward or branch.");
            }
        }

        var level = context.BuildLevels.Find(command.LevelId);
        if (level is null)
        {
            return new GameError(GameErrorCode.NotFound, "Build level not found.");
        }

        string fingerprint = MetaFingerprint.Of(
            PlaceOperation,
            command.ExpectedRevision,
            command.LevelId,
            command.Slot.ToString(System.Globalization.CultureInfo.InvariantCulture),
            command.StoneId,
            command.Orientation,
            command.Remove ? "remove" : "place");

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var progress = await context.BuildStore.LoadProgressAsync(playerId, cancellationToken);
        if (!BuildViews.IsUnlocked(context.BuildLevels.All, level.LevelId, progress.Stars))
        {
            return GameErrors.Validation("Level is locked; earn a star on the previous level.");
        }

        var session = await LoadOpenSessionAsync(playerId, progress, cancellationToken);
        if (session is not null && !string.Equals(session.LevelId, level.LevelId, StringComparison.Ordinal))
        {
            return GameErrors.Validation($"A build for level '{session.LevelId}' is active; finish it or start a new one.");
        }

        if (session?.Mutations.FirstOrDefault(m => string.Equals(m.IdempotencyKey, command.IdempotencyKey, StringComparison.Ordinal)) is { } existing)
        {
            if (!string.Equals(existing.Fingerprint, fingerprint, StringComparison.Ordinal))
            {
                return GameErrors.IdempotencyConflict();
            }

            return GameResult<BuildSessionView>.Ok(View(level, session with { Revision = existing.Revision, Placements = existing.Snapshot }));
        }

        if (session is null)
        {
            if (command.ExpectedRevision != 0)
            {
                return GameErrors.RevisionConflict(0);
            }

            session = new BuildSessionDocument(
                BuildSessionDocument.CurrentSchemaVersion,
                playerId,
                context.Ids.NewId("build"),
                level.LevelId,
                level.LevelVersion,
                context.Ids.NewId("seed"),
                0,
                [],
                []);
        }
        else if (command.ExpectedRevision != session.Revision)
        {
            return GameErrors.RevisionConflict(session.Revision);
        }

        var placements = session.Placements.Where(p => p.Slot != command.Slot).ToList();
        if (command.Remove)
        {
            if (placements.Count == session.Placements.Count)
            {
                return GameErrors.Validation($"Slot {command.Slot} has no stone to remove.");
            }
        }
        else
        {
            placements.Add(new BuildPlacement(command.Slot, command.StoneId, command.Orientation));
        }

        placements.Sort((left, right) => left.Slot.CompareTo(right.Slot));
        if (placements.Count > level.StoneBudget)
        {
            return GameErrors.Validation($"The run would hold {placements.Count} stones but the budget is {level.StoneBudget}.");
        }

        if (placements.Count > 0)
        {
            var validation = BuildSolver.ValidateRun(level, placements);
            if (!validation.IsValid)
            {
                return GameErrors.Validation(string.Join("; ", validation.Errors.Select(e => $"{e.Code}: {e.Message}")));
            }
        }

        long revision = session.Revision + 1;
        var mutations = session.Mutations.ToList();
        mutations.Add(new BuildMutationRecord(command.IdempotencyKey, fingerprint, revision, placements));
        if (mutations.Count > MaxMutations)
        {
            mutations.RemoveRange(0, mutations.Count - MaxMutations);
        }

        var updated = session with { Revision = revision, Placements = placements, Mutations = mutations };
        await context.BuildStore.SaveSessionAsync(playerId, updated, cancellationToken);
        return GameResult<BuildSessionView>.Ok(View(level, updated));
    }

    public async Task<GameResult<BuildToppleResponse>> ToppleAsync(string playerId, BuildToppleCommand command, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(command.IdempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (!RequestValidation.IsValidEntityId(command.LevelId))
        {
            return GameErrors.Validation("levelId has an invalid format.");
        }

        var level = context.BuildLevels.Find(command.LevelId);
        if (level is null)
        {
            return new GameError(GameErrorCode.NotFound, "Build level not found.");
        }

        string fingerprint = MetaFingerprint.Of(
            ToppleOperation,
            command.ExpectedRevision,
            command.LevelId);

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var progress = await context.BuildStore.LoadProgressAsync(playerId, cancellationToken);
        var all = await context.BuildStore.ListProgressAsync(cancellationToken);
        if (progress.Commits.FirstOrDefault(c => string.Equals(c.IdempotencyKey, command.IdempotencyKey, StringComparison.Ordinal)) is { } committed)
        {
            if (!string.Equals(committed.Fingerprint, fingerprint, StringComparison.Ordinal))
            {
                return GameErrors.IdempotencyConflict();
            }

            var previous = await context.BuildStore.LoadRunAsync(playerId, committed.RunId, cancellationToken);
            if (previous is null)
            {
                return GameErrors.RunNotFound();
            }

            int remembered = progress.Stars.TryGetValue(level.LevelId, out int best) ? best : 0;
            return GameResult<BuildToppleResponse>.Ok(
                new BuildToppleResponse(committed.Revision, previous.Result, previous.Result.Stars, Math.Max(best, remembered), progress.Crowns, 0, [], [], false, 0, false, 0, string.Empty));
        }

        if (!BuildViews.IsUnlocked(context.BuildLevels.All, level.LevelId, progress.Stars))
        {
            return GameErrors.Validation("Level is locked; earn a star on the previous level.");
        }

        var session = await LoadOpenSessionAsync(playerId, progress, cancellationToken);
        if (session is null)
        {
            return GameErrors.Validation("There is no active build to topple. Place a stone first.");
        }

        if (!string.Equals(session.LevelId, level.LevelId, StringComparison.Ordinal))
        {
            return GameErrors.Validation($"The active build is for level '{session.LevelId}'.");
        }

        if (command.ExpectedRevision != session.Revision)
        {
            return GameErrors.RevisionConflict(session.Revision);
        }

        var result = BuildSolver.Resolve(level, session.Placements, session.Seed, session.RunId);
        if (string.Equals(result.Status, BuildToppleResult.RejectedStatus, StringComparison.Ordinal))
        {
            return GameErrors.Validation(string.Join("; ", result.Validation.Errors.Select(e => $"{e.Code}: {e.Message}")));
        }

        int stars = Math.Max(progress.Stars.TryGetValue(level.LevelId, out int currentBest) ? currentBest : 0, result.Stars);
        var starsByLevel = new Dictionary<string, int>(progress.Stars, StringComparer.Ordinal) { [level.LevelId] = stars };
        var lastRuns = new Dictionary<string, string>(progress.LastRuns, StringComparer.Ordinal) { [level.LevelId] = result.RunId };
        var bestScores = new Dictionary<string, int>(progress.BestScores ?? new Dictionary<string, int>(StringComparer.Ordinal), StringComparer.Ordinal);
        bestScores.TryGetValue(level.LevelId, out int previousBest);
        bestScores[level.LevelId] = Math.Max(previousBest, result.Score);
        var commits = progress.Commits.ToList();
        commits.Add(new BuildCommitRecord(command.IdempotencyKey, fingerprint, session.Revision + 1, result.RunId));
        if (commits.Count > MaxCommits)
        {
            commits.RemoveRange(0, commits.Count - MaxCommits);
        }

        var opened = new HashSet<string>(progress.OpenedChests ?? [], StringComparer.Ordinal);
        int totalStars = starsByLevel.Values.Sum();
        int crownsAwarded = 0;
        var chestsOpened = new List<BuildChestSummary>();
        foreach (var chest in context.BuildRewards.Chests.OrderBy(c => c.Stars))
        {
            if (opened.Contains(chest.Id) || totalStars < chest.Stars)
            {
                continue;
            }

            opened.Add(chest.Id);
            crownsAwarded += chest.Crowns;
            chestsOpened.Add(new BuildChestSummary(chest.Id, chest.Stars, chest.Crowns, true));
        }

        var collection = new Dictionary<string, int>(progress.Collection ?? new Dictionary<string, int>(StringComparer.Ordinal), StringComparer.Ordinal);
        var newStones = new List<string>();
        if (result.AllToppled)
        {
            foreach (var stoneId in result.Placements.Select(p => p.StoneId).Distinct(StringComparer.Ordinal))
            {
                collection.TryGetValue(stoneId, out int copies);
                if (copies == 0)
                {
                    newStones.Add(stoneId);
                }

                collection[stoneId] = copies + 1;
            }
        }

        bool collectionComplete = BuildStones.All.All(s => collection.TryGetValue(s.Id, out int copies) && copies > 0);
        bool justCompleted = collectionComplete && !progress.CollectionRewardClaimed;
        int collectionBonus = justCompleted ? 100 : 0;
        bool collectionRewardClaimed = progress.CollectionRewardClaimed || justCompleted;

        var rival = RivalFor(level, progress, all, Day(0));
        var rivalClaims = (progress.RivalClaims ?? []).ToList();
        bool rivalWon = false;
        int rivalReward = 0;
        string rivalName = rival?.Name ?? string.Empty;
        if (rival is not null && !rival.ClaimedToday && result.Score >= rival.Score)
        {
            rivalWon = true;
            rivalReward = rival.Reward;
            rivalClaims.Add(new BuildRivalClaim(level.LevelId, Day(0), rival.Reward));
        }

        int crowns = progress.Crowns + crownsAwarded + collectionBonus + rivalReward;

        // Weekly goal counters (R2-03): stars and gems earned and builds toppled in the current UTC ISO week.
        string week = Week(0);
        var weekly = progress.Weekly is not null && string.Equals(progress.Weekly.Week, week, StringComparison.Ordinal)
            ? progress.Weekly
            : new BuildWeeklyProgress(week, 0, 0, 0);
        weekly = weekly with
        {
            Stars = weekly.Stars + result.Stars,
            Topples = weekly.Topples + (result.AllToppled ? 1 : 0),
            Gems = weekly.Gems + result.Gems,
        };

        await context.BuildStore.CommitAsync(
            playerId,
            new BuildRunDocument(BuildRunDocument.CurrentSchemaVersion, playerId, result),
            progress with
            {
                Stars = starsByLevel,
                LastRuns = lastRuns,
                Commits = commits,
                Crowns = crowns,
                OpenedChests = opened.ToList(),
                Collection = collection,
                CollectionRewardClaimed = collectionRewardClaimed,
                BestScores = bestScores,
                RivalClaims = rivalClaims,
                Weekly = weekly,
            },
            cancellationToken);

        // Committed runs only (never an idempotent retry): toppled runs and stalled ones, the stuck-run counter.
        context.Diagnostics.RecordRun(level.LevelId, result.AllToppled);

        // The build ledger is an audit aid, never a gate: a disk problem is reported by its verifier, not by failing
        // a commit the player already earned.
        try
        {
            await context.BuildAudit.AppendAsync(playerId, result, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
        }

        // The crown ledger records the same payout in the order the balance moved, so a later verification can
        // reconcile the balance with every source (anti-cheat and economy review).
        int ledgerBalance = progress.Crowns;
        if (crownsAwarded > 0)
        {
            ledgerBalance += crownsAwarded;
            await AuditCrownsAsync(playerId, "topple:chests", crownsAwarded, ledgerBalance);
        }

        if (collectionBonus > 0)
        {
            ledgerBalance += collectionBonus;
            await AuditCrownsAsync(playerId, "topple:collection", collectionBonus, ledgerBalance);
        }

        if (rivalReward > 0)
        {
            ledgerBalance += rivalReward;
            await AuditCrownsAsync(playerId, "topple:rival", rivalReward, ledgerBalance);
        }

        return GameResult<BuildToppleResponse>.Ok(
            new BuildToppleResponse(session.Revision + 1, result, result.Stars, stars, crowns, crownsAwarded, chestsOpened, newStones, justCompleted, collectionBonus, rivalWon, rivalReward, rivalName));
    }

    /// <summary>
    /// The active build. A session whose run is already committed (the process stopped before the session file was
    /// deleted) is finished, so it can neither pay again nor block the next build.
    /// </summary>
    private async Task<BuildSessionDocument?> LoadOpenSessionAsync(string playerId, BuildProgressDocument progress, CancellationToken cancellationToken)
    {
        var session = await context.BuildStore.LoadSessionAsync(playerId, cancellationToken);
        return session is not null && progress.Commits.Any(c => string.Equals(c.RunId, session.RunId, StringComparison.Ordinal)) ? null : session;
    }

    private async Task AuditCrownsAsync(string playerId, string reason, int amount, int balance)
    {
        if (amount == 0)
        {
            return;
        }

        // The crown ledger is an audit aid, never a gate: a disk problem is reported by its verifier, not by failing
        // a payout the player already earned.
        // Not the request token: the payout is saved, so a client that disconnects must not lose its line.
        try
        {
            await context.BuildEconomyAudit.AppendAsync(playerId, reason, amount, balance, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
        }
    }

    /// <summary>
    /// Serves a committed run from the player's own history. The run is re-resolved and both the event list and the
    /// hash are compared, so a tampered file is refused instead of replayed.
    /// </summary>
    public async Task<GameResult<BuildToppleResult>> ReplayAsync(string playerId, string runId, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidEntityId(runId))
        {
            return GameErrors.Validation("runId has an invalid format.");
        }

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.BuildStore.LoadRunAsync(playerId, runId, cancellationToken);
        if (document is null)
        {
            return GameErrors.RunNotFound();
        }

        var level = context.BuildLevels.Find(document.Result.LevelId)
            ?? throw new InvalidOperationException($"Committed build run {runId} names an uninstalled level.");
        var replayed = BuildSolver.Resolve(level, document.Result.Placements, document.Result.Seed, document.Result.RunId);
        if (!SameOutcome(document.Result, replayed))
        {
            throw new InvalidOperationException($"Build run {runId} failed its replay integrity check.");
        }

        return GameResult<BuildToppleResult>.Ok(document.Result);
    }

    private static BuildSessionView View(BuildLevel level, BuildSessionDocument session)
    {
        var remaining = new Dictionary<string, int>(level.Inventory, StringComparer.Ordinal);
        foreach (var placement in session.Placements)
        {
            remaining.TryGetValue(placement.StoneId, out int left);
            remaining[placement.StoneId] = Math.Max(0, left - 1);
        }

        return new BuildSessionView(
            session.RunId,
            session.LevelId,
            session.LevelVersion,
            session.Seed,
            session.Revision,
            session.Placements,
            remaining,
            session.Placements.Count > 0);
    }

    private static bool SameOutcome(BuildToppleResult expected, BuildToppleResult actual) =>
        string.Equals(expected.Status, actual.Status, StringComparison.Ordinal)
        && expected.Score == actual.Score
        && expected.Stars == actual.Stars
        && expected.Gems == actual.Gems
        && expected.AllToppled == actual.AllToppled
        && string.Equals(expected.Hash, actual.Hash, StringComparison.Ordinal)
        && expected.Events.Count == actual.Events.Count
        && expected.Stalls.Count == actual.Stalls.Count
        && expected.Events.SequenceEqual(actual.Events)
        && expected.Stalls.SequenceEqual(actual.Stalls);
}

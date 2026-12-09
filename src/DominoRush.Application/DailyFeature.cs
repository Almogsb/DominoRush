using DominoRush.Domain;

namespace DominoRush.Application;

// Owned by the daily gift and notifications track. MetaViews.Build calls DailyViews.Build and NotificationViews.Build;
// keep those signatures (null hides the feature).

/// <summary>The daily gift screen: the 7-day cycle, today's place in it, the streak and its grace.</summary>
/// <param name="Today">Today's server day (yyyy-MM-dd).</param>
/// <param name="TodayDay">The cycle day a claim today gives, or the day claimed today.</param>
/// <param name="StreakContinues">A claim now continues the streak (false for the first claim and after a reset).</param>
/// <param name="StreakBroken">The previous streak ended: too many days were missed, the next claim starts at day 1.</param>
/// <param name="MissedDays">Days without a claim since the last claim (grace days a claim now spends when the streak continues).</param>
/// <param name="NextClaimAt">Now when claimable, otherwise the start of the next server day.</param>
/// <param name="StreakExpiresAt">From this moment a claim no longer continues the streak; null without a streak.</param>
public sealed record DailyView(
    IReadOnlyList<DailyDayView> Days,
    string Today,
    int TodayDay,
    bool CanClaim,
    bool ClaimedToday,
    long Streak,
    int StreakDay,
    bool StreakContinues,
    bool StreakBroken,
    int MissedDays,
    int StreakGraceDays,
    int GraceUsed,
    long TotalClaims,
    int ResetHour,
    DateTimeOffset NextClaimAt,
    DateTimeOffset? StreakExpiresAt);

/// <param name="Status">Claimed, Today or Upcoming in the current cycle.</param>
/// <param name="Rewards">Everything the day gives (the chest included), one amount per currency.</param>
/// <param name="Turns">Turns offered; a claim gives at most the free room in the turn wallet.</param>
public sealed record DailyDayView(int Day, IReadOnlyList<RewardAmount> Rewards, int Turns, string? ChestName, string Status);

public static class DailyDayStatus
{
    public const string Claimed = "Claimed";
    public const string Today = "Today";
    public const string Upcoming = "Upcoming";
}

/// <summary>The answer of a daily claim: what it granted and the streak after it.</summary>
/// <param name="TurnsOffered">The turns of the day; <paramref name="TurnsGranted"/> is what fit below the capacity.</param>
/// <param name="StreakReset">The claim started a new streak at day 1 after a missed streak.</param>
/// <param name="GraceDaysUsed">Missed days this claim forgave to keep the streak.</param>
public sealed record DailyClaimResponse(
    long Revision,
    int Day,
    long Streak,
    bool StreakReset,
    int GraceDaysUsed,
    IReadOnlyList<RewardAmount> Granted,
    int TurnsGranted,
    int TurnsOffered,
    string? ChestName,
    IReadOnlyList<RewardAmount> Wallet,
    TurnWalletView TurnWallet,
    DateTimeOffset NextClaimAt);

/// <summary>The inbox: newest first, the unread count and the client's break reminder settings.</summary>
public sealed record NotificationsView(IReadOnlyList<NotificationView> Items, int Unread, int BreakReminderMinutes, int BreakResetMinutes);

/// <param name="Silent">Queued during quiet hours: the client lists it but never announces it.</param>
public sealed record NotificationView(string Id, string Type, string Title, string Body, DateTimeOffset CreatedAt, bool Read, bool Silent);

public sealed record NotificationsReadResponse(long Revision, int Marked, int Unread);

public static class DailyViews
{
    public static DailyView? Build(PlayerState state, GameConfig active, DateTimeOffset now)
    {
        if (active.Daily is not { Days.Count: > 0 } rules)
        {
            return null;
        }

        var daily = state.Daily;
        var status = DailyGift.Status(daily, rules, now);
        bool broken = daily.LastClaimDate is not null && !status.ClaimedToday && !status.StreakContinues;
        var days = rules.Days.Select(d => new DailyDayView(d.Day, d.TotalRewards(), d.TotalTurns(), d.Chest?.DisplayName, StatusOf(d.Day, status))).ToList();
        return new DailyView(
            days,
            DailyCalendar.Format(status.Today),
            status.Day,
            status.CanClaim,
            status.ClaimedToday,
            broken ? 0 : daily.Streak,
            daily.StreakDay,
            status.StreakContinues,
            broken,
            status.MissedDays,
            rules.StreakGraceDays,
            broken ? 0 : daily.GraceUsed,
            daily.TotalClaims,
            rules.ResetHour,
            status.NextClaimAt,
            status.StreakExpiresAt);
    }

    /// <summary>Days before today's day in this cycle are claimed; a claimed today is claimed too.</summary>
    private static string StatusOf(int day, DailyStatus status) =>
        day < status.Day || (day == status.Day && status.ClaimedToday)
            ? DailyDayStatus.Claimed
            : day == status.Day ? DailyDayStatus.Today : DailyDayStatus.Upcoming;
}

public static class NotificationViews
{
    public static NotificationsView? Build(PlayerState state, GameConfig active, DateTimeOffset now)
    {
        if (active.Notifications is not { } rules)
        {
            return null;
        }

        var items = state.Notifications.Items
            .Reverse()
            .Select(i => new NotificationView(i.NotificationId, i.Type, i.Title, i.Body, i.CreatedAt, i.Read, i.Silent))
            .ToList();
        return new NotificationsView(items, items.Count(i => !i.Read), rules.BreakReminderMinutes, rules.BreakResetMinutes);
    }
}

/// <summary>Daily gift, login streak and notification intents (continuation spec 6, 10).</summary>
public sealed class DailyFeature(GameContext context)
{
    public const string ClaimOperation = "daily-claim";

    public const string ReadOperation = "notifications-read";

    public GameContext Context { get; } = context;

    public Task<GameResult<DailyClaimResponse>> ClaimAsync(string playerId, string idempotencyKey, long expectedRevision, CancellationToken cancellationToken) =>
        MetaMutation.ExecuteAsync(
            Context,
            playerId,
            idempotencyKey,
            expectedRevision,
            ClaimOperation,
            MetaFingerprint.Of(ClaimOperation, expectedRevision),
            Claim,
            cancellationToken);

    /// <param name="notificationId">The message to mark; null marks every message.</param>
    public Task<GameResult<NotificationsReadResponse>> ReadNotificationsAsync(string playerId, string idempotencyKey, long expectedRevision, string? notificationId, CancellationToken cancellationToken) =>
        MetaMutation.ExecuteAsync(
            Context,
            playerId,
            idempotencyKey,
            expectedRevision,
            ReadOperation,
            MetaFingerprint.Of(ReadOperation, expectedRevision, notificationId is null ? "all" : "id:" + notificationId),
            input => Read(input, notificationId),
            cancellationToken);

    public Task<GameResult<DailyView>> GetDailyAsync(string playerId, CancellationToken cancellationToken) =>
        Unavailable<DailyView>(Context.Configs.Active.Daily is null, "The daily gift")
        ?? MetaRead.ExecuteAsync(Context, playerId, input => DailyViews.Build(input.State, input.Active, input.Now)!, cancellationToken);

    public Task<GameResult<NotificationsView>> GetNotificationsAsync(string playerId, CancellationToken cancellationToken) =>
        Unavailable<NotificationsView>(Context.Configs.Active.Notifications is null, "Notifications")
        ?? MetaRead.ExecuteAsync(Context, playerId, input => NotificationViews.Build(input.State, input.Active, input.Now)!, cancellationToken);

    /// <summary>
    /// One claim per server day: Coins and Gems through the ledger (DailyGift), turns only into free room after settling
    /// regeneration, the streak advanced (or restarted), the gift's reminders marked read, then the season hook.
    /// </summary>
    public static GameResult<MetaChange<DailyClaimResponse>> Claim(MetaInput input)
    {
        if (input.Active.Daily is not { Days.Count: > 0 } rules)
        {
            return FeatureUnavailable("The daily gift");
        }

        var state = input.State;
        var status = DailyGift.Status(state.Daily, rules, input.Now);
        if (status.ClaimedToday)
        {
            return new GameError(GameErrorCode.AlreadyClaimed, "Today's gift was already claimed.", new Dictionary<string, object?>
            {
                ["nextClaimAt"] = status.NextClaimAt,
            });
        }

        var day = rules.Days[status.Day - 1];
        var granted = day.TotalRewards();
        string source = $"daily-{DailyCalendar.Format(status.Today)}-day{status.Day}";
        if (granted.Count > 0)
        {
            var changes = granted.Select(r => new CurrencyChange(r.RewardType, r.Amount, LedgerReasons.DailyGift, source)).ToList();
            var paid = Economy.Apply(state, changes, input.IdempotencyKey, input.Now, input.Active.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
            if (!paid.IsSuccess)
            {
                return paid.Error;
            }

            state = paid.Value;
        }

        // Regeneration is settled before the turns are added, like a Gem pack; the gift never fills above capacity.
        int offered = day.TotalTurns();
        int turns = 0;
        if (offered > 0)
        {
            var wallet = TurnMath.Regenerate(state.TurnWallet, input.Now);
            turns = Math.Min(offered, Math.Max(0, wallet.Capacity - wallet.Current));
            state = state with { TurnWallet = wallet with { Current = wallet.Current + turns } };
        }

        state = state with { Daily = DailyGift.Claimed(state.Daily, status) };
        state = NotificationQueue.MarkTypesRead(state, NotificationTypes.DailyGiftAvailable, NotificationTypes.StreakAtRisk);
        state = MetaEvents.AfterDailyClaim(state, input.Active, input.Season, input.Now);

        var after = DailyGift.Status(state.Daily, rules, input.Now);
        var response = new DailyClaimResponse(
            input.NextRevision,
            status.Day,
            state.Daily.Streak,
            StreakReset: input.State.Daily.LastClaimDate is not null && !status.StreakContinues,
            GraceDaysUsed: status.UsesGrace ? status.MissedDays : 0,
            granted,
            turns,
            offered,
            day.Chest?.DisplayName,
            state.Wallet,
            ViewMapper.ToView(TurnMath.Regenerate(state.TurnWallet, input.Now)),
            after.NextClaimAt);
        return GameResult<MetaChange<DailyClaimResponse>>.Ok(new MetaChange<DailyClaimResponse>(state, response));
    }

    public static GameResult<MetaChange<NotificationsReadResponse>> Read(MetaInput input, string? notificationId)
    {
        if (input.Active.Notifications is null)
        {
            return FeatureUnavailable("Notifications");
        }

        if (NotificationQueue.MarkRead(input.State, notificationId) is not { } marked)
        {
            return new GameError(GameErrorCode.NotFound, "Unknown notification.");
        }

        var response = new NotificationsReadResponse(input.NextRevision, marked.Marked, marked.State.Notifications.Items.Count(i => !i.Read));
        return GameResult<MetaChange<NotificationsReadResponse>>.Ok(new MetaChange<NotificationsReadResponse>(marked.State, response));
    }

    private static GameError FeatureUnavailable(string feature) =>
        new(GameErrorCode.FeatureUnavailable, $"{feature} is not part of the active configuration.");

    private static Task<GameResult<T>>? Unavailable<T>(bool off, string feature) =>
        off ? Task.FromResult(GameResult<T>.Fail(FeatureUnavailable(feature))) : null;
}

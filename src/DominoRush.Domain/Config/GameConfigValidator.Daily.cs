namespace DominoRush.Domain;

/// <summary>Validation of the daily gift and notification sections (continuation spec 6, 10).</summary>
public static partial class GameConfigValidator
{
    public const int DailyCycleDays = 7;

    public const int MaxDailyTurns = 10_000;

    public const int MaxStreakGraceDays = 6;

    static partial void ValidateDaily(GameConfig config, HashSet<string> rewardTypes, Action<string, string> add)
    {
        if (config.Daily is not { } daily)
        {
            return;
        }

        if (daily.ResetHour is < 0 or > 23)
        {
            add("daily.resetHour", "must be between 0 and 23.");
        }

        if (daily.StreakGraceDays is < 0 or > MaxStreakGraceDays)
        {
            add("daily.streakGraceDays", F($"must be between 0 and {MaxStreakGraceDays}."));
        }

        if (daily.Days.Count != DailyCycleDays)
        {
            add("daily.days", F($"must list exactly {DailyCycleDays} days."));
        }

        for (int i = 0; i < daily.Days.Count; i++)
        {
            var day = daily.Days[i];
            string path = F($"daily.days[{i}]");
            if (day.Day != i + 1)
            {
                add(path + ".day", F($"must be {i + 1} (days are listed in order)."));
            }

            ValidateDailyBundle(day.Rewards, day.Turns, path, rewardTypes, add);
            if (day.Chest is { } chest)
            {
                if (string.IsNullOrWhiteSpace(chest.DisplayName))
                {
                    add(path + ".chest.displayName", "must not be empty.");
                }

                ValidateDailyBundle(chest.Rewards, chest.Turns, path + ".chest", rewardTypes, add);
            }

            if (day.TotalRewards().Count == 0 && day.TotalTurns() == 0)
            {
                add(path, "must give Coins, Gems or turns.");
            }
        }
    }

    static partial void ValidateNotifications(GameConfig config, Action<string, string> add)
    {
        if (config.Notifications is not { } rules)
        {
            return;
        }

        if (rules.MaxItems is < 1 or > 200)
        {
            add("notifications.maxItems", "must be between 1 and 200.");
        }

        if (rules.MaxPerDay is < 0 or > 1_000)
        {
            add("notifications.maxPerDay", "must be between 0 and 1000.");
        }

        if (rules.DefaultMaxPerType is < 0 or > 1_000)
        {
            add("notifications.defaultMaxPerType", "must be between 0 and 1000.");
        }

        UniqueIds(rules.PerType.Select(c => c.Type), "notifications.perType", add);
        for (int i = 0; i < rules.PerType.Count; i++)
        {
            if (rules.PerType[i].MaxPerDay is < 0 or > 1_000)
            {
                add(F($"notifications.perType[{i}].maxPerDay"), "must be between 0 and 1000.");
            }
        }

        if (rules.QuietHours is { } quiet && (quiet.StartHour is < 0 or > 23 || quiet.EndHour is < 0 or > 23))
        {
            add("notifications.quietHours", "hours must be between 0 and 23.");
        }

        if (rules.StreakAtRiskHour is < 0 or > 23)
        {
            add("notifications.streakAtRiskHour", "must be between 0 and 23.");
        }

        if (rules.BreakReminderMinutes is < 1 or > 1_440)
        {
            add("notifications.breakReminderMinutes", "must be between 1 and 1440.");
        }

        if (rules.BreakResetMinutes is < 1 or > 1_440)
        {
            add("notifications.breakResetMinutes", "must be between 1 and 1440.");
        }
    }

    /// <summary>Daily gifts are ledgered as DailyGift, which may credit only Coins and Gems.</summary>
    private static void ValidateDailyBundle(IReadOnlyList<RewardAmount> rewards, int turns, string path, HashSet<string> rewardTypes, Action<string, string> add)
    {
        for (int i = 0; i < rewards.Count; i++)
        {
            var reward = rewards[i];
            string at = F($"{path}.rewards[{i}]");
            if (!rewardTypes.Contains(reward.RewardType) || !Economy.IsAllowed(reward.RewardType, LedgerReasons.DailyGift, 1))
            {
                add(at + ".rewardType", F($"'{reward.RewardType}' must be a configured Coins or Gems reward type."));
            }

            if (reward.Amount is < 1 or > MaxRewardAmount)
            {
                add(at + ".amount", "must be positive and within limits.");
            }
        }

        if (rewards.Select(r => r.RewardType).Distinct(StringComparer.Ordinal).Count() != rewards.Count)
        {
            add(path + ".rewards", "must list each reward type once.");
        }

        if (turns is < 0 or > MaxDailyTurns)
        {
            add(path + ".turns", F($"must be between 0 and {MaxDailyTurns}."));
        }
    }
}

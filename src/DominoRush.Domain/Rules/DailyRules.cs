using System.Globalization;

namespace DominoRush.Domain;

/// <summary>Server days: a day starts at the configured reset hour (UTC) and is written yyyy-MM-dd.</summary>
public static class DailyCalendar
{
    public static DateOnly DayOf(DateTimeOffset now, int resetHour) =>
        DateOnly.FromDateTime(now.UtcDateTime.AddHours(-resetHour));

    public static DateTimeOffset StartOf(DateOnly day, int resetHour) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddHours(resetHour);

    public static string Format(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly? Parse(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    /// <summary>The reset hour of notification days: the gift's, so "once per day" means the same day everywhere.</summary>
    public static int ResetHourOf(GameConfig active) => active.Daily?.ResetHour ?? 0;
}

/// <summary>Where the player stands today.</summary>
/// <param name="Day">The cycle day a claim today gives, or the day claimed today.</param>
/// <param name="StreakContinues">A claim today continues the current streak (false before the first claim and after a reset).</param>
/// <param name="MissedDays">Server days without a claim between the last claim and today.</param>
/// <param name="NextClaimAt">When the next claim is possible: now when claimable, else the start of the next day.</param>
/// <param name="StreakExpiresAt">The start of the first day on which a claim no longer continues the streak; null without a streak.</param>
public sealed record DailyStatus(
    DateOnly Today,
    bool ClaimedToday,
    int Day,
    bool StreakContinues,
    int MissedDays,
    DateTimeOffset NextClaimAt,
    DateTimeOffset? StreakExpiresAt)
{
    public bool CanClaim => !ClaimedToday;

    /// <summary>A claim today spends grace days to keep the streak.</summary>
    public bool UsesGrace => !ClaimedToday && StreakContinues && MissedDays > 0;
}

/// <summary>The pure rules of the daily gift (continuation spec 6): one claim per server day and a 7-day cycle with grace.</summary>
public static class DailyGift
{
    public static DailyStatus Status(DailyRewardState daily, DailyRules rules, DateTimeOffset now)
    {
        int cycle = Math.Max(1, rules.Days.Count);
        var today = DailyCalendar.DayOf(now, rules.ResetHour);
        var tomorrow = DailyCalendar.StartOf(today.AddDays(1), rules.ResetHour);
        if (DailyCalendar.Parse(daily.LastClaimDate) is not { } last)
        {
            return new DailyStatus(today, false, 1, false, 0, now, null);
        }

        int gap = today.DayNumber - last.DayNumber;
        var expires = DailyCalendar.StartOf(last.AddDays(2 + rules.StreakGraceDays), rules.ResetHour);

        // A clock that moved backwards behind the last claim never opens a second claim for that day.
        if (gap <= 0)
        {
            var next = DailyCalendar.StartOf(last.AddDays(1), rules.ResetHour);
            return new DailyStatus(today, true, Math.Clamp(daily.StreakDay, 1, cycle), daily.Streak > 0, 0, next > tomorrow ? next : tomorrow, expires);
        }

        int missed = gap - 1;
        return gap <= 1 + rules.StreakGraceDays
            ? new DailyStatus(today, false, Math.Clamp(daily.StreakDay, 0, cycle) % cycle + 1, true, missed, now, expires)
            : new DailyStatus(today, false, 1, false, missed, now, null);
    }

    /// <summary>The streak after a claim with <paramref name="status"/> (which must be claimable).</summary>
    public static DailyRewardState Claimed(DailyRewardState daily, DailyStatus status) =>
        daily with
        {
            StreakDay = status.Day,
            LastClaimDate = DailyCalendar.Format(status.Today),
            GraceUsed = status.StreakContinues ? daily.GraceUsed + status.MissedDays : 0,
            TotalClaims = daily.TotalClaims + 1,
            Streak = status.StreakContinues ? daily.Streak + 1 : 1,
        };

    /// <summary>
    /// The streak is at risk on the last day a claim still continues it, from <paramref name="atRiskHour"/> (UTC) until
    /// the day ends. Earlier days are not at risk: a grace day would still keep the streak.
    /// </summary>
    public static bool StreakAtRisk(DailyRewardState daily, DailyRules rules, DailyStatus status, int atRiskHour, DateTimeOffset now)
    {
        if (status.ClaimedToday || !status.StreakContinues || daily.Streak <= 0 || status.StreakExpiresAt is not { } expires)
        {
            return false;
        }

        int hoursBeforeEnd = ((rules.ResetHour - atRiskHour) % 24 + 24) % 24;
        var from = expires.AddHours(-(hoursBeforeEnd == 0 ? 24 : hoursBeforeEnd));
        return now >= from && now < expires;
    }
}

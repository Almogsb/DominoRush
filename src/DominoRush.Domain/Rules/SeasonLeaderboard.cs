namespace DominoRush.Domain;

/// <summary>One player's points in a season; <see cref="ReachedAt"/> is when the points reached their value.</summary>
public sealed record SeasonStanding(string PlayerId, long Points, DateTimeOffset? ReachedAt);

public sealed record RankedStanding(int Rank, SeasonStanding Standing);

/// <summary>A labelled practice rival of the single-player mode; never part of the real ranks.</summary>
public sealed record PracticeRivalStanding(string Name, long Points);

/// <summary>The seasonal leaderboard (continuation spec 7): pure ordering and the deterministic practice rivals.</summary>
public static class SeasonLeaderboard
{
    /// <summary>Most points first; ties go to whoever reached the points earlier, then to the ordinal player id.</summary>
    public static IReadOnlyList<RankedStanding> Rank(IEnumerable<SeasonStanding> standings) =>
        standings
            .OrderByDescending(s => s.Points)
            .ThenBy(s => s.ReachedAt ?? DateTimeOffset.MaxValue)
            .ThenBy(s => s.PlayerId, StringComparer.Ordinal)
            .Select((s, index) => new RankedStanding(index + 1, s))
            .ToList();

    /// <summary>
    /// Practice rivals earn a deterministic number of points for every season day that has started, drawn per rival and
    /// day from the configured range with <see cref="SeasonHash"/>; the same season, name and time always give the same points.
    /// </summary>
    public static IReadOnlyList<PracticeRivalStanding> Rivals(PracticeRivalRules rules, SeasonDefinition season, DateTimeOffset now)
    {
        long seasonDays = (long)Math.Ceiling((season.EndsAt - season.StartsAt).TotalDays);
        long days = now < season.StartsAt ? 0 : Math.Min(seasonDays, (long)Math.Floor((now - season.StartsAt).TotalDays) + 1);
        long span = rules.MaxPointsPerDay - rules.MinPointsPerDay + 1;
        return rules.Names
            .Select(name =>
            {
                long points = 0;
                for (long day = 0; day < days; day++)
                {
                    var stream = new SeasonHash.Stream(SeasonHash.Of("rival", season.Id, name, day.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    points += rules.MinPointsPerDay + stream.Next(span);
                }

                return new PracticeRivalStanding(name, points);
            })
            .OrderByDescending(r => r.Points)
            .ThenBy(r => r.Name, StringComparer.Ordinal)
            .ToList();
    }
}

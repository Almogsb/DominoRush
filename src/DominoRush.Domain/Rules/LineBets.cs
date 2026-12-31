namespace DominoRush.Domain;

/// <summary>
/// The STRIKE bet ladder of the endless line. <c>line.bets</c> lists the base levels (x1, x2, x3, x5 in v16/v17).
/// With <c>line.betGrowth</c> on (v17+) the ladder keeps growing with the player's turns: every base level repeats
/// in every decade (x10, x100, ...) for as long as a STRIKE with it is affordable, so 10,000 turns unlock up to
/// x10,000 and 1,000,000 turns up to x1,000,000. Without growth the configured list is the whole ladder, as in v16.
/// </summary>
public static class LineBets
{
    public const int Decade = 10;

    /// <summary>The configured base ladder; absent or empty means x1 only, as in v15.</summary>
    public static IReadOnlyList<int> Configured(IReadOnlyList<int>? bets) =>
        bets is { Count: > 0 } ? bets : [1];

    /// <summary>
    /// The levels available for a turn budget: the affordable base levels, or with growth every base level times a
    /// power of ten while <c>level * strikeCost &lt;= turns</c>. The lowest level always stays available so the bet
    /// chip is never empty.
    /// </summary>
    public static IReadOnlyList<int> Ladder(IReadOnlyList<int> configured, int strikeCost, long turns, bool growth)
    {
        int cost = Math.Max(1, strikeCost);
        long budget = Math.Max(0, turns) / cost;
        var levels = new SortedSet<int>();
        foreach (int seed in configured)
        {
            if (seed < 1)
            {
                continue;
            }

            long value = seed;
            while (value <= budget && value <= int.MaxValue)
            {
                levels.Add((int)value);
                if (!growth)
                {
                    break;
                }

                value *= Decade;
            }
        }

        if (levels.Count == 0)
        {
            levels.Add(configured.Where(bet => bet >= 1).DefaultIfEmpty(1).Min());
        }

        return levels.ToList();
    }

    /// <summary>
    /// Whether a bet is a legal level: an exact configured level without growth, or a base level times a power of ten
    /// with growth (so x10, x20 ... x10000 are legal while x4 or x15 never are). Affordability is checked separately.
    /// </summary>
    public static bool IsLevel(int bet, IReadOnlyList<int> configured, bool growth)
    {
        if (bet < 1)
        {
            return false;
        }

        if (!growth)
        {
            return configured.Contains(bet);
        }

        int baseValue = bet;
        while (baseValue % Decade == 0)
        {
            baseValue /= Decade;
        }

        return configured.Contains(baseValue);
    }
}

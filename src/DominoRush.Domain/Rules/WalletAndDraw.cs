namespace DominoRush.Domain;

public static class WalletMath
{
    /// <summary>Per-type sums in ordinal reward-type order; overflow throws instead of wrapping.</summary>
    public static IReadOnlyList<RewardAmount> Sum(IEnumerable<RewardAmount> amounts)
    {
        var totals = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var amount in amounts)
        {
            totals.TryGetValue(amount.RewardType, out long existing);
            totals[amount.RewardType] = checked(existing + amount.Amount);
        }

        return totals.Select(t => new RewardAmount(t.Key, t.Value)).ToList();
    }

    public static IReadOnlyList<RewardAmount> Credit(IReadOnlyList<RewardAmount> wallet, IReadOnlyList<RewardAmount> grants)
    {
        if (grants.Any(g => g.Amount <= 0))
        {
            throw new ArgumentException("Only strictly positive grants can be credited.", nameof(grants));
        }

        return Sum(wallet.Concat(grants));
    }

    public static long AmountOf(IReadOnlyList<RewardAmount> amounts, string rewardType) =>
        amounts.Where(a => string.Equals(a.RewardType, rewardType, StringComparison.Ordinal)).Sum(a => a.Amount);
}

public static class WeightedDraw
{
    /// <summary>
    /// Unbiased weighted pick. <paramref name="items"/> must already be in a stable order (ordinal by id)
    /// so that the same stream always selects the same item.
    /// </summary>
    public static T Pick<T>(IReadOnlyList<T> items, Func<T, int> weightOf, IRandomStream stream)
    {
        if (items.Count == 0)
        {
            throw new ArgumentException("Cannot draw from an empty set.", nameof(items));
        }

        long total = 0;
        foreach (var item in items)
        {
            int weight = weightOf(item);
            if (weight <= 0)
            {
                throw new ArgumentException("Weights must be positive.", nameof(weightOf));
            }

            total = checked(total + weight);
        }

        long roll = stream.NextInt64(total);
        foreach (var item in items)
        {
            roll -= weightOf(item);
            if (roll < 0)
            {
                return item;
            }
        }

        throw new InvalidOperationException("Weighted draw did not select an item.");
    }
}

public static class PlayerFactory
{
    public const long InitialRevision = 1;

    public static PlayerState Create(string playerId, string firstSequenceId, GameConfig config, DateTimeOffset now) =>
        new(
            playerId,
            InitialRevision,
            now,
            config.ConfigVersion,
            WalletMath.Sum(config.RewardTypes.Select(t => new RewardAmount(t.Id, 0))),
            new TurnWallet(config.Turns.StartingTurns, config.Turns.StartingCapacity, config.Turns.RegenerationIntervalSeconds, now),
            NewSequence(firstSequenceId, now),
            new Progression(config.Progression.StartingLevel),
            []);

    public static ActiveSequence NewSequence(string sequenceId, DateTimeOffset now) =>
        new(sequenceId, now, SequenceStatus.Building, ConfigVersion: null, Stones: []);
}

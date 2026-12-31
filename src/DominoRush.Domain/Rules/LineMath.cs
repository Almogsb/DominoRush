namespace DominoRush.Domain;

/// <summary>A tile drawn from the line's seeded stream. Pips are 0..pips-1; the type is one of the nine line stones.</summary>
public sealed record LineTile(string TypeId, int LeftPip, int RightPip)
{
    public bool IsType(string id) => string.Equals(TypeId, id, StringComparison.Ordinal);
}

/// <summary>
/// The pure, deterministic line rules (Domino Rush 2.0): the seeded stream, edge matching, the sub-linear multiplier,
/// payouts and the pattern helpers. No clock and no I/O; the same seed and position always produce the same tile.
/// </summary>
public static class LineMath
{
    public const int BasisPoints = 10_000;

    /// <summary>Basis points paid by a reaction tile or a Chain replay.</summary>
    public const int ReactionShareBp = 5_000;

    public const string WildStone = "Wild";
    public const string KeyStone = "Key";
    public const string FireStone = "Fire";
    public const string ChainStone = "Chain";
    public const string EchoStone = "Echo";
    public const string BombStone = "Bomb";
    public const string SkipStone = "Skip";
    public const string AttackStone = "Attack";
    public const string ShieldStone = "Shield";
    public const string MysteryStone = "Mystery";

    public static int BaseMultiplierBp => BasisPoints;

    /// <summary>FNV-1a over the seed and position: stable across processes and platforms.</summary>
    public static ulong StableHash(string seed, long position)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in seed)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        for (int i = 0; i < 8; i++)
        {
            hash ^= (byte)((ulong)position >> (i * 8));
            hash *= 1099511628211UL;
        }

        return hash;
    }

    /// <summary>SplitMix64 finalizer, so consecutive hashes are not correlated.</summary>
    public static ulong Mix(ulong value)
    {
        value += 0x9E3779B97F4A7C15UL;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
        return value ^ (value >> 31);
    }

    /// <summary>The tile at a stream position: a weighted stone draw plus two independent pip draws.</summary>
    public static LineTile TileAt(string seed, long position, GameConfig config)
    {
        var stones = DrawableStones(config);
        if (stones.Count == 0)
        {
            throw new InvalidOperationException("Line mode has no drawable stone.");
        }

        ulong hash = StableHash(seed, position);
        long total = stones.Sum(s => (long)s.Weight);
        long roll = (long)(hash % (ulong)total);
        StoneDefinition? chosen = null;
        foreach (var stone in stones)
        {
            roll -= stone.Weight;
            if (roll < 0)
            {
                chosen = stone;
                break;
            }
        }

        chosen ??= stones[^1];
        int pips = Math.Max(1, config.Line?.Pips ?? 3);
        ulong pipHash = Mix(hash);
        int left = (int)(pipHash % (ulong)pips);
        int right = (int)((pipHash / (ulong)pips) % (ulong)pips);
        return new LineTile(chosen.Id, left, right);
    }

    /// <summary>Enabled stones with a positive weight, in ordinal id order (the stable draw order).</summary>
    public static IReadOnlyList<StoneDefinition> DrawableStones(GameConfig config) =>
        config.Stones
            .Where(s => s.Enabled && s.Weight > 0)
            .OrderBy(s => s.Id, StringComparer.Ordinal)
            .ToList();

    public static bool IsWild(LineTile tile) => tile.IsType(WildStone);

    public static bool IsKey(LineTile tile) => tile.IsType(KeyStone);

    /// <summary>Whether either end matches the open pip; a Wild always matches.</summary>
    public static bool Matches(int? openPip, LineTile tile) =>
        openPip is null || IsWild(tile) || tile.LeftPip == openPip || tile.RightPip == openPip;

    /// <summary>
    /// The new open pip after a matching tile. The tile is auto-oriented so the matching end faces the chain; a Wild
    /// keeps the current pip, and on a Key bridge the tile's other end becomes the new pip. A forced match (Bomb's
    /// extra tiles) behaves like a Wild: the open pip stays unless the line had no edge yet.
    /// </summary>
    public static int? NextOpenPip(int? openPip, LineTile tile, bool keyBridge, bool forcedMatch = false)
    {
        if (openPip is null)
        {
            return tile.RightPip;
        }

        if (IsWild(tile) || forcedMatch)
        {
            return openPip;
        }

        if (tile.LeftPip == openPip)
        {
            return tile.RightPip;
        }

        if (tile.RightPip == openPip)
        {
            return tile.LeftPip;
        }

        // A Key bridged a mismatch: the far end becomes the new edge.
        return keyBridge ? tile.RightPip : openPip;
    }

    /// <summary>min(capBp, baseBp + stepBp * floor(sqrt(streak)))</summary>
    public static int MultiplierBp(int streak, LineMultiplierRules rules)
    {
        int steps = (int)Math.Floor(Math.Sqrt(Math.Max(0, streak)));
        long value = rules.BaseBp + (long)rules.SqrtStepBp * steps;
        return (int)Math.Min(rules.CapBp, value);
    }

    /// <summary>One reward scaled by a basis-point factor, floored and at least 1 for a positive base.</summary>
    public static long Scale(long amount, int basisPoints)
    {
        if (amount <= 0)
        {
            return 0;
        }

        long scaled = amount * basisPoints / BasisPoints;
        return Math.Max(1, scaled);
    }

    public static IReadOnlyList<RewardAmount> Payout(StoneDefinition stone, int multiplierBp, int shareBp)
    {
        int factor = (int)((long)multiplierBp * shareBp / BasisPoints);
        return stone.BaseRewards
            .Where(r => r.Amount > 0)
            .Select(r => new RewardAmount(r.RewardType, Scale(r.Amount, factor)))
            .ToList();
    }

    public static string? FamilyOf(GameConfig config, string typeId) =>
        config.FindStone(typeId)?.Family;

    /// <summary>The Mystery outcome type and range chosen by a token; the client never sees this before run end.</summary>
    public sealed record MysteryPick(string RewardType, long Min, long Max);

    /// <summary>
    /// A weighted, deterministic Mystery outcome for a revealed tile. The range and currency are fixed now; the amount
    /// inside the range is drawn at run end, so the reward stays hidden until the run ends.
    /// </summary>
    public static MysteryPick MysteryPickFor(GameConfig config, StoneDefinition stone, string token)
    {
        var pool = stone.MysteryPoolId is null ? null : config.FindPool(stone.MysteryPoolId);
        if (pool is null || pool.Outcomes.Count == 0)
        {
            return new MysteryPick(Currencies.Coins, 0, 0);
        }

        long total = pool.Outcomes.Sum(o => (long)Math.Max(0, o.Weight));
        ulong hash = Mix(StableHash(token, pool.Outcomes.Count));
        long roll = total == 0 ? 0 : (long)(hash % (ulong)total);
        MysteryOutcome? chosen = null;
        foreach (var outcome in pool.Outcomes)
        {
            roll -= Math.Max(0, outcome.Weight);
            if (roll < 0)
            {
                chosen = outcome;
                break;
            }
        }

        chosen ??= pool.Outcomes.FirstOrDefault(o => o.Weight > 0) ?? pool.Outcomes[0];
        return new MysteryPick(chosen.RewardType, chosen.MinimumValue, chosen.MaximumValue);
    }
}

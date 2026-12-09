using System.Globalization;

namespace DominoRush.Domain;

/// <summary>
/// Level-up rewards (ADR-0019): reaching level L pays <c>BaseAmount + AmountPerLevel x (L - 1)</c> of each listed reward
/// type, exactly once, in the TOPPLE whose Charge reaches it. A TOPPLE that crosses several levels pays each of them.
/// Pure integer math.
/// </summary>
public static class LevelUps
{
    /// <summary>Largest base or per-level amount a config may use, so the sum over any level range stays far below overflow.</summary>
    public const long MaxAmountPart = 1_000_000;

    public const string SourceId = "level-up";

    /// <summary>The amount of one reward for reaching exactly <paramref name="level"/>.</summary>
    public static long AmountAt(LevelUpReward reward, int level) =>
        checked(reward.BaseAmount + (reward.AmountPerLevel * Math.Max(0, (long)level - 1)));

    /// <summary>
    /// Everything a move from <paramref name="levelBefore"/> to <paramref name="levelAfter"/> pays, one amount per reward type,
    /// in config order; empty when no level was gained. Sum over L in (before, after] of base + perLevel x (L - 1), closed form.
    /// </summary>
    public static IReadOnlyList<RewardAmount> Rewards(LevelUpRules? rules, int levelBefore, int levelAfter)
    {
        if (rules is null || levelAfter <= levelBefore)
        {
            return [];
        }

        long count = (long)levelAfter - levelBefore;

        // Sum of (L - 1) for L = before+1 .. after = (before + after - 1) x count / 2; one of the factors is even.
        Int128 steps = (Int128)((long)levelBefore + levelAfter - 1) * count / 2;
        var result = new List<RewardAmount>();
        foreach (var reward in rules.Rewards)
        {
            Int128 amount = ((Int128)reward.BaseAmount * count) + ((Int128)reward.AmountPerLevel * steps);
            if (amount > 0)
            {
                result.Add(new RewardAmount(reward.RewardType, amount > long.MaxValue ? long.MaxValue : (long)amount));
            }
        }

        return WalletMath.Sum(result);
    }
}

/// <summary>
/// Stone tiers (ADR-0019): every <see cref="StoneTierRules.LevelsPerTier"/> levels the stones reach the next tier, and every
/// tier above 1 adds <see cref="StoneTierRules.BonusBasisPointsPerTier"/> of the sequence's own rewards (stones, Mystery,
/// combos, reactions) of the eligible types. Like the multiplier it never multiplies a bonus; it applies to every TOPPLE
/// (a stone's strength does not depend on the length of the sequence).
/// </summary>
public static class StoneTiers
{
    public const string SourceId = "tier";

    /// <summary>Technical ceiling of the tier bonus (x101), far above play and far below overflow.</summary>
    public const int MaxBonusBasisPoints = 1_000_000;

    private static readonly string[] OwnSources = [LedgerSourceTypes.Stone, LedgerSourceTypes.Mystery, LedgerSourceTypes.Combo, LedgerSourceTypes.Reaction];

    /// <summary>The tier of stones at <paramref name="level"/>; 1 without tiers.</summary>
    public static int TierAt(StoneTierRules? rules, int level) =>
        rules is null ? 1 : 1 + (Math.Max(1, level) - 1) / Math.Max(1, rules.LevelsPerTier);

    /// <summary>The first level of the next tier above <paramref name="level"/>; null without tiers.</summary>
    public static int? NextTierLevel(StoneTierRules? rules, int level) =>
        rules is null ? null : (int)Math.Min(int.MaxValue, ((long)TierAt(rules, level) * Math.Max(1, rules.LevelsPerTier)) + 1);

    /// <summary>The bonus of <paramref name="level"/>'s tier, in basis points of the sequence's own rewards.</summary>
    public static int BonusBasisPoints(StoneTierRules? rules, int level) =>
        rules is null ? 0 : (int)Math.Min(MaxBonusBasisPoints, (long)(TierAt(rules, level) - 1) * rules.BonusBasisPointsPerTier);

    public static int MaxEntries(GameConfig config) =>
        config.Progression.StoneTiers is { } rules ? rules.EligibleRewardTypes.Distinct(StringComparer.Ordinal).Count() * 2 : 0;

    /// <summary>
    /// The tier's share of each eligible type: one guaranteed entry from the guaranteed part and one bonus entry, so the
    /// preview shows the guaranteed part exactly and the total is <c>floor(own total x bonus / 10000)</c>.
    /// </summary>
    public static void Add(GameConfig config, IReadOnlyList<RewardLedgerEntry> ledger, int basisPoints, Action<string, long, string, string, string, bool> add)
    {
        if (config.Progression.StoneTiers is not { } rules || basisPoints <= 0)
        {
            return;
        }

        string ruleId = string.Create(CultureInfo.InvariantCulture, $"tier:{basisPoints}");
        foreach (string type in rules.EligibleRewardTypes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var own = ledger.Where(e => e.RewardType == type && OwnSources.Contains(e.SourceType, StringComparer.Ordinal)).ToList();
            long guaranteedShare = ProgressionStage.Share(own.Where(e => e.IsGuaranteed).Sum(e => e.Amount), basisPoints);
            long totalShare = ProgressionStage.Share(own.Sum(e => e.Amount), basisPoints);
            add(type, guaranteedShare, LedgerSourceTypes.Tier, SourceId, ruleId, true);
            add(type, totalShare - guaranteedShare, LedgerSourceTypes.Tier, SourceId, ruleId, false);
        }
    }
}

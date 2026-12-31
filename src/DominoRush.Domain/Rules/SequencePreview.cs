using System.Globalization;

namespace DominoRush.Domain;

public sealed record PossibleOutcome(string OutcomeId, string RewardType, long MinimumValue, long MaximumValue);

public sealed record PossibleBonus(string Source, string PoolId, string Label, int StoneCount, IReadOnlyList<PossibleOutcome> Outcomes);

/// <summary>An achieved combo as shown before TOPPLE (no stone positions, so stored previews stay small).</summary>
public sealed record ComboSummary(
    string ComboId,
    string DisplayName,
    string Family,
    int Tier,
    int Count,
    int AnchorPosition,
    IReadOnlyList<RewardAmount> Rewards);

/// <summary>What one reaction stone will do at TOPPLE, over all its firings (its own and replayed ones).</summary>
/// <param name="Effects">Burns, strikes or replays its firings execute.</param>
/// <param name="Guaranteed">Its grants known before TOPPLE: Lightning strikes, Chain replays of fixed rewards, Fire at a fixed strength.</param>
/// <param name="BonusMinimum">Lowest total of its grants that depend on a Fire strength drawn at TOPPLE.</param>
/// <param name="BonusMaximum">Highest total of those grants.</param>
/// <param name="MysteryReplays">Replays of Mystery stones; each repeats that stone's revealed outcome.</param>
public sealed record ReactionSummary(
    int Position,
    string StoneId,
    string AbilityId,
    int Firings,
    int Effects,
    int MaxDepth,
    IReadOnlyList<RewardAmount> Guaranteed,
    IReadOnlyList<RewardAmount> BonusMinimum,
    IReadOnlyList<RewardAmount> BonusMaximum,
    int MysteryReplays);

/// <summary>
/// <see cref="Guaranteed"/> is exactly what TOPPLE will at least grant: base rewards, every combo already
/// achieved and every reaction grant whose amount is fixed, computed by the same <see cref="ToppleEngine"/>, and for a
/// qualifying sequence the progression grants that are already certain (Freeze payout, Legacy reward bonuses, a
/// satisfied Perfect target, the multiplier's share of the guaranteed part), computed by <see cref="ProgressionStage"/>.
/// <see cref="Possible"/> lists positive bonuses that resolve at TOPPLE (Mystery outcomes, Fire strengths, Mystery
/// stones replayed by a Chain or copied by a Magnet); it is never presented as a promise.
/// </summary>
public sealed record SequencePreview(
    int Length,
    int MinimumQualifyingLength,
    bool IsQualifying,
    int MaxLength,
    IReadOnlyList<RewardAmount> Guaranteed,
    IReadOnlyList<PossibleBonus> Possible)
{
    public IReadOnlyList<ComboSummary> Combos { get; init; } = [];

    public IReadOnlyList<WildAssignment> Wilds { get; init; } = [];

    /// <summary>Next tiers the sequence is building towards (Collection counts, the trailing Streak).</summary>
    public IReadOnlyList<ComboProgress> Progress { get; init; } = [];

    /// <summary>Reaction stones in position order (Phase 3).</summary>
    public IReadOnlyList<ReactionSummary> Reactions { get; init; } = [];

    /// <summary>A safety cap would stop the reactions of this sequence early; nothing already granted is ever lost.</summary>
    public bool ReactionLimitReached { get; init; }

    /// <summary>What a TOPPLE now would add to progression (Phase 4); null when the config has no progression.</summary>
    public ProgressionPreview? Progression { get; init; }
}

/// <summary>
/// Progression a TOPPLE of the sequence as it stands would earn, computed by the same <see cref="ProgressionStage"/>.
/// <see cref="Charge"/> is exact except for surplus Charge from Legacy drops (<see cref="LegacyStones"/>), which is
/// only known at TOPPLE; the Freeze payout, Legacy reward bonuses, a satisfied Perfect target and the multiplier's
/// guaranteed share are already included in the preview's Guaranteed totals.
/// </summary>
/// <param name="LevelAfter">The level the guaranteed Charge reaches.</param>
/// <param name="LegacyStones">Legacy stones that reveal an item at a qualifying TOPPLE.</param>
/// <param name="SurplusCharge">Charge one of them gives instead when its item is already at its highest rank.</param>
/// <param name="MultiplierAfterBasisPoints">The multiplier after this TOPPLE; it rises when a qualifying TOPPLE has a combo.</param>
/// <param name="LoadoutLocked">The first PLACE locked <see cref="Loadout"/>; before it the player may still change it.</param>
public sealed record ProgressionPreview(
    ChargeAward Charge,
    int Level,
    int LevelAfter,
    int LegacyStones,
    int SurplusCharge,
    PerfectPreview? Perfect,
    int MultiplierBasisPoints,
    int MultiplierAfterBasisPoints,
    IReadOnlyList<string> MultiplierRewardTypes,
    IReadOnlyList<RewardAmount> MultiplierGuaranteed,
    IReadOnlyList<LegacySlot> Loadout,
    bool LoadoutLocked,
    IReadOnlyList<RewardAmount> LegacyGuaranteed,
    IReadOnlyList<LuckyPreview> Lucky,
    FrozenPreview Frozen);

public sealed record PerfectPreview(PerfectTarget Target, bool Satisfied, bool Claimable, int Current, int Needed, int Length, int MinLength);

/// <summary>An equipped LuckyBonus: its chance at a qualifying TOPPLE and the positive outcomes it can add.</summary>
public sealed record LuckyPreview(string ItemId, string DisplayName, int ChancePercent, IReadOnlyList<PossibleOutcome> Outcomes);

/// <param name="Bank">Banked by earlier TOPPLEs; <see cref="Payout"/> is what this TOPPLE pays from it (all of it, if qualifying).</param>
/// <param name="Banked">What this sequence's Freeze stones bank for the next qualifying TOPPLE, capped by <see cref="BankCap"/>.</param>
public sealed record FrozenPreview(
    IReadOnlyList<RewardAmount> Bank,
    IReadOnlyList<RewardAmount> Payout,
    IReadOnlyList<RewardAmount> Banked,
    IReadOnlyList<RewardAmount> BankCap,
    int FreezeStones);

public static class SequencePreviewRules
{
    public const string ReactionSource = "Reaction";
    public const string FireBurstBonusId = "fire-bursts";
    private const string PreviewRunId = "preview";

    public static SequencePreview Build(ActiveSequence sequence, GameConfig config) => Build(sequence, config, progress: null);

    /// <param name="progress">The player's progression (Phase 4); null previews as a new player.</param>
    public static SequencePreview Build(ActiveSequence sequence, GameConfig config, ProgressSnapshot? progress, int heat = 0)
    {
        var stones = sequence.Stones;
        var snapshot = progress ?? ProgressSnapshot.Start(config);
        config = MetaTuning.Apply(config, snapshot.Bonuses);
        var loadout = snapshot.LoadoutFor(sequence, config);
        var engineConfig = ProgressionStage.EngineConfig(config, loadout);
        var low = ToppleEngine.Run(stones, engineConfig, PreviewRunId, new PreviewVariations(config, highest: false));

        // Only Fire strengths change amounts between the two runs, and never the shape of the result.
        bool variable = low.Reactions.Any(r => r.AbilityId == KnownAbilities.FireBurst && !IsFixed(config, r.AbilityId));
        var high = variable ? ToppleEngine.Run(stones, engineConfig, PreviewRunId, new PreviewVariations(config, highest: true)) : low;

        var stage = ProgressionStage.IsActive(config)
            ? ProgressionStage.Run(stones, config, low, snapshot, loadout, PreviewRunId, UnknownVariations.Instance)
            : null;
        var guaranteed = WalletMath.Sum(low.Ledger.Concat(stage?.Entries ?? []).Where(e => e.IsGuaranteed).Select(e => new RewardAmount(e.RewardType, e.Amount)));
        if (config.Stoke is { } stoke && heat > 0)
        {
            long coins = guaranteed.Where(r => string.Equals(r.RewardType, "Coins", StringComparison.Ordinal)).Sum(r => r.Amount);
            long bonus = coins * (StokeMath.PayoutBasisPoints(heat, stoke) - StokeMath.BasisPoints) / StokeMath.BasisPoints;
            if (bonus > 0)
            {
                guaranteed = WalletMath.Sum([.. guaranteed, new RewardAmount("Coins", bonus)]);
            }
        }

        var lowGrants = ReactionGrants.Of(stones, low);
        var highGrants = variable ? ReactionGrants.Of(stones, high) : lowGrants;
        var reactions = Summaries(stones, low, lowGrants, highGrants);
        var possible = MysteryBonuses(stones, config).Concat(ReactionBonuses(config, engineConfig, low, lowGrants, highGrants)).ToList();

        return new SequencePreview(
            stones.Count,
            config.Sequence.MinimumQualifyingLength,
            stones.Count >= config.Sequence.MinimumQualifyingLength,
            config.Sequence.MaxTechnicalLength,
            guaranteed,
            possible)
        {
            Combos = low.PaidCombos
                .Select(a => new ComboSummary(a.ComboId, a.DisplayName, a.Family, a.Tier, a.Count, a.AnchorPosition, a.Rewards))
                .ToList(),
            Wilds = low.Combos.Wilds,
            Progress = low.Combos.Progress,
            Reactions = reactions,
            ReactionLimitReached = low.SafetyLimitReached,
            Progression = stage is null ? null : ProgressionOf(sequence, config, stage, snapshot, loadout),
        };
    }

    private static ProgressionPreview ProgressionOf(
        ActiveSequence sequence,
        GameConfig config,
        ProgressionStageResult stage,
        ProgressSnapshot progress,
        IReadOnlyList<LegacySlot> loadout)
    {
        var stones = sequence.Stones;
        bool qualifying = stones.Count >= config.Sequence.MinimumQualifyingLength;
        var result = stage.Progress;
        PerfectPreview? perfect = null;
        if (progress.PerfectTarget is { } target && config.PerfectTopple is not null)
        {
            var evaluation = PerfectTargets.Evaluate(target, stones);
            perfect = new PerfectPreview(target, evaluation.Satisfied, evaluation.Satisfied && qualifying, evaluation.Current, evaluation.Needed, evaluation.Length, evaluation.MinLength);
        }

        IReadOnlyList<RewardAmount> Guaranteed(string sourceType) =>
            WalletMath.Sum(stage.Entries.Where(e => e.IsGuaranteed && e.SourceType == sourceType).Select(e => new RewardAmount(e.RewardType, e.Amount)));

        var lucky = LegacyItems.Effects(loadout, config)
            .Where(e => e.Item.Effect.Kind == LegacyEffectKinds.LuckyBonus && e.Item.Effect.MysteryPoolId is not null)
            .Select(e => new LuckyPreview(
                e.Item.Id,
                e.Item.DisplayName,
                (int)Math.Min(100, LegacyItems.Scaled(e.Item.Effect.ChancePercentPerRank ?? 0, e.Item, e.Rank, config)),
                OutcomesOf(config.FindPool(e.Item.Effect.MysteryPoolId!))))
            .ToList();

        var freeze = config.FindAbility(KnownAbilities.FreezeBank)?.Freeze;
        int freezeStones = stones.Count(s => string.Equals(s.VisibleAttributes.AbilityId, KnownAbilities.FreezeBank, StringComparison.Ordinal));
        IReadOnlyList<RewardAmount> banked = freeze is null || freezeStones == 0
            ? []
            : freeze.Rewards
                .Select(r => new RewardAmount(r.RewardType, Math.Min(checked(r.Amount * freezeStones), WalletMath.AmountOf(freeze.BankCap, r.RewardType))))
                .Where(r => r.Amount > 0)
                .ToList();
        var bank = WalletMath.Sum(progress.FrozenBank.Where(b => b.Amount > 0));

        return new ProgressionPreview(
            result.Charge,
            result.LevelBefore,
            result.LevelAfter,
            stones.Count(LegacyItems.IsLegacy),
            // Legacy cards never turn a drop into Charge: every duplicate is a copy towards the next level.
            config.Legacy is { Cards: null } classic ? classic.SurplusCharge : 0,
            perfect,
            result.MultiplierBasisPoints,
            result.MultiplierAfterBasisPoints,
            config.Progression.Multiplier?.EligibleRewardTypes ?? [],
            Guaranteed(LedgerSourceTypes.Multiplier),
            loadout,
            stones.Count > 0,
            Guaranteed(LedgerSourceTypes.Legacy),
            lucky,
            new FrozenPreview(bank, qualifying ? bank : [], WalletMath.Sum(banked), freeze?.BankCap ?? [], freezeStones));
    }

    private static bool IsFixed(GameConfig config, string abilityId) =>
        config.FindAbility(abilityId)?.Reaction is { } rule && rule.MinPercent == rule.MaxPercent;

    private static IEnumerable<PossibleBonus> MysteryBonuses(IReadOnlyList<PlacedStone> stones, GameConfig config) =>
        stones
            .Where(s => s.VisibleAttributes.MysteryPoolId is not null)
            .GroupBy(s => s.VisibleAttributes.MysteryPoolId!, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var pool = config.FindPool(g.Key);
                return new PossibleBonus(LedgerSourceTypes.Mystery, g.Key, pool?.DisplayName ?? g.Key, g.Count(), OutcomesOf(pool));
            });

    /// <summary>Fire bursts drawn at TOPPLE (one range per reward type), Mystery stones a Chain replays and Mystery outcomes a Magnet copies.</summary>
    private static IEnumerable<PossibleBonus> ReactionBonuses(GameConfig config, GameConfig engineConfig, ToppleEngineResult low, ReactionGrants lowGrants, ReactionGrants highGrants)
    {
        var lowBonus = lowGrants.FireBonus(_ => true);
        if (lowBonus.Count > 0)
        {
            var highBonus = highGrants.FireBonus(_ => true);
            int firings = low.Reactions.Count(r => r.AbilityId == KnownAbilities.FireBurst && !IsFixed(config, r.AbilityId));
            yield return new PossibleBonus(
                ReactionSource,
                FireBurstBonusId,
                "Fire bursts",
                firings,
                lowBonus.Select(l => new PossibleOutcome(l.RewardType, l.RewardType, l.Amount, AmountOf(highBonus, l.RewardType))).ToList());
        }

        foreach (var group in lowGrants.MysteryReplays(_ => true).GroupBy(p => p, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var pool = config.FindPool(group.Key);
            yield return new PossibleBonus(ReactionSource, group.Key, $"{pool?.DisplayName ?? group.Key} replayed by Chain", group.Count(), OutcomesOf(pool));
        }

        // Every Magnet copies the same percent (equipped boosts included), rounded down but at least 1 like the engine.
        int percent = engineConfig.FindAbility(KnownAbilities.MagnetPull)?.Reaction?.Percent ?? 100;
        foreach (var group in lowGrants.MagnetPulls(_ => true).GroupBy(p => p, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var pool = config.FindPool(group.Key);
            var scaled = OutcomesOf(pool)
                .Select(o => o with { MinimumValue = ToppleEngine.Scale(o.MinimumValue, percent), MaximumValue = ToppleEngine.Scale(o.MaximumValue, percent) })
                .ToList();
            yield return new PossibleBonus(
                ReactionSource,
                group.Key,
                string.Create(CultureInfo.InvariantCulture, $"{pool?.DisplayName ?? group.Key} pulled by Magnet ({percent}%)"),
                group.Count(),
                scaled);
        }
    }

    private static List<ReactionSummary> Summaries(IReadOnlyList<PlacedStone> stones, ToppleEngineResult low, ReactionGrants lowGrants, ReactionGrants highGrants)
    {
        var summaries = new List<ReactionSummary>();
        foreach (var group in low.Reactions.GroupBy(r => r.SourcePosition).OrderBy(g => g.Key))
        {
            var effects = group.SelectMany(r => r.Events).ToHashSet();
            bool Mine(int sequence) => effects.Contains(sequence);
            summaries.Add(new ReactionSummary(
                group.Key,
                stones[group.Key].DefinitionId,
                group.First().AbilityId,
                group.Count(),
                effects.Count,
                group.Max(r => r.Depth),
                lowGrants.Guaranteed(Mine),
                lowGrants.FireBonus(Mine),
                highGrants.FireBonus(Mine),
                lowGrants.MysteryReplays(Mine).Count()));
        }

        return summaries;
    }

    /// <summary>Reaction grants of one engine run, classified once: fixed, Fire bonus, replayed or Magnet-copied Mystery outcome.</summary>
    private sealed class ReactionGrants
    {
        private readonly List<(int Event, RewardAmount Amount, string? MysteryPool, Kind Kind)> _grants = [];

        private enum Kind
        {
            Guaranteed,
            FireBonus,
            MysteryReplay,
            MagnetMystery,
        }

        public static ReactionGrants Of(IReadOnlyList<PlacedStone> stones, ToppleEngineResult result)
        {
            var grants = new ReactionGrants();
            var poolOf = stones.ToDictionary(s => s.InstanceId, s => s.VisibleAttributes.MysteryPoolId, StringComparer.Ordinal);
            foreach (var entry in result.Ledger)
            {
                if (entry.SourceType != LedgerSourceTypes.Reaction || !ToppleEngine.TryParseReactionRuleId(entry.RuleId, out int sequence))
                {
                    continue;
                }

                string rule = result.AbilityEvents[sequence].RuleId;
                var kind = entry.IsGuaranteed ? Kind.Guaranteed
                    : rule == ToppleEngine.BurnRule ? Kind.FireBonus
                    : rule == ToppleEngine.PullRule ? Kind.MagnetMystery
                    : Kind.MysteryReplay;
                grants._grants.Add((sequence, new RewardAmount(entry.RewardType, entry.Amount), poolOf.GetValueOrDefault(entry.SourceId), kind));
            }

            return grants;
        }

        public IReadOnlyList<RewardAmount> Guaranteed(Func<int, bool> effect) => Sum(Kind.Guaranteed, effect);

        /// <summary>The part of a reaction that depends on a Fire strength drawn at TOPPLE.</summary>
        public IReadOnlyList<RewardAmount> FireBonus(Func<int, bool> effect) => Sum(Kind.FireBonus, effect);

        /// <summary>Pools of the Mystery stones that replays re-grant, one item per re-grant.</summary>
        public IEnumerable<string> MysteryReplays(Func<int, bool> effect) =>
            _grants.Where(g => g.Kind == Kind.MysteryReplay && effect(g.Event)).Select(g => g.MysteryPool).OfType<string>();

        /// <summary>Pools of the Mystery stones a Magnet copies, one item per copy.</summary>
        public IEnumerable<string> MagnetPulls(Func<int, bool> effect) =>
            _grants.Where(g => g.Kind == Kind.MagnetMystery && effect(g.Event)).Select(g => g.MysteryPool).OfType<string>();

        private IReadOnlyList<RewardAmount> Sum(Kind kind, Func<int, bool> effect) =>
            WalletMath.Sum(_grants.Where(g => g.Kind == kind && effect(g.Event)).Select(g => g.Amount));
    }

    /// <summary>The preview knows no Legacy drop or LuckyBonus roll: both stay possible bonuses.</summary>
    private sealed class UnknownVariations : IProgressionVariations
    {
        public static readonly UnknownVariations Instance = new();

        public LegacyPoolEntry? LegacyDraw(PlacedStone stone, LegacyRules rules) => null;

        public LuckyDraw? Lucky(string itemId, int chancePercent, MysteryPool pool) => null;
    }

    private static long AmountOf(IReadOnlyList<RewardAmount> amounts, string rewardType) =>
        amounts.FirstOrDefault(a => a.RewardType == rewardType)?.Amount ?? 0;

    private static IReadOnlyList<PossibleOutcome> OutcomesOf(MysteryPool? pool) =>
        pool is null
            ? []
            : pool.Outcomes
                .OrderBy(o => o.Id, StringComparer.Ordinal)
                .Select(o => new PossibleOutcome(o.Id, o.RewardType, o.MinimumValue, o.MaximumValue))
                .ToList();

    /// <summary>
    /// Stand-ins for values drawn at TOPPLE. A Mystery stone counts as its pool's first outcome at its minimum,
    /// which only fills a non-guaranteed slot and is never shown; Fire uses its lowest or highest strength.
    /// </summary>
    private sealed class PreviewVariations(GameConfig config, bool highest) : IToppleVariations
    {
        public MysteryResolution? Mystery(PlacedStone stone)
        {
            var pool = stone.VisibleAttributes.MysteryPoolId is { } poolId ? config.FindPool(poolId) : null;
            var outcome = pool?.Outcomes.OrderBy(o => o.Id, StringComparer.Ordinal).FirstOrDefault();
            return pool is null || outcome is null
                ? null
                : new MysteryResolution(stone.InstanceId, pool.Id, outcome.Id, outcome.RewardType, outcome.MinimumValue);
        }

        public int FireStrength(PlacedStone source, int firing, ReactionRule rule) =>
            highest ? rule.MaxPercent!.Value : rule.MinPercent!.Value;
    }
}

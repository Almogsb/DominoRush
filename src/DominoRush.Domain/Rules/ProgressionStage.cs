using System.Globalization;

namespace DominoRush.Domain;

/// <summary>
/// The progression state a TOPPLE freezes (spec 2.1): level, lifetime Charge, multiplier, Freeze bank, Perfect target
/// and Legacy inventory. The loadout itself comes from the sequence, which locked it at its first PLACE.
/// </summary>
/// <param name="PerfectGeneration">Targets generated so far: the random context of the next target.</param>
/// <param name="LegacyLoadout">The player's chosen items; an empty sequence would lock them at its first PLACE.</param>
public sealed record ProgressSnapshot(
    int Level,
    long LifetimeCharge,
    int MultiplierBonusBasisPoints,
    IReadOnlyList<RewardAmount> FrozenBank,
    PerfectTarget? PerfectTarget,
    int PerfectGeneration,
    IReadOnlyList<LegacyItemStack> Inventory,
    IReadOnlyList<string> LegacyLoadout)
{
    public static ProgressSnapshot Of(PlayerState state) =>
        new(
            state.Progression.Level,
            state.Progression.LifetimeCharge,
            state.Progression.MultiplierBonusBasisPoints,
            state.Progression.FrozenBank,
            state.PerfectTarget,
            state.Progression.PerfectGeneration,
            state.Inventory,
            state.LegacyLoadout);

    /// <summary>The player's progression together with the Machine and Empire bonuses that <paramref name="config"/> grants them.</summary>
    public static ProgressSnapshot Of(PlayerState state, GameConfig config) =>
        Of(state) with { Bonuses = MetaEffects.Compute(state, config) };

    /// <summary>Machine and Empire bonuses (continuation spec 8) the TOPPLE and the preview run with; none by default.</summary>
    public MetaBonuses Bonuses { get; init; } = MetaBonuses.None;

    /// <summary>A new player's progression, for resolutions outside a player (specs, simulations).</summary>
    public static ProgressSnapshot Start(GameConfig config) =>
        new(config.Progression.StartingLevel, 0, 0, [], null, 0, [], []);

    /// <summary>The loadout <paramref name="sequence"/> plays with: its locked loadout, or for an empty one the loadout its first PLACE would lock.</summary>
    public IReadOnlyList<LegacySlot> LoadoutFor(ActiveSequence sequence, GameConfig config) =>
        sequence.Stones.Count > 0 ? sequence.LockedLegacyLoadout ?? [] : LegacyItems.Lock(LegacyLoadout, Inventory, config);
}

/// <summary>Values the progression stage only knows at TOPPLE: Legacy drops and LuckyBonus rolls.</summary>
public interface IProgressionVariations
{
    /// <returns>The pool entry a Legacy stone reveals; null when unknown (the preview).</returns>
    LegacyPoolEntry? LegacyDraw(PlacedStone stone, LegacyRules rules);

    /// <returns>The roll (0-99) of a LuckyBonus item and, when it wins, the outcome and amount; null when unknown (the preview).</returns>
    LuckyDraw? Lucky(string itemId, int chancePercent, MysteryPool pool);
}

/// <param name="Outcome">The Mystery pool outcome won, or null when the roll lost.</param>
public sealed record LuckyDraw(int Roll, MysteryOutcome? Outcome, long Amount);

public sealed record ProgressionStageResult(IReadOnlyList<RewardLedgerEntry> Entries, ToppleProgress Progress);

/// <summary>
/// Spec 4.3 steps 9-10 for progression (Phase 4), after the sequence's own rewards. A qualifying TOPPLE pays the Freeze
/// bank, the equipped Legacy reward bonuses, a satisfied Perfect target and the Topple Multiplier, reveals Legacy drops,
/// refills the Freeze bank and earns Charge; a shorter TOPPLE earns none of these (spec 2.4). The multiplier is computed
/// from the sequence's own entries only (Stone, Mystery, Combo, Reaction), so it never multiplies itself or another bonus.
/// Shared by TOPPLE and the preview, so the preview's guaranteed part is exact.
/// </summary>
public static class ProgressionStage
{
    private static readonly string[] SequenceSources = [LedgerSourceTypes.Stone, LedgerSourceTypes.Mystery, LedgerSourceTypes.Combo, LedgerSourceTypes.Reaction];

    /// <summary>A config without any Phase 4 progression keeps the Phase 3 behaviour: no stage, no progress record.</summary>
    public static bool IsActive(GameConfig config) =>
        config.Progression.Charge is not null
        || config.Progression.Multiplier is not null
        || config.Progression.CapacityUpgrade is not null
        || config.Progression.Levels.Count > 0
        || config.Progression.LevelCurve is not null
        || config.PerfectTopple is not null
        || config.Legacy is not null
        || config.Abilities.Any(a => a.Freeze is not null);

    /// <summary>
    /// The most ledger entries the stage adds: the Freeze bank and a Perfect reward (one per reward type each), one per
    /// equipped item, and two per multiplier type. They are reserved below <see cref="SafetyCaps.MaxRewardEvents"/>.
    /// </summary>
    public static int MaxEntries(GameConfig config) =>
        IsActive(config)
            ? (config.RewardTypes.Count * 4) + (config.Legacy?.Slots ?? 0) + StoneTiers.MaxEntries(config) + (config.Progression.LevelUp?.Rewards.Count ?? 0)
            : 0;

    /// <summary>
    /// The config the TOPPLE engine runs with: the loadout's reaction boosts applied, and the stage's ledger entries
    /// reserved below the reward cap, so a cap can never cut a guaranteed progression grant.
    /// </summary>
    public static GameConfig EngineConfig(GameConfig config, IReadOnlyList<LegacySlot> loadout)
    {
        var boosted = LegacyItems.Boosted(config, loadout);
        int reserve = MaxEntries(config) + BattleStage.MaxEntries(config) + RewardEngineStage.MaxEntries(config);
        return reserve == 0
            ? boosted
            : boosted with { Caps = boosted.Caps with { MaxRewardEvents = Math.Max(0, boosted.Caps.MaxRewardEvents - reserve) } };
    }

    public static ProgressionStageResult Run(
        IReadOnlyList<PlacedStone> stones,
        GameConfig config,
        ToppleEngineResult engine,
        ProgressSnapshot progress,
        IReadOnlyList<LegacySlot> loadout,
        string runId,
        IProgressionVariations variations)
    {
        bool qualifying = stones.Count >= config.Sequence.MinimumQualifyingLength;
        var entries = new List<RewardLedgerEntry>();
        int next = engine.Ledger.Count;
        void Add(string rewardType, long amount, string sourceType, string sourceId, string ruleId, bool guaranteed)
        {
            if (amount > 0)
            {
                entries.Add(new RewardLedgerEntry(string.Create(CultureInfo.InvariantCulture, $"{runId}:{next++:D4}"), rewardType, amount, sourceType, sourceId, ruleId, guaranteed));
            }
        }

        var bankBefore = WalletMath.Sum(progress.FrozenBank.Where(b => b.Amount > 0));
        IReadOnlyList<RewardAmount> paid = [];
        IReadOnlyList<RewardAmount> banked = [];
        var bankAfter = bankBefore;
        var drops = new List<LegacyDrop>();
        var rolls = new List<LuckyRoll>();
        var effects = LegacyItems.Effects(loadout, config);
        PerfectResult? perfect = null;
        if (progress.PerfectTarget is { } target && config.PerfectTopple is not null)
        {
            var evaluation = PerfectTargets.Evaluate(target, stones);
            perfect = new PerfectResult(target, evaluation.Satisfied, evaluation.Satisfied && qualifying, evaluation.Current, evaluation.Needed);
        }

        if (qualifying)
        {
            foreach (var amount in bankBefore)
            {
                Add(amount.RewardType, amount.Amount, LedgerSourceTypes.Frozen, "frozen", "frozen:payout", guaranteed: true);
            }

            paid = bankBefore;
            AddLegacyBonuses(config, engine, effects, variations, rolls, Add);
            drops.AddRange(Drops(stones, config, progress, variations));
            if (perfect is { Claimed: true })
            {
                foreach (var reward in perfect.Target.Rewards)
                {
                    Add(reward.RewardType, reward.Amount, LedgerSourceTypes.Perfect, perfect.Target.TargetId, "perfect:" + perfect.Target.TemplateId, guaranteed: true);
                }
            }

            AddMultiplier(config, engine, progress.MultiplierBonusBasisPoints, Add);
            (banked, bankAfter) = Bank(stones, config);
        }

        // Stone tiers strengthen every TOPPLE, qualifying or not; the level is the one the sequence was built at.
        int tierBonus = StoneTiers.BonusBasisPoints(config.Progression.StoneTiers, progress.Level);
        StoneTiers.Add(config, engine.Ledger, tierBonus, Add);

        var award = ChargeMath.Award(
            stones.Count,
            config.Sequence.MinimumQualifyingLength,
            engine.PaidCombos,
            engine.Reactions,
            config.Progression.Charge,
            perfect is { Claimed: true } ? perfect.Target.Charge : 0,
            drops.Sum(d => d.SurplusCharge));

        int levelAfter = Math.Max(progress.Level, ChargeMath.LevelFor(config.Progression, checked(progress.LifetimeCharge + award.Total)));
        int multiplierAfter = progress.MultiplierBonusBasisPoints;
        if (qualifying && config.Progression.Multiplier is { } multiplier && engine.PaidCombos.Count > 0)
        {
            // The cap of the level this TOPPLE reaches; the multiplier never decreases (spec 6.4).
            int cap = ChargeMath.MultiplierCap(config.Progression, levelAfter);
            multiplierAfter = Math.Max(multiplierAfter, (int)Math.Min(cap, (long)multiplierAfter + multiplier.StepBasisPoints));
        }

        // Every level this TOPPLE reaches pays once, here, together with the Charge that reaches it.
        var levelUp = LevelUps.Rewards(config.Progression.LevelUp, progress.Level, levelAfter);
        foreach (var reward in levelUp)
        {
            Add(reward.RewardType, reward.Amount, LedgerSourceTypes.LevelUp, LevelUps.SourceId, string.Create(CultureInfo.InvariantCulture, $"level-up:{progress.Level}-{levelAfter}"), guaranteed: true);
        }

        var loadoutAfter = LegacyItems.AutoEquip(progress.LegacyLoadout, drops, config.Legacy?.Slots ?? 0);
        var result = new ToppleProgress(
            award,
            progress.Level,
            levelAfter,
            progress.MultiplierBonusBasisPoints,
            multiplierAfter,
            loadout,
            drops,
            rolls,
            loadoutAfter,
            new FrozenChange(bankBefore, paid, banked, bankAfter),
            perfect,
            NextPerfectTarget: progress.PerfectTarget)
        {
            TierBonusBasisPoints = tierBonus,
            LevelUpRewards = levelUp,
            RefillTurns = levelAfter > progress.Level && config.Progression.LevelUp is { RefillTurns: true },
        };
        return new ProgressionStageResult(entries, result);
    }

    /// <summary>RewardBonus (guaranteed: a share of the sequence's base rewards, capped) and LuckyBonus (a positive roll).</summary>
    private static void AddLegacyBonuses(
        GameConfig config,
        ToppleEngineResult engine,
        IReadOnlyList<(LegacyItemDefinition Item, int Rank)> effects,
        IProgressionVariations variations,
        List<LuckyRoll> rolls,
        Action<string, long, string, string, string, bool> add)
    {
        foreach (var (item, rank) in effects)
        {
            var effect = item.Effect;
            if (effect.Kind == LegacyEffectKinds.RewardBonus && effect.RewardType is { } rewardType)
            {
                long baseAmount = engine.Ledger
                    .Where(e => e.SourceType == LedgerSourceTypes.Stone && e.RewardType == rewardType)
                    .Sum(e => e.Amount);
                long percent = LegacyItems.Scaled(effect.PercentPerRank ?? 0, item, rank, config);
                long bonus = (long)((Int128)baseAmount * percent / 100);
                add(rewardType, Math.Min(bonus, LegacyItems.Scaled(effect.CapPerRank ?? 0, item, rank, config)), LedgerSourceTypes.Legacy, item.Id, "legacy:" + item.Id, true);
            }
            else if (effect.Kind == LegacyEffectKinds.LuckyBonus && effect.MysteryPoolId is { } poolId && config.FindPool(poolId) is { } pool)
            {
                int chance = (int)Math.Min(100, LegacyItems.Scaled(effect.ChancePercentPerRank ?? 0, item, rank, config));
                if (variations.Lucky(item.Id, chance, pool) is not { } draw)
                {
                    continue;
                }

                bool won = draw.Roll < chance && draw.Outcome is not null;
                rolls.Add(new LuckyRoll(item.Id, chance, draw.Roll, won, won ? draw.Outcome!.Id : null));
                if (won)
                {
                    add(draw.Outcome!.RewardType, draw.Amount, LedgerSourceTypes.Legacy, item.Id, $"legacy:{item.Id}:{draw.Outcome.Id}", false);
                }
            }
        }
    }

    /// <summary>
    /// Each Legacy stone reveals one item: a new item, a rank up, or surplus Charge at the highest rank (v4); with Legacy
    /// cards a new card, or a copy that may complete the next level.
    /// </summary>
    private static List<LegacyDrop> Drops(IReadOnlyList<PlacedStone> stones, GameConfig config, ProgressSnapshot progress, IProgressionVariations variations)
    {
        var drops = new List<LegacyDrop>();
        if (config.Legacy is not { } rules)
        {
            return drops;
        }

        var owned = progress.Inventory
            .GroupBy(i => i.ItemId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.Rank).First(), StringComparer.Ordinal);
        foreach (var stone in stones.Where(LegacyItems.IsLegacy))
        {
            if (variations.LegacyDraw(stone, rules) is not { } entry || rules.FindItem(entry.ItemId) is not { } item)
            {
                continue;
            }

            var before = owned.GetValueOrDefault(item.Id) ?? new LegacyItemStack(item.Id, 0);
            var (rank, copies, surplus) = LegacyItems.Collect(rules, item, before.Rank, before.Copies);
            owned[item.Id] = new LegacyItemStack(item.Id, rank) { Copies = copies };
            drops.Add(new LegacyDrop(stone.InstanceId, stone.Position, item.Id, item.DisplayName, before.Rank, rank, surplus)
            {
                CopiesBefore = before.Copies,
                CopiesAfter = copies,
            });
        }

        return drops;
    }

    /// <summary>
    /// The multiplier's share of the sequence's own rewards of each eligible type: one guaranteed entry from the
    /// guaranteed part and one bonus entry, so the preview shows the guaranteed part exactly and the total is
    /// <c>floor(total x bonus / 10000)</c>.
    /// </summary>
    private static void AddMultiplier(GameConfig config, ToppleEngineResult engine, int basisPoints, Action<string, long, string, string, string, bool> add)
    {
        if (config.Progression.Multiplier is not { } rules || basisPoints <= 0)
        {
            return;
        }

        string ruleId = string.Create(CultureInfo.InvariantCulture, $"multiplier:{basisPoints}");
        foreach (string type in rules.EligibleRewardTypes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var own = engine.Ledger.Where(e => e.RewardType == type && SequenceSources.Contains(e.SourceType, StringComparer.Ordinal)).ToList();
            long guaranteedShare = Share(own.Where(e => e.IsGuaranteed).Sum(e => e.Amount), basisPoints);
            long totalShare = Share(own.Sum(e => e.Amount), basisPoints);
            add(type, guaranteedShare, LedgerSourceTypes.Multiplier, "multiplier", ruleId, true);
            add(type, totalShare - guaranteedShare, LedgerSourceTypes.Multiplier, "multiplier", ruleId, false);
        }
    }

    public static long Share(long amount, int basisPoints) => (long)((Int128)amount * basisPoints / 10_000);

    /// <summary>The bank a qualifying TOPPLE leaves: its Freeze stones' rewards, never above the cap.</summary>
    private static (IReadOnlyList<RewardAmount> Banked, IReadOnlyList<RewardAmount> BankAfter) Bank(IReadOnlyList<PlacedStone> stones, GameConfig config)
    {
        if (config.FindAbility(KnownAbilities.FreezeBank)?.Freeze is not { } rule)
        {
            return ([], []);
        }

        int freezes = stones.Count(s => string.Equals(s.VisibleAttributes.AbilityId, KnownAbilities.FreezeBank, StringComparison.Ordinal));
        if (freezes == 0)
        {
            return ([], []);
        }

        var banked = WalletMath.Sum(rule.Rewards.Select(r => new RewardAmount(r.RewardType, checked(r.Amount * freezes))));
        var after = banked
            .Select(b => new RewardAmount(b.RewardType, Math.Min(b.Amount, WalletMath.AmountOf(rule.BankCap, b.RewardType))))
            .Where(b => b.Amount > 0)
            .ToList();
        return (banked, after);
    }
}

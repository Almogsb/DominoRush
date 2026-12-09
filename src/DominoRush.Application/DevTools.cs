using System.Globalization;
using DominoRush.Domain;

namespace DominoRush.Application;

// Development sandbox only: these types are reachable solely through a server started with --dev.
// Every number is derived from the same rules the game uses (PlaceRules, ToppleResolver,
// TimelineBuilder), so the sandbox can never show odds the real draw does not have.

public sealed record DevRewardRange(string RewardType, long Minimum, long Maximum, double Average);

public sealed record DevStoneOdds(
    string Id,
    string DisplayName,
    string Rarity,
    int Weight,
    bool Enabled,
    int UnlockLevel,
    bool Eligible,
    string? IneligibleReason,
    double Probability,
    IReadOnlyList<RewardAmount> GuaranteedRewards,
    string? MysteryPoolId);

/// <summary>One possible result of a single PLACE, including what TOPPLE later resolves for it.</summary>
public sealed record DevPlaceOutcome(
    string StoneId,
    string? MysteryOutcomeId,
    double Probability,
    IReadOnlyList<RewardAmount> Guaranteed,
    DevRewardRange? Bonus);

public sealed record DevMysteryOutcomeOdds(
    string PoolId,
    string OutcomeId,
    string RewardType,
    long Minimum,
    long Maximum,
    double Average,
    double ShareOfPool,
    double ProbabilityPerPlace);

public sealed record DevExpectedReward(string RewardType, double Guaranteed, double Bonus, double Total);

public sealed record DevTurnEconomy(
    int RegenerationIntervalSeconds,
    double TurnsPerHour,
    double TurnsPerDay,
    int StartingTurns,
    int StartingCapacity,
    int? MaxCapacity,
    long SecondsToRefillFromEmpty);

public sealed record DevStoneChance(string StoneId, double Probability);

/// <param name="TimelineNormalMs">Server timeline length; the browser adds its camera reveal and finale.</param>
public sealed record DevLengthOutlook(
    int Length,
    bool IsQualifying,
    IReadOnlyList<DevExpectedReward> Expected,
    IReadOnlyList<DevStoneChance> AtLeastOne,
    long RegenerationSeconds,
    int StoneIntervalMs,
    int TimelineNormalMs,
    int TimelineFastMs);

public sealed record DevConfigAnalysis(
    string ConfigVersion,
    int PlayerLevel,
    DevTurnEconomy Turns,
    long TotalEligibleWeight,
    IReadOnlyList<DevStoneOdds> Stones,
    IReadOnlyList<DevPlaceOutcome> PlaceOutcomes,
    IReadOnlyList<DevMysteryOutcomeOdds> MysteryOutcomes,
    IReadOnlyList<DevExpectedReward> ExpectedPerPlace,
    int MinimumQualifyingLength,
    int MaxTechnicalLength,
    IReadOnlyList<DevLengthOutlook> Lengths,
    AnimationRules Animation)
{
    /// <summary>Combo rules in evaluation order (Collection, Streak, Interaction; then priority, id).</summary>
    public IReadOnlyList<ComboDefinition> ComboRules { get; init; } = [];

    /// <summary>Per sequence length, how often each combo triggers; simulated, see <see cref="DevOddsAnalyzer.ComboOutlook"/>.</summary>
    public IReadOnlyList<DevComboOutlook> ComboOutlook { get; init; } = [];

    /// <summary>Phase 4: which stones are drawable at each level, their exact chances and the Perfect targets possible there.</summary>
    public IReadOnlyList<DevLevelOdds> Levels { get; init; } = [];
}

/// <param name="LifetimeCharge">Lifetime Charge that reaches the level (0 for the starting level).</param>
/// <param name="PerfectTargets">Ids of the Perfect target templates a player of this level can be given.</param>
public sealed record DevLevelOdds(int Level, long LifetimeCharge, long TotalWeight, IReadOnlyList<DevStoneChance> Stones, IReadOnlyList<string> PerfectTargets);

public sealed record DevAverageReward(string RewardType, double Average);

/// <param name="ToppleShare">Share of topples with at least one achievement of the combo.</param>
public sealed record DevComboChance(string ComboId, string DisplayName, string Family, double ToppleShare, double AveragePerTopple, IReadOnlyList<DevAverageReward> AverageRewards);

public sealed record DevComboOutlook(int Length, int Topples, long Seed, IReadOnlyList<DevComboChance> Combos, IReadOnlyList<DevAverageReward> AverageComboRewards)
{
    /// <summary>Average reaction grants per topple of this length (Fire, Lightning and Chain together).</summary>
    public IReadOnlyList<DevAverageReward> AverageReactionRewards { get; init; } = [];

    public IReadOnlyList<DevReactionStats> Reactions { get; init; } = [];

    /// <summary>Share of sampled topples in which a safety cap stopped the reactions early.</summary>
    public double SafetyLimitShare { get; init; }
}

/// <summary>Exact odds and expectations of a configuration at its starting level.</summary>
public static class DevOddsAnalyzer
{
    private static readonly int[] OutlookLengths = [1, 5, 10, 25, 50, 100, 250, 500, 1000, 2000];
    private static readonly StoneAttributes TimingAttributes = new(string.Empty, string.Empty, string.Empty, false, [], null);

    public static DevConfigAnalysis Analyze(GameConfig config, int? playerLevel = null)
    {
        int level = playerLevel ?? config.Progression.StartingLevel;

        // The very list the draw uses, so eligibility rules cannot drift from the game.
        var eligible = PlaceRules.EligibleStones(config, level);
        long totalWeight = eligible.Sum(s => (long)s.Weight);
        var probability = eligible.ToDictionary(s => s.Id, s => (double)s.Weight / totalWeight, StringComparer.Ordinal);

        var stones = config.Stones
            .Select(s => new DevStoneOdds(
                s.Id,
                s.DisplayName,
                s.Rarity,
                s.Weight,
                s.Enabled,
                s.UnlockLevel,
                probability.ContainsKey(s.Id),
                IneligibleReason(s, level),
                probability.GetValueOrDefault(s.Id),
                s.BaseRewards,
                s.MysteryPoolId))
            .ToList();

        var placeOutcomes = new List<DevPlaceOutcome>();
        foreach (var stone in eligible)
        {
            double p = probability[stone.Id];
            if (stone.MysteryPoolId is { } poolId && config.FindPool(poolId) is { } pool)
            {
                long poolWeight = pool.Outcomes.Sum(o => (long)o.Weight);
                foreach (var outcome in pool.Outcomes)
                {
                    placeOutcomes.Add(new DevPlaceOutcome(stone.Id, outcome.Id, p * outcome.Weight / poolWeight, stone.BaseRewards, Range(outcome)));
                }
            }
            else
            {
                placeOutcomes.Add(new DevPlaceOutcome(stone.Id, null, p, stone.BaseRewards, null));
            }
        }

        placeOutcomes = placeOutcomes
            .OrderByDescending(o => o.Probability)
            .ThenBy(o => o.StoneId, StringComparer.Ordinal)
            .ThenBy(o => o.MysteryOutcomeId, StringComparer.Ordinal)
            .ToList();

        var mysteryOutcomes = new List<DevMysteryOutcomeOdds>();
        foreach (var pool in config.MysteryPools)
        {
            long poolWeight = pool.Outcomes.Sum(o => (long)o.Weight);
            double poolChance = eligible.Where(s => string.Equals(s.MysteryPoolId, pool.Id, StringComparison.Ordinal)).Sum(s => probability[s.Id]);
            foreach (var outcome in pool.Outcomes)
            {
                double share = (double)outcome.Weight / poolWeight;
                mysteryOutcomes.Add(new DevMysteryOutcomeOdds(
                    pool.Id, outcome.Id, outcome.RewardType, outcome.MinimumValue, outcome.MaximumValue, Average(outcome), share, poolChance * share));
            }
        }

        var perPlace = config.RewardTypes
            .Select(type =>
            {
                double guaranteed = 0;
                double bonus = 0;
                foreach (var stone in eligible)
                {
                    double p = probability[stone.Id];
                    guaranteed += p * WalletMath.AmountOf(stone.BaseRewards, type.Id);
                    if (stone.MysteryPoolId is { } poolId && config.FindPool(poolId) is { } pool)
                    {
                        long poolWeight = pool.Outcomes.Sum(o => (long)o.Weight);
                        bonus += p * pool.Outcomes
                            .Where(o => string.Equals(o.RewardType, type.Id, StringComparison.Ordinal))
                            .Sum(o => (double)o.Weight / poolWeight * Average(o));
                    }
                }

                return new DevExpectedReward(type.Id, guaranteed, bonus, guaranteed + bonus);
            })
            .ToList();

        var turns = config.Turns;
        int interval = turns.RegenerationIntervalSeconds;
        var economy = new DevTurnEconomy(
            interval,
            3600.0 / interval,
            86400.0 / interval,
            turns.StartingTurns,
            turns.StartingCapacity,
            turns.MaxCapacity,
            (long)turns.StartingCapacity * interval);

        var lengths = OutlookLengths
            .Append(config.Sequence.MinimumQualifyingLength)
            .Append(config.Sequence.MaxTechnicalLength)
            .Where(l => l >= 1 && l <= config.Sequence.MaxTechnicalLength)
            .Distinct()
            .Order()
            .Select(length => Outlook(config, length, eligible, probability, perPlace))
            .ToList();

        return new DevConfigAnalysis(
            config.ConfigVersion,
            level,
            economy,
            totalWeight,
            stones,
            placeOutcomes,
            mysteryOutcomes,
            perPlace,
            config.Sequence.MinimumQualifyingLength,
            config.Sequence.MaxTechnicalLength,
            lengths,
            config.Animation)
        {
            ComboRules = ComboFamilies.All
                .SelectMany(f => config.Combos.Where(c => c.Family == f).OrderBy(c => c.Priority).ThenBy(c => c.Id, StringComparer.Ordinal))
                .ToList(),
            Levels = LevelOdds(config),
        };
    }

    /// <summary>
    /// The draw at every level from the starting level to the last one that changes it (<see cref="ChargeMath.ContentLevel"/>;
    /// endless levels above it draw the same), from <see cref="PlaceRules.DrawWeights"/> (no Legacy loadout), so the
    /// panel shows exactly what a player of each level draws.
    /// </summary>
    public static IReadOnlyList<DevLevelOdds> LevelOdds(GameConfig config)
    {
        var rules = config.Progression;
        var levels = new List<DevLevelOdds>();
        int last = Math.Min(ChargeMath.MaxLevel(rules), ChargeMath.ContentLevel(config));
        for (int level = rules.StartingLevel; level <= last; level++)
        {
            var weights = PlaceRules.DrawWeights(config, level);
            long total = weights.Sum(w => (long)w.Weight);
            int current = level;
            levels.Add(new DevLevelOdds(
                level,
                ChargeMath.ThresholdOf(rules, level) ?? 0,
                total,
                weights.Select(w => new DevStoneChance(w.Stone.Id, total == 0 ? 0 : (double)w.Weight / total)).ToList(),
                config.PerfectTopple?.Targets.Where(t => PerfectTargets.IsFeasible(t, config, current)).Select(t => t.Id).ToList() ?? []));
        }

        return levels;
    }

    /// <summary>
    /// How often each combo and reaction triggers per sequence length. Both depend on the order of the stones, so
    /// this is measured with the real rules (<see cref="DevSimulator"/>) on a bounded, seeded sample per length.
    /// </summary>
    public static IReadOnlyList<DevComboOutlook> ComboOutlook(GameConfig config, IRandomStreamFactory random, long seed, int stonesPerLength = 1500)
    {
        if (config.Combos.Count == 0 && !config.Stones.Any(s => s.Enabled && KnownAbilities.IsReaction(s.AbilityId)))
        {
            return [];
        }

        // Every combo and reaction needs at least two stones. Up to 100 stones: longer sequences reach nearly every
        // combo, and the outlook is recomputed while editing.
        return OutlookLengths
            .Append(config.Sequence.MinimumQualifyingLength)
            .Where(l => l >= 2 && l <= Math.Min(100, config.Sequence.MaxTechnicalLength))
            .Distinct()
            .Order()
            .Select(length =>
            {
                int topples = Math.Clamp(stonesPerLength / length, 20, 300);
                var result = DevSimulator.Run(config, new DevSimulationRequest(topples, length, seed), random);
                return new DevComboOutlook(length, topples, seed, result.Combos, result.ComboRewardsPerTopple)
                {
                    AverageReactionRewards = result.ReactionRewardsPerTopple,
                    Reactions = result.Reactions,
                    SafetyLimitShare = (double)result.SafetyLimitTopples / topples,
                };
            })
            .ToList();
    }

    private static DevLengthOutlook Outlook(
        GameConfig config,
        int length,
        IReadOnlyList<StoneDefinition> eligible,
        IReadOnlyDictionary<string, double> probability,
        IReadOnlyList<DevExpectedReward> perPlace)
    {
        // The real timeline builder decides the pacing; reward events never extend a timeline.
        var stones = Enumerable.Range(0, length)
            .Select(i => new PlacedStone(
                string.Create(CultureInfo.InvariantCulture, $"timing.{i}"), string.Empty, i, DateTimeOffset.UnixEpoch, string.Empty, string.Empty, TimingAttributes, null))
            .ToList();
        var timeline = TimelineBuilder.Build(stones, [], [], [], [], config.Animation);

        return new DevLengthOutlook(
            length,
            length >= config.Sequence.MinimumQualifyingLength,
            perPlace.Select(e => new DevExpectedReward(e.RewardType, e.Guaranteed * length, e.Bonus * length, e.Total * length)).ToList(),
            eligible.Select(s => new DevStoneChance(s.Id, 1 - Math.Pow(1 - probability[s.Id], length))).ToList(),
            (long)length * config.Turns.RegenerationIntervalSeconds,
            timeline.StoneIntervalMs,
            timeline.NormalDurationMs,
            (int)Math.Round(timeline.NormalDurationMs * config.Animation.FastSpeedFactor));
    }

    private static string? IneligibleReason(StoneDefinition stone, int level)
    {
        if (!stone.Enabled)
        {
            return "Disabled";
        }

        if (stone.UnlockLevel > level)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Unlocks at level {stone.UnlockLevel}");
        }

        return KnownAbilities.IsImplemented(stone.AbilityId) ? null : $"Ability '{stone.AbilityId}' is not implemented by this build";
    }

    // NextInt64Inclusive is uniform over [minimum, maximum].
    private static double Average(MysteryOutcome outcome) => (outcome.MinimumValue + outcome.MaximumValue) / 2.0;

    private static DevRewardRange Range(MysteryOutcome outcome) =>
        new(outcome.RewardType, outcome.MinimumValue, outcome.MaximumValue, Average(outcome));
}

public sealed record DevSimulationRequest(int Topples, int StonesPerTopple, long Seed)
{
    /// <summary>Level of the simulated player (Phase 4 unlocks); null is the config's starting level.</summary>
    public int? Level { get; init; }
}

public sealed record DevStoneFrequency(string StoneId, long Count, double Observed, double Expected);

public sealed record DevMysteryFrequency(
    string PoolId,
    string OutcomeId,
    string RewardType,
    long Count,
    double ObservedShare,
    double ExpectedShare,
    long MinimumSeen,
    long MaximumSeen,
    double AverageSeen);

public sealed record DevRewardDistribution(
    string RewardType,
    double Average,
    double ExpectedAverage,
    long Minimum,
    long P10,
    long Median,
    long P90,
    long Maximum);

public sealed record DevSimulationResult(
    int Topples,
    int StonesPerTopple,
    long Seed,
    long StonesPlaced,
    int QualifyingTopples,
    bool SafetyLimitReached,
    IReadOnlyList<DevStoneFrequency> Stones,
    IReadOnlyList<DevMysteryFrequency> MysteryOutcomes,
    IReadOnlyList<DevRewardDistribution> RewardsPerTopple)
{
    public IReadOnlyList<DevComboChance> Combos { get; init; } = [];

    /// <summary>Average combo grants per topple (already included in <see cref="RewardsPerTopple"/>).</summary>
    public IReadOnlyList<DevAverageReward> ComboRewardsPerTopple { get; init; } = [];

    public DevWildStats Wilds { get; init; } = new(0, 0, []);

    /// <summary>Per reaction ability: how often it fires and what it adds (Phase 3).</summary>
    public IReadOnlyList<DevReactionStats> Reactions { get; init; } = [];

    /// <summary>Average reaction grants per topple (already included in <see cref="RewardsPerTopple"/>).</summary>
    public IReadOnlyList<DevAverageReward> ReactionRewardsPerTopple { get; init; } = [];

    /// <summary>Deepest reaction seen (1 = a firing on the stone's own fall; deeper ones come from Chain replays).</summary>
    public int MaxReactionDepth { get; init; }

    /// <summary>Topples in which a safety cap stopped the reactions early.</summary>
    public int SafetyLimitTopples { get; init; }

    /// <summary>Phase 4 progression per topple of a new player at the simulated level; null without progression.</summary>
    public DevProgressionStats? Progression { get; init; }
}

/// <param name="PerfectClaimShare">Share of topples that met a freshly drawn Perfect target.</param>
/// <param name="MultiplierStepShare">Share of topples that would raise the Topple Multiplier (qualifying, with a combo).</param>
/// <param name="FrozenBanked">Average bonus the topple's Freeze stones leave in the bank for the next qualifying TOPPLE, after the bank cap.</param>
public sealed record DevProgressionStats(
    int Level,
    double ChargePerTopple,
    long MinCharge,
    long MedianCharge,
    long MaxCharge,
    double PerfectClaimShare,
    double MultiplierStepShare,
    double LegacyDropsPerTopple,
    IReadOnlyList<DevAverageReward> FrozenBanked);

/// <param name="ToppleShare">Share of topples in which the ability fired at least once.</param>
public sealed record DevReactionStats(
    string AbilityId,
    double ToppleShare,
    double FiringsPerTopple,
    double EffectsPerTopple,
    IReadOnlyList<DevAverageReward> AverageRewards);

public sealed record DevAssignedCount(string StoneId, long Count);

/// <param name="Matched">Wild stones that counted as a stone type; the rest completed nothing.</param>
public sealed record DevWildStats(long WildStones, long Matched, IReadOnlyList<DevAssignedCount> CountedAs);

/// <summary>
/// Builds and topples sequences in memory with the real PLACE draw and TOPPLE resolver. The caller
/// supplies a seeded stream factory, so a seed always reproduces the same report; nothing is persisted.
/// </summary>
public static class DevSimulator
{
    public const int MaxTopples = 10_000;
    public const long MaxTotalStones = 100_000;
    private const string PlayerId = "player_sim";

    // A fixed instant: simulated wallets never regenerate, and no clock is read.
    private static readonly DateTimeOffset Instant = DateTimeOffset.UnixEpoch;

    public static GameError? CheckRequest(GameConfig config, DevSimulationRequest request)
    {
        if (request.Topples < 1 || request.Topples > MaxTopples)
        {
            return GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"topples must be between 1 and {MaxTopples}."));
        }

        if (request.StonesPerTopple < 1 || request.StonesPerTopple > config.Sequence.MaxTechnicalLength)
        {
            return GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"stonesPerTopple must be between 1 and maxTechnicalLength ({config.Sequence.MaxTechnicalLength})."));
        }

        if (request.Level is { } level && (level < config.Progression.StartingLevel || level > ChargeMath.MaxLevel(config.Progression)))
        {
            return GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"level must be between {config.Progression.StartingLevel} and {ChargeMath.MaxLevel(config.Progression)}."));
        }

        return (long)request.Topples * request.StonesPerTopple > MaxTotalStones
            ? GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"topples x stonesPerTopple must not exceed {MaxTotalStones}."))
            : null;
    }

    public static DevSimulationResult Run(GameConfig config, DevSimulationRequest request, IRandomStreamFactory random)
    {
        if (CheckRequest(config, request) is { } error)
        {
            throw new ArgumentException(error.Message, nameof(request));
        }

        int level = request.Level ?? config.Progression.StartingLevel;
        var analysis = DevOddsAnalyzer.Analyze(config, level);
        bool progression = ProgressionStage.IsActive(config);
        var charges = new long[request.Topples];
        int perfectClaims = 0;
        int multiplierSteps = 0;
        long legacyDrops = 0;
        var frozenBanked = new Dictionary<string, long>(StringComparer.Ordinal);
        var stoneCounts = new Dictionary<string, long>(StringComparer.Ordinal);
        var mysteries = new Dictionary<(string Pool, string Outcome), List<long>>();
        var totals = config.RewardTypes.ToDictionary(t => t.Id, _ => new long[request.Topples], StringComparer.Ordinal);
        var comboTallies = config.Combos.ToDictionary(c => c.Id, _ => new ComboTally(), StringComparer.Ordinal);
        var wildCountedAs = new Dictionary<string, long>(StringComparer.Ordinal);
        var reactionTallies = new Dictionary<string, ReactionTally>(StringComparer.Ordinal);
        var reactionRewards = new Dictionary<string, long>(StringComparer.Ordinal);
        long wildStones = 0;
        int qualifying = 0;
        int maxDepth = 0;
        int safetyTopples = 0;
        bool safetyLimitReached = false;

        for (int t = 0; t < request.Topples; t++)
        {
            string sequenceId = string.Create(CultureInfo.InvariantCulture, $"seq_sim_{t:D6}");
            var created = PlayerFactory.Create(PlayerId, sequenceId, config, Instant);
            var state = created with
            {
                TurnWallet = new TurnWallet(request.StonesPerTopple, request.StonesPerTopple, config.Turns.RegenerationIntervalSeconds, Instant),
                Progression = created.Progression with { Level = level, PerfectGeneration = t },
            };

            // Every simulated topple is a new player of the level with its own Perfect target (generation t).
            state = PerfectTargets.Ensure(state, config, random);

            for (int i = 0; i < request.StonesPerTopple; i++)
            {
                var placed = PlaceRules.Place(state, config, Instant, string.Create(CultureInfo.InvariantCulture, $"sim-{t}-{i}"), random);
                if (!placed.IsSuccess)
                {
                    throw new InvalidOperationException($"Simulated PLACE failed: {placed.Error.Message}");
                }

                state = placed.Value.State;
                stoneCounts[placed.Value.Stone.DefinitionId] = stoneCounts.GetValueOrDefault(placed.Value.Stone.DefinitionId) + 1;
            }

            string runId = string.Create(CultureInfo.InvariantCulture, $"run_sim_{t:D6}");
            var snapshot = new ToppleSnapshot(PlayerId, state.Revision, state.ActiveSequence) { Progress = ProgressSnapshot.Of(state, config), Battle = BattleSnapshot.Of(state, config) };
            var outcome = ToppleResolver.Resolve(snapshot, config, runId, random);
            if (outcome.Progress is { } p)
            {
                charges[t] = p.Charge.Total;
                perfectClaims += p.Perfect is { Claimed: true } ? 1 : 0;
                multiplierSteps += p.Charge.Qualifying && outcome.ComboAchievements.Count > 0 ? 1 : 0;
                legacyDrops += p.LegacyDrops.Count;

                // What the bank keeps for the next qualifying TOPPLE: this TOPPLE's deposit after the cap (Banked is before it).
                if (p.Frozen.Banked.Count > 0)
                {
                    foreach (var amount in p.Frozen.BankAfter)
                    {
                        frozenBanked[amount.RewardType] = frozenBanked.GetValueOrDefault(amount.RewardType) + amount.Amount;
                    }
                }
            }

            foreach (var resolution in outcome.MysteryResolutions)
            {
                var key = (resolution.PoolId, resolution.OutcomeId);
                if (!mysteries.TryGetValue(key, out var amounts))
                {
                    mysteries[key] = amounts = [];
                }

                amounts.Add(resolution.Amount);
            }

            foreach (var (rewardType, perTopple) in totals)
            {
                perTopple[t] = WalletMath.AmountOf(outcome.Totals, rewardType);
            }

            foreach (var group in outcome.ComboAchievements.GroupBy(a => a.ComboId, StringComparer.Ordinal))
            {
                var tally = comboTallies[group.Key];
                tally.Topples++;
                tally.Achievements += group.Count();
                foreach (var reward in group.SelectMany(a => a.Rewards))
                {
                    tally.Rewards[reward.RewardType] = tally.Rewards.GetValueOrDefault(reward.RewardType) + reward.Amount;
                }
            }

            foreach (var wild in outcome.WildAssignments)
            {
                wildStones++;
                if (wild.StoneId is { } countedAs)
                {
                    wildCountedAs[countedAs] = wildCountedAs.GetValueOrDefault(countedAs) + 1;
                }
            }

            TallyReactions(outcome, reactionTallies, reactionRewards);
            maxDepth = Math.Max(maxDepth, outcome.Reactions.Select(r => r.Depth).DefaultIfEmpty(0).Max());
            safetyTopples += outcome.SafetyLimitReached ? 1 : 0;
            qualifying += outcome.IsQualifying ? 1 : 0;
            safetyLimitReached |= outcome.SafetyLimitReached;
        }

        long stonesPlaced = (long)request.Topples * request.StonesPerTopple;
        var stones = analysis.Stones
            .Where(s => s.Eligible || stoneCounts.ContainsKey(s.Id))
            .Select(s =>
            {
                long count = stoneCounts.GetValueOrDefault(s.Id);
                return new DevStoneFrequency(s.Id, count, (double)count / stonesPlaced, s.Probability);
            })
            .ToList();

        var mysteryFrequencies = analysis.MysteryOutcomes
            .Where(o => o.ProbabilityPerPlace > 0)
            .Select(o =>
            {
                var amounts = mysteries.GetValueOrDefault((o.PoolId, o.OutcomeId)) ?? [];
                long poolResolutions = mysteries.Where(m => string.Equals(m.Key.Pool, o.PoolId, StringComparison.Ordinal)).Sum(m => (long)m.Value.Count);
                return new DevMysteryFrequency(
                    o.PoolId,
                    o.OutcomeId,
                    o.RewardType,
                    amounts.Count,
                    poolResolutions == 0 ? 0 : (double)amounts.Count / poolResolutions,
                    o.ShareOfPool,
                    amounts.Count == 0 ? 0 : amounts.Min(),
                    amounts.Count == 0 ? 0 : amounts.Max(),
                    amounts.Count == 0 ? 0 : amounts.Average());
            })
            .ToList();

        var rewards = analysis.ExpectedPerPlace
            .Select(expected =>
            {
                var sorted = totals[expected.RewardType].Order().ToArray();
                return new DevRewardDistribution(
                    expected.RewardType,
                    sorted.Average(),
                    expected.Total * request.StonesPerTopple,
                    sorted[0],
                    NearestRank(sorted, 10),
                    NearestRank(sorted, 50),
                    NearestRank(sorted, 90),
                    sorted[^1]);
            })
            .ToList();

        var comboChances = analysis.ComboRules
            .Select(rule =>
            {
                var tally = comboTallies[rule.Id];
                return new DevComboChance(
                    rule.Id,
                    rule.DisplayName,
                    rule.Family,
                    (double)tally.Topples / request.Topples,
                    (double)tally.Achievements / request.Topples,
                    tally.Rewards.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => new DevAverageReward(r.Key, (double)r.Value / request.Topples)).ToList());
            })
            .ToList();
        var comboRewards = config.RewardTypes
            .Select(type => new DevAverageReward(type.Id, comboTallies.Values.Sum(t => (double)t.Rewards.GetValueOrDefault(type.Id)) / request.Topples))
            .ToList();
        var wilds = new DevWildStats(
            wildStones,
            wildCountedAs.Values.Sum(),
            wildCountedAs.OrderBy(w => w.Key, StringComparer.Ordinal).Select(w => new DevAssignedCount(w.Key, w.Value)).ToList());

        return new DevSimulationResult(
            request.Topples, request.StonesPerTopple, request.Seed, stonesPlaced, qualifying, safetyLimitReached, stones, mysteryFrequencies, rewards)
        {
            Combos = comboChances,
            ComboRewardsPerTopple = comboRewards,
            Wilds = wilds,
            Reactions = config.Abilities
                .Where(a => KnownAbilities.IsReaction(a.Id) && config.Stones.Any(s => s.Enabled && s.AbilityId == a.Id))
                .Select(a =>
                {
                    var tally = reactionTallies.GetValueOrDefault(a.Id) ?? new ReactionTally();
                    return new DevReactionStats(
                        a.Id,
                        (double)tally.Topples / request.Topples,
                        (double)tally.Firings / request.Topples,
                        (double)tally.Effects / request.Topples,
                        tally.Rewards.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => new DevAverageReward(r.Key, (double)r.Value / request.Topples)).ToList());
                })
                .ToList(),
            ReactionRewardsPerTopple = config.RewardTypes
                .Select(type => new DevAverageReward(type.Id, (double)reactionRewards.GetValueOrDefault(type.Id) / request.Topples))
                .ToList(),
            MaxReactionDepth = maxDepth,
            SafetyLimitTopples = safetyTopples,
            Progression = progression ? ProgressionStats(level, charges, perfectClaims, multiplierSteps, legacyDrops, frozenBanked, request.Topples) : null,
        };
    }

    private static DevProgressionStats ProgressionStats(
        int level, long[] charges, int perfectClaims, int multiplierSteps, long legacyDrops, Dictionary<string, long> frozenBanked, int topples)
    {
        var sorted = charges.Order().ToArray();
        return new DevProgressionStats(
            level,
            sorted.Average(),
            sorted[0],
            NearestRank(sorted, 50),
            sorted[^1],
            (double)perfectClaims / topples,
            (double)multiplierSteps / topples,
            (double)legacyDrops / topples,
            frozenBanked.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => new DevAverageReward(f.Key, (double)f.Value / topples)).ToList());
    }

    /// <summary>Attributes every reaction grant to the ability of the firing whose effect granted it.</summary>
    private static void TallyReactions(ToppleOutcome outcome, Dictionary<string, ReactionTally> tallies, Dictionary<string, long> totals)
    {
        var abilityOfEffect = new Dictionary<int, string>();
        foreach (var group in outcome.Reactions.GroupBy(r => r.AbilityId, StringComparer.Ordinal))
        {
            if (!tallies.TryGetValue(group.Key, out var tally))
            {
                tallies[group.Key] = tally = new ReactionTally();
            }

            tally.Topples++;
            tally.Firings += group.Count();
            foreach (var burst in group)
            {
                tally.Effects += burst.Events.Count;
                foreach (int sequence in burst.Events)
                {
                    abilityOfEffect[sequence] = group.Key;
                }
            }
        }

        foreach (var entry in outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Reaction))
        {
            if (ToppleEngine.TryParseReactionRuleId(entry.RuleId, out int sequence) && abilityOfEffect.TryGetValue(sequence, out string? abilityId))
            {
                var rewards = tallies[abilityId].Rewards;
                rewards[entry.RewardType] = rewards.GetValueOrDefault(entry.RewardType) + entry.Amount;
                totals[entry.RewardType] = totals.GetValueOrDefault(entry.RewardType) + entry.Amount;
            }
        }
    }

    private static long NearestRank(long[] sorted, int percentile) =>
        sorted[Math.Clamp((int)Math.Ceiling(percentile / 100.0 * sorted.Length) - 1, 0, sorted.Length - 1)];

    private sealed class ReactionTally
    {
        public int Topples { get; set; }

        public long Firings { get; set; }

        public long Effects { get; set; }

        public Dictionary<string, long> Rewards { get; } = new(StringComparer.Ordinal);
    }

    private sealed class ComboTally
    {
        public int Topples { get; set; }

        public long Achievements { get; set; }

        public Dictionary<string, long> Rewards { get; } = new(StringComparer.Ordinal);
    }
}

public sealed record DevPlayerView(
    long Revision,
    string ConfigVersion,
    int Level,
    TurnWalletView TurnWallet,
    int SequenceLength,
    IReadOnlyList<RewardAmount> Wallet,
    int ToppleCount)
{
    /// <summary>Phase 4 progression of the dev player under the dev config.</summary>
    public ProgressionView? Progression { get; init; }
}

public sealed record DevStoneCount(string StoneId, int Count);

public sealed record DevPlaceManyResponse(DevPlayerView Player, int Requested, int Placed, string? StoppedBy, IReadOnlyList<DevStoneCount> PlacedStones);

/// <summary>
/// Shortcuts for testing the dev sandbox player. Every mutation is revision checked, so a double click
/// or a blind retry is refused with 409 and can never apply twice. They are not intents of the game
/// and are therefore not recorded in the idempotency log.
/// </summary>
public sealed class DevPlayerTools(GameContext context)
{
    public async Task<GameResult<DevPlayerView>> GetAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        return document is null ? GameErrors.PlayerNotFound() : GameResult<DevPlayerView>.Ok(View(document.State));
    }

    /// <summary>Fills the turn wallet to capacity; the regeneration anchor keeps its whole-interval rhythm.</summary>
    public async Task<GameResult<DevPlayerView>> RefillTurnsAsync(string playerId, long expectedRevision, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var (document, error) = await LoadAtRevisionAsync(playerId, expectedRevision, cancellationToken);
        if (document is null)
        {
            return error!;
        }

        var wallet = TurnMath.Regenerate(document.State.TurnWallet, context.Clock.UtcNow);
        var state = document.State with { Revision = document.State.Revision + 1, TurnWallet = wallet with { Current = wallet.Capacity } };
        InvariantGuard.Ensure(state);
        await context.Repository.SaveAsync(document with { State = state }, document.State.Revision, cancellationToken);
        return GameResult<DevPlayerView>.Ok(View(state));
    }

    /// <summary>Adds turns to the dev wallet; raises capacity when the grant exceeds it.</summary>
    public async Task<GameResult<DevPlayerView>> GrantTurnsAsync(string playerId, long expectedRevision, int amount, CancellationToken cancellationToken)
    {
        if (amount < 1 || amount > 10_000_000)
        {
            return GameErrors.Validation("amount must be between 1 and 10000000.");
        }

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var (document, error) = await LoadAtRevisionAsync(playerId, expectedRevision, cancellationToken);
        if (document is null)
        {
            return error!;
        }

        var wallet = TurnMath.Regenerate(document.State.TurnWallet, context.Clock.UtcNow);
        int current = (int)Math.Min(int.MaxValue, (long)wallet.Current + amount);
        int capacity = Math.Max(wallet.Capacity, current);
        var state = document.State with
        {
            Revision = document.State.Revision + 1,
            TurnWallet = wallet with { Current = current, Capacity = capacity },
        };
        InvariantGuard.Ensure(state);
        await context.Repository.SaveAsync(document with { State = state }, document.State.Revision, cancellationToken);
        return GameResult<DevPlayerView>.Ok(View(state));
    }

    /// <summary>
    /// Runs the real PLACE rule up to <paramref name="count"/> times in one unit of work: each stone costs a
    /// turn and is drawn from its position's random context, exactly as a clicked PLACE would be.
    /// </summary>
    public async Task<GameResult<DevPlaceManyResponse>> PlaceManyAsync(string playerId, long expectedRevision, int count, CancellationToken cancellationToken)
    {
        if (count < 1 || count > GameConfigValidator.MaxAllowedSequenceLength)
        {
            return GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"count must be between 1 and {GameConfigValidator.MaxAllowedSequenceLength}."));
        }

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var (document, error) = await LoadAtRevisionAsync(playerId, expectedRevision, cancellationToken);
        if (document is null)
        {
            return error!;
        }

        var state = document.State;
        var sequence = state.ActiveSequence;
        var config = await SequenceConfigs.ForAsync(context, sequence, cancellationToken);
        if (config is null)
        {
            return GameErrors.ConfigVersionUnavailable(sequence.ConfigVersion);
        }

        var now = context.Clock.UtcNow;
        var placedStones = new Dictionary<string, int>(StringComparer.Ordinal);
        int placed = 0;
        GameError? stop = null;
        while (placed < count)
        {
            var result = PlaceRules.Place(state, config, now, string.Create(CultureInfo.InvariantCulture, $"dev-place-{state.Revision + 1}"), context.Random);
            if (!result.IsSuccess)
            {
                stop = result.Error;
                break;
            }

            state = result.Value.State;
            placedStones[result.Value.Stone.DefinitionId] = placedStones.GetValueOrDefault(result.Value.Stone.DefinitionId) + 1;
            placed++;
        }

        if (placed == 0)
        {
            // Same contract as PLACE: a rejection changes and stores nothing.
            return stop!;
        }

        state = state with { ActiveSequence = await SequenceConfigs.StampAsync(context, state.ActiveSequence, config, cancellationToken) };
        InvariantGuard.Ensure(state);
        await context.Repository.SaveAsync(document with { State = state }, document.State.Revision, cancellationToken);
        var counts = placedStones.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new DevStoneCount(p.Key, p.Value)).ToList();
        return GameResult<DevPlaceManyResponse>.Ok(new DevPlaceManyResponse(View(state), count, placed, stop?.Code.ToString(), counts));
    }

    /// <param name="expectedRevision">Null only for the server's own start-up reset.</param>
    public async Task<GameResult<DevPlayerView>> ResetAsync(string playerId, long? expectedRevision, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        if (expectedRevision is { } expected && expected != document.State.Revision)
        {
            return GameErrors.RevisionConflict(document.State.Revision);
        }

        return GameResult<DevPlayerView>.Ok(await SaveFreshAsync(document, cancellationToken));
    }

    /// <summary>
    /// Runs <paramref name="install"/>, which replaces the active configuration, and resets the player in the
    /// same locked unit of work. No PLACE or TOPPLE can interleave, so no sequence ever spans two configurations.
    /// </summary>
    public async Task<GameResult<DevPlayerView>> InstallConfigAndResetAsync(string playerId, long expectedRevision, Action install, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var (document, error) = await LoadAtRevisionAsync(playerId, expectedRevision, cancellationToken);
        if (document is null)
        {
            return error!;
        }

        install();
        return GameResult<DevPlayerView>.Ok(await SaveFreshAsync(document, cancellationToken));
    }

    /// <summary>
    /// A new player state from the active configuration with the same player id. The revision keeps rising,
    /// so a tab or retry that still holds the old revision gets a conflict instead of acting on new state.
    /// Old runs become orphans: they are no longer in the history and are never served.
    /// </summary>
    private async Task<DevPlayerView> SaveFreshAsync(PlayerDocument document, CancellationToken cancellationToken)
    {
        var old = document.State;
        var fresh = PlayerFactory.Create(old.PlayerId, context.Ids.NewId("seq"), context.Configs.Active, context.Clock.UtcNow) with
        {
            Revision = old.Revision + 1,
        };
        fresh = PerfectTargets.Ensure(fresh, context.Configs.Active, context.Random);
        InvariantGuard.Ensure(fresh);
        await context.Repository.SaveAsync(new PlayerDocument(PlayerDocument.CurrentSchemaVersion, fresh, []), old.Revision, cancellationToken);
        return View(fresh);
    }

    private async Task<(PlayerDocument? Document, GameError? Error)> LoadAtRevisionAsync(string playerId, long expectedRevision, CancellationToken cancellationToken)
    {
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return (null, GameErrors.PlayerNotFound());
        }

        return document.State.Revision == expectedRevision
            ? (document, null)
            : (null, GameErrors.RevisionConflict(document.State.Revision));
    }

    private DevPlayerView View(PlayerState state) =>
        new(
            state.Revision,
            state.ActiveSequence.ConfigVersion ?? context.Configs.Active.ConfigVersion,
            state.Progression.Level,
            ViewMapper.ToView(TurnMath.Regenerate(state.TurnWallet, context.Clock.UtcNow)),
            state.ActiveSequence.Stones.Count,
            state.Wallet,
            state.ToppleHistory.Count)
        {
            Progression = ViewMapper.ToProgressionView(state, context.Configs.Active),
        };

    public const long MaxGrantedCharge = 1_000_000;

    /// <summary>
    /// Adds Charge as if a TOPPLE had earned it (balance and lifetime), so the level follows the configured thresholds.
    /// A development tool: it never touches the wallet and is audited as kind Other.
    /// </summary>
    public Task<GameResult<DevPlayerView>> GrantChargeAsync(string playerId, long expectedRevision, long amount, CancellationToken cancellationToken)
    {
        if (amount < 1 || amount > MaxGrantedCharge)
        {
            return Task.FromResult<GameResult<DevPlayerView>>(GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"amount must be between 1 and {MaxGrantedCharge}.")));
        }

        return MutateAsync(playerId, expectedRevision, (state, active) =>
        {
            var p = state.Progression;
            long lifetime = checked(p.LifetimeCharge + amount);
            return state with
            {
                Progression = p with
                {
                    Charge = checked(p.Charge + amount),
                    LifetimeCharge = lifetime,
                    Level = Math.Max(p.Level, ChargeMath.LevelFor(active.Progression, lifetime)),
                },
            };
        }, cancellationToken);
    }

    /// <summary>Sets the level to test the draw of any level; the next TOPPLE raises it back to what lifetime Charge reaches.</summary>
    public Task<GameResult<DevPlayerView>> SetLevelAsync(string playerId, long expectedRevision, int level, CancellationToken cancellationToken)
    {
        var rules = context.Configs.Active.Progression;
        if (level < rules.StartingLevel || level > ChargeMath.MaxLevel(rules))
        {
            return Task.FromResult<GameResult<DevPlayerView>>(GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"level must be between {rules.StartingLevel} and {ChargeMath.MaxLevel(rules)}.")));
        }

        return MutateAsync(playerId, expectedRevision, (state, _) => state with { Progression = state.Progression with { Level = level } }, cancellationToken);
    }

    /// <summary>Gives one rank of a Legacy item of the dev config (never above its highest rank).</summary>
    public Task<GameResult<DevPlayerView>> GiveLegacyItemAsync(string playerId, long expectedRevision, string itemId, CancellationToken cancellationToken)
    {
        if (context.Configs.Active.Legacy?.FindItem(itemId) is not { } item)
        {
            return Task.FromResult<GameResult<DevPlayerView>>(GameErrors.Validation("itemId must name a Legacy item of the dev config."));
        }

        return MutateAsync(playerId, expectedRevision, (state, active) =>
        {
            // The same rule as a revealed Legacy stone: a rank (or card copy) up; never surplus Charge here.
            var owned = state.Inventory.FirstOrDefault(i => string.Equals(i.ItemId, item.Id, StringComparison.Ordinal));
            var (rank, copies, _) = active.Legacy is { } rules
                ? LegacyItems.Collect(rules, item, owned?.Rank ?? 0, owned?.Copies ?? 0)
                : (Math.Min(item.MaxRank, (owned?.Rank ?? 0) + 1), 0, 0);
            var drop = new LegacyDrop("dev", 0, item.Id, item.DisplayName, owned?.Rank ?? 0, rank, 0) { CopiesBefore = owned?.Copies ?? 0, CopiesAfter = copies };
            return state with { Inventory = LegacyItems.ApplyDrops(state.Inventory, [drop]) };
        }, cancellationToken);
    }

    /// <summary>Replaces the Perfect target with a newly drawn one, even mid-sequence (a test tool, not a game rule).</summary>
    public Task<GameResult<DevPlayerView>> NewPerfectTargetAsync(string playerId, long expectedRevision, CancellationToken cancellationToken)
    {
        if (context.Configs.Active.PerfectTopple is null)
        {
            return Task.FromResult<GameResult<DevPlayerView>>(new GameError(GameErrorCode.FeatureUnavailable, "The dev config has no Perfect Topple targets."));
        }

        return MutateAsync(playerId, expectedRevision, (state, active) => PerfectTargets.Ensure(state with { PerfectTarget = null }, active, context.Random), cancellationToken);
    }

    /// <summary>One revision-checked dev change under the player lock: invariants hold, nothing enters the idempotency log.</summary>
    private async Task<GameResult<DevPlayerView>> MutateAsync(string playerId, long expectedRevision, Func<PlayerState, GameConfig, PlayerState> change, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var (document, error) = await LoadAtRevisionAsync(playerId, expectedRevision, cancellationToken);
        if (document is null)
        {
            return error!;
        }

        var state = change(document.State, context.Configs.Active) with { Revision = document.State.Revision + 1 };
        InvariantGuard.Ensure(state);
        await context.Repository.SaveAsync(document with { State = state }, document.State.Revision, cancellationToken);
        return GameResult<DevPlayerView>.Ok(View(state));
    }
}

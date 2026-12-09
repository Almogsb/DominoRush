using System.Globalization;
using DominoRush.Domain;

namespace DominoRush.Application;

// Incentive simulation (spec 13.6, Phase 4 exit criterion). Development tooling only: reachable through the dev
// sandbox and the spec runner's --incentive switch. Every cycle runs the real PLACE draw, TOPPLE resolver and commit,
// so the numbers are the game's own rules, not a model of them.

/// <param name="Cycles">Cycles per strategy; each cycle is one new player placing <see cref="IncentiveSimulator.StonesPerCycle"/> stones.</param>
/// <param name="Level">Level the players start at; null starts at the config's starting level.</param>
public sealed record IncentiveRequest(int Cycles, long Seed, int? Level = null);

/// <param name="Lengths">TOPPLE lengths of one cycle; null for spam, whose lengths are drawn from 1 to 4.</param>
public sealed record IncentiveStrategy(string Id, string Label, IReadOnlyList<int>? Lengths);

/// <summary>Averages per cycle (per <see cref="IncentiveSimulator.StonesPerCycle"/> placed stones) of one strategy.</summary>
/// <param name="ProgressionCoins">Coins from the Freeze bank, Legacy bonuses, Perfect rewards and the multiplier.</param>
/// <param name="Value">Coins plus every other reward type at its value weight.</param>
/// <param name="FrozenBankLeft">Coins still banked for the next qualifying TOPPLE when the cycle ends.</param>
/// <param name="BestRunValue">Average of each cycle's most valuable single TOPPLE.</param>
/// <param name="TopTierCombos">Collection or Streak combos paid at their highest tier.</param>
/// <param name="DeepChainShare">Share of cycles with a reaction at least three levels deep.</param>
public sealed record IncentiveMetrics(
    string StrategyId,
    string Label,
    double Topples,
    double QualifyingTopples,
    double Charge,
    double Coins,
    double Gems,
    double Value,
    double ProgressionCoins,
    double PerfectClaims,
    double MultiplierGainBasisPoints,
    double LevelsGained,
    double LegacyDrops,
    double SurplusCharge,
    double FrozenBankLeft,
    double BestRunValue,
    long MaxRunValue,
    double TopTierCombos,
    double DeepChainShare,
    int MaxReactionDepth);

public sealed record IncentiveWinner(string Metric, string StrategyId, double Value);

/// <summary>The acceptance criteria of spec 13.6, evaluated on the measured averages.</summary>
/// <param name="SpamNotBestForCharge">Spam below the qualifying length is not the best way to earn Charge.</param>
/// <param name="NoSingleWinner">No strategy is best in every metric.</param>
/// <param name="LongWinsRarePotential">The longest sequences win the rare-potential metrics (best run, top combo tiers).</param>
/// <param name="MediumWinsProgression">A medium strategy wins Charge and Perfect claims (frequent progression).</param>
public sealed record IncentiveAcceptance(bool SpamNotBestForCharge, bool NoSingleWinner, bool LongWinsRarePotential, bool MediumWinsProgression)
{
    public bool Passed => SpamNotBestForCharge && NoSingleWinner && LongWinsRarePotential && MediumWinsProgression;
}

public sealed record IncentiveResult(
    string ConfigVersion,
    int Cycles,
    long Seed,
    int StonesPerCycle,
    int Level,
    IReadOnlyList<IncentiveMetrics> Strategies,
    IReadOnlyList<IncentiveWinner> Winners,
    IncentiveAcceptance Acceptance);

/// <summary>
/// Compares how players who place the same number of stones fare with different TOPPLE habits (spec 13.6): one
/// long sequence, two, four or ten medium ones, or spam below the qualifying length. Each cycle is a new player who
/// places the stones with the real PLACE rule and topples with the real resolver and commit, so Charge, levels and
/// unlocks, the multiplier, Perfect targets, Legacy items and the Freeze bank carry over between its TOPPLEs exactly
/// as in the game. Cycles are independent and seeded, so the result is the same on every machine and thread count.
/// </summary>
public static class IncentiveSimulator
{
    /// <summary>Spec 13.6 compares the strategies per 100 placed stones: 1 x 100, 2 x 50, 4 x 25, 10 x 10 and spam.</summary>
    public const int StonesPerCycle = 100;
    public const string LongStrategy = "1x100";
    public const string SpamStrategy = "spam";
    public const int MaxCycles = 1_000_000;
    private const string SpamPurpose = "incentive-spam";
    private static readonly DateTimeOffset Instant = DateTimeOffset.UnixEpoch;

    public static readonly IReadOnlyList<IncentiveStrategy> Strategies =
    [
        new(LongStrategy, "1 x 100", [100]),
        new("2x50", "2 x 50", [50, 50]),
        new("4x25", "4 x 25", [25, 25, 25, 25]),
        new("10x10", "10 x 10", Enumerable.Repeat(10, 10).ToList()),
        new(SpamStrategy, "spam of 1-4", null),
    ];

    /// <summary>Medium strategies: qualifying TOPPLEs, shorter than the single long sequence.</summary>
    public static readonly IReadOnlyList<string> MediumStrategies = ["2x50", "4x25", "10x10"];

    public static GameError? CheckRequest(GameConfig config, IncentiveRequest request, int maxCycles = MaxCycles)
    {
        if (request.Cycles < 1 || request.Cycles > maxCycles)
        {
            return GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"cycles must be between 1 and {maxCycles}."));
        }

        if (config.Sequence.MaxTechnicalLength < StonesPerCycle)
        {
            return GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"the incentive simulation needs maxTechnicalLength of at least {StonesPerCycle}."));
        }

        int maxLevel = ChargeMath.MaxLevel(config.Progression);
        return request.Level is { } level && (level < config.Progression.StartingLevel || level > maxLevel)
            ? GameErrors.Validation(string.Create(CultureInfo.InvariantCulture, $"level must be between {config.Progression.StartingLevel} and {maxLevel}."))
            : null;
    }

    public static IncentiveResult Run(GameConfig config, IncentiveRequest request, IRandomStreamFactory random)
    {
        if (CheckRequest(config, request) is { } error)
        {
            throw new ArgumentException(error.Message, nameof(request));
        }

        int level = request.Level ?? config.Progression.StartingLevel;
        var strategies = Strategies;
        var metrics = new List<IncentiveMetrics>();
        for (int s = 0; s < strategies.Count; s++)
        {
            var strategy = strategies[s];
            var total = new Tally();
            var gate = new object();
            Parallel.For(
                0,
                request.Cycles,
                () => new Tally(),
                (cycle, _, local) =>
                {
                    local.Add(Cycle(config, strategy, s, cycle, level, random));
                    return local;
                },
                local =>
                {
                    lock (gate)
                    {
                        total.Merge(local);
                    }
                });
            metrics.Add(total.Metrics(strategy, request.Cycles));
        }

        var winners = Winners(metrics);
        return new IncentiveResult(config.ConfigVersion, request.Cycles, request.Seed, StonesPerCycle, level, metrics, winners, Accept(metrics, winners));
    }

    /// <summary>The best strategy per metric; ties go to the earlier strategy in the list.</summary>
    public static IReadOnlyList<IncentiveWinner> Winners(IReadOnlyList<IncentiveMetrics> metrics)
    {
        var winners = new List<IncentiveWinner>();
        foreach (var (name, value) in MetricSelectors)
        {
            var best = metrics.Aggregate((a, b) => value(b) > value(a) ? b : a);
            winners.Add(new IncentiveWinner(name, best.StrategyId, value(best)));
        }

        return winners;
    }

    private static readonly (string Name, Func<IncentiveMetrics, double> Value)[] MetricSelectors =
    [
        ("Charge", m => m.Charge),
        ("Coins", m => m.Coins),
        ("Gems", m => m.Gems),
        ("Value", m => m.Value),
        ("PerfectClaims", m => m.PerfectClaims),
        ("MultiplierGain", m => m.MultiplierGainBasisPoints),
        ("LegacyDrops", m => m.LegacyDrops),
        ("BestRunValue", m => m.BestRunValue),
        ("TopTierCombos", m => m.TopTierCombos),
        ("DeepChainShare", m => m.DeepChainShare),
    ];

    private static IncentiveAcceptance Accept(IReadOnlyList<IncentiveMetrics> metrics, IReadOnlyList<IncentiveWinner> winners)
    {
        string WinnerOf(string metric) => winners.Single(w => w.Metric == metric).StrategyId;
        double spamCharge = metrics.Single(m => m.StrategyId == SpamStrategy).Charge;
        bool spamNotBest = WinnerOf("Charge") != SpamStrategy && metrics.Where(m => m.StrategyId != SpamStrategy).All(m => m.Charge > spamCharge);
        bool noSingleWinner = winners.Select(w => w.StrategyId).Distinct(StringComparer.Ordinal).Count() > 1;
        bool longRare = WinnerOf("BestRunValue") == LongStrategy && WinnerOf("TopTierCombos") == LongStrategy;
        bool mediumProgression = MediumStrategies.Contains(WinnerOf("Charge")) && MediumStrategies.Contains(WinnerOf("PerfectClaims"));
        return new IncentiveAcceptance(spamNotBest, noSingleWinner, longRare, mediumProgression);
    }

    /// <summary>One new player placing the cycle's stones with the strategy, toppling with the real rules.</summary>
    private static CycleResult Cycle(GameConfig config, IncentiveStrategy strategy, int strategyIndex, int cycle, int level, IRandomStreamFactory random)
    {
        string tag = string.Create(CultureInfo.InvariantCulture, $"{strategyIndex}_{cycle:D7}");
        string playerId = "player_inc_" + tag;
        int stones = StonesPerCycle;
        var lengths = strategy.Lengths ?? SpamLengths(stones, tag, random);
        var created = PlayerFactory.Create(playerId, $"seq_inc_{tag}_0000", config, Instant);
        var state = created with
        {
            TurnWallet = new TurnWallet(stones, stones, config.Turns.RegenerationIntervalSeconds, Instant),
            Progression = created.Progression with { Level = level },
        };
        state = PerfectTargets.Ensure(state, config, random);

        var result = new CycleResult();
        int startMultiplier = state.Progression.MultiplierBonusBasisPoints;
        for (int k = 0; k < lengths.Count; k++)
        {
            for (int i = 0; i < lengths[k]; i++)
            {
                var placed = PlaceRules.Place(state, config, Instant, string.Create(CultureInfo.InvariantCulture, $"inc-{k}-{i}"), random);
                if (!placed.IsSuccess)
                {
                    throw new InvalidOperationException($"Simulated PLACE failed: {placed.Error.Message}");
                }

                state = placed.Value.State;
            }

            string runId = string.Create(CultureInfo.InvariantCulture, $"run_inc_{tag}_{k:D4}");
            var snapshot = new ToppleSnapshot(playerId, state.Revision, state.ActiveSequence) { Progress = ProgressSnapshot.Of(state, config), Battle = BattleSnapshot.Of(state, config) };
            var outcome = ToppleResolver.Resolve(snapshot, config, runId, random, config);
            state = ToppleCommit.Apply(state, outcome, string.Create(CultureInfo.InvariantCulture, $"seq_inc_{tag}_{k + 1:D4}"), Instant, AnimationModes.Skip).State;
            result.Add(outcome, config);
        }

        result.MultiplierGain = state.Progression.MultiplierBonusBasisPoints - startMultiplier;
        result.LevelsGained = state.Progression.Level - level;
        result.FrozenLeft = WalletMath.AmountOf(state.Progression.FrozenBank, "Coins");
        return result;
    }

    /// <summary>Spam: TOPPLE lengths drawn uniformly from 1 to 4 until the cycle's stones are placed.</summary>
    private static List<int> SpamLengths(int stones, string tag, IRandomStreamFactory random)
    {
        var stream = random.Create(SpamPurpose, "spam|" + tag);
        var lengths = new List<int>();
        int left = stones;
        while (left > 0)
        {
            int length = (int)Math.Min(left, stream.NextInt64Inclusive(1, 4));
            lengths.Add(length);
            left -= length;
        }

        return lengths;
    }

    private sealed class CycleResult
    {
        public long Topples { get; private set; }

        public long Qualifying { get; private set; }

        public long Charge { get; private set; }

        public long Coins { get; private set; }

        public long Gems { get; private set; }

        public long Value { get; private set; }

        public long ProgressionCoins { get; private set; }

        public long PerfectClaims { get; private set; }

        public long LegacyDrops { get; private set; }

        public long SurplusCharge { get; private set; }

        public long BestRun { get; private set; }

        public long TopTier { get; private set; }

        public int MaxDepth { get; private set; }

        public long MultiplierGain { get; set; }

        public long LevelsGained { get; set; }

        public long FrozenLeft { get; set; }

        public void Add(ToppleOutcome outcome, GameConfig config)
        {
            Topples++;
            Qualifying += outcome.IsQualifying ? 1 : 0;
            Charge += outcome.Progress?.Charge.Total ?? 0;
            Coins += WalletMath.AmountOf(outcome.Totals, "Coins");
            Gems += WalletMath.AmountOf(outcome.Totals, "Gems");
            long value = (long)ComboRules.ValueOf(outcome.Totals, config);
            Value += value;
            BestRun = Math.Max(BestRun, value);
            ProgressionCoins += outcome.RewardLedger.Where(e => e.RewardType == "Coins" && LedgerSourceTypes.IsProgression(e.SourceType)).Sum(e => e.Amount);
            PerfectClaims += outcome.Progress?.Perfect is { Claimed: true } ? 1 : 0;
            LegacyDrops += outcome.Progress?.LegacyDrops.Count ?? 0;
            SurplusCharge += outcome.Progress?.LegacyDrops.Sum(d => d.SurplusCharge) ?? 0;
            MaxDepth = Math.Max(MaxDepth, outcome.Reactions.Select(r => r.Depth).DefaultIfEmpty(0).Max());
            foreach (var combo in outcome.ComboAchievements)
            {
                var rule = config.Combos.FirstOrDefault(c => c.Id == combo.ComboId);
                if (rule?.Tiers is { Count: > 0 } tiers && combo.Tier == tiers.Count)
                {
                    TopTier++;
                }
            }
        }
    }

    /// <summary>Integer sums per strategy, merged across threads in any order with the same result.</summary>
    private sealed class Tally
    {
        private readonly long[] _sums = new long[16];
        private long _maxRun;
        private int _maxDepth;
        private long _deepCycles;

        public void Add(CycleResult c)
        {
            long[] values =
            [
                c.Topples, c.Qualifying, c.Charge, c.Coins, c.Gems, c.Value, c.ProgressionCoins, c.PerfectClaims,
                c.MultiplierGain, c.LevelsGained, c.LegacyDrops, c.SurplusCharge, c.FrozenLeft, c.BestRun, c.TopTier, 0,
            ];
            for (int i = 0; i < values.Length; i++)
            {
                _sums[i] += values[i];
            }

            _maxRun = Math.Max(_maxRun, c.BestRun);
            _maxDepth = Math.Max(_maxDepth, c.MaxDepth);
            _deepCycles += c.MaxDepth >= 3 ? 1 : 0;
        }

        public void Merge(Tally other)
        {
            for (int i = 0; i < _sums.Length; i++)
            {
                _sums[i] += other._sums[i];
            }

            _maxRun = Math.Max(_maxRun, other._maxRun);
            _maxDepth = Math.Max(_maxDepth, other._maxDepth);
            _deepCycles += other._deepCycles;
        }

        public IncentiveMetrics Metrics(IncentiveStrategy strategy, int cycles)
        {
            double Avg(int index) => (double)_sums[index] / cycles;
            return new IncentiveMetrics(
                strategy.Id,
                strategy.Label,
                Avg(0),
                Avg(1),
                Avg(2),
                Avg(3),
                Avg(4),
                Avg(5),
                Avg(6),
                Avg(7),
                Avg(8),
                Avg(9),
                Avg(10),
                Avg(11),
                Avg(12),
                Avg(13),
                _maxRun,
                Avg(14),
                (double)_deepCycles / cycles,
                _maxDepth);
        }
    }
}

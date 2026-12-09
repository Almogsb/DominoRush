using System.Globalization;

namespace DominoRush.Domain;

/// <param name="Count">Collection: matching stones; Streak: run length; Interaction: pattern length.</param>
/// <param name="AnchorPosition">The stone that completes the combo; its reward is shown when this stone falls.</param>
/// <param name="Positions">Stones that form the combo, ascending.</param>
public sealed record ComboAchievement(
    string AchievementId,
    string ComboId,
    string DisplayName,
    string Family,
    int Tier,
    int Count,
    int AnchorPosition,
    string AnchorStoneId,
    IReadOnlyList<int> Positions,
    IReadOnlyList<RewardAmount> Rewards);

/// <param name="StoneId">Stone type the Wild counts as in combos; null when no option adds value.</param>
public sealed record WildAssignment(string StoneInstanceId, int Position, string? StoneId);

/// <summary>What the sequence builds towards: the next tier of a Collection, or of the trailing Streak.</summary>
public sealed record ComboProgress(
    string ComboId,
    string DisplayName,
    string Family,
    string StoneId,
    int Current,
    int NextThreshold,
    IReadOnlyList<RewardAmount> NextRewards);

public sealed record ComboEvaluation(
    IReadOnlyList<WildAssignment> Wilds,
    IReadOnlyList<ComboAchievement> Achievements,
    IReadOnlyList<ComboProgress> Progress);

/// <summary>
/// Section 4 combinations. They depend only on the stone types fixed at PLACE, so every combo is known
/// before TOPPLE and is a guaranteed reward. Families are listed in the mandatory order: Collection,
/// Streak, Interaction; inside a family by rule priority, then rule id, then anchor position.
/// <para>
/// Wild (section 3.3): every Wild stone counts as one stone type, or as nothing, so that the total
/// value-weighted combo reward is the maximum over all assignments. Ties are broken position by position:
/// the earliest Wild decides first and prefers counting as nothing, then the type of the rule with the lowest
/// priority, then the lowest rule id. Wilds complete adjacency rules (Streak, Interaction) and never count
/// towards a Collection, which keeps the optimum exact and linear in the sequence length (ADR-0005).
/// </para>
/// </summary>
public static class ComboRules
{
    // Codes of the Wild optimizer: 0 is any stone no adjacency rule uses (or a Wild counting as nothing),
    // 1..k are the rule types in choice order, k + 1 marks "before the first stone".
    private const int Other = 0;

    public static bool IsWild(PlacedStone stone) =>
        string.Equals(stone.VisibleAttributes.AbilityId, KnownAbilities.WildMatch, StringComparison.Ordinal);

    /// <summary>Ledger rule id of a combo grant, for example <c>combo:gold-streak:2</c>.</summary>
    public static string RuleId(ComboAchievement achievement) =>
        string.Create(CultureInfo.InvariantCulture, $"combo:{achievement.ComboId}:{achievement.Tier}");

    /// <summary>Value-weighted worth of rewards (reward type <c>valueWeight</c>); compares options for Wild stones.</summary>
    public static Int128 ValueOf(IReadOnlyList<RewardAmount> rewards, GameConfig config)
    {
        Int128 value = 0;
        foreach (var reward in rewards)
        {
            var type = config.RewardTypes.FirstOrDefault(t => string.Equals(t.Id, reward.RewardType, StringComparison.Ordinal));
            value += (Int128)reward.Amount * (type?.ValueWeight ?? 1);
        }

        return value;
    }

    public static ComboEvaluation Evaluate(IReadOnlyList<PlacedStone> stones, GameConfig config)
    {
        var rules = config.Combos
            .OrderBy(c => c.Priority)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
        var effective = AssignWilds(stones, rules, config);

        var achievements = new List<ComboAchievement>();
        foreach (string family in ComboFamilies.All)
        {
            foreach (var rule in rules.Where(r => string.Equals(r.Family, family, StringComparison.Ordinal)))
            {
                achievements.AddRange(Achievements(rule, stones, effective));
            }
        }

        var wilds = new List<WildAssignment>();
        for (int i = 0; i < stones.Count; i++)
        {
            if (IsWild(stones[i]))
            {
                wilds.Add(new WildAssignment(stones[i].InstanceId, i, effective[i]));
            }
        }

        return new ComboEvaluation(wilds, achievements, Progress(rules, stones, effective));
    }

    /// <summary>Effective stone type per position: the stone's own type, or for a Wild its assignment (null = nothing).</summary>
    private static string?[] AssignWilds(IReadOnlyList<PlacedStone> stones, IReadOnlyList<ComboDefinition> rules, GameConfig config)
    {
        int n = stones.Count;
        var effective = new string?[n];
        bool anyWild = false;
        for (int i = 0; i < n; i++)
        {
            if (IsWild(stones[i]))
            {
                anyWild = true;
            }
            else
            {
                effective[i] = stones[i].DefinitionId;
            }
        }

        var adjacency = rules.Where(r => r.Family != ComboFamilies.Collection).ToList();
        var types = new List<string>();
        foreach (var rule in adjacency)
        {
            IEnumerable<string> ruleTypes = rule.Family == ComboFamilies.Streak
                ? [rule.StoneId!]
                : rule.Pattern!.Distinct().Order(StringComparer.Ordinal);
            foreach (string type in ruleTypes.Where(t => !types.Contains(t, StringComparer.Ordinal)))
            {
                types.Add(type);
            }
        }

        if (!anyWild || types.Count == 0)
        {
            return effective;
        }

        var optimizer = new WildOptimizer(types, adjacency, config);
        var codes = new int[n];
        for (int i = 0; i < n; i++)
        {
            codes[i] = effective[i] is { } type ? optimizer.CodeOf(type) : WildOptimizer.Choice;
        }

        var chosen = optimizer.Solve(codes);
        for (int i = 0; i < n; i++)
        {
            if (codes[i] == WildOptimizer.Choice)
            {
                effective[i] = chosen[i] == Other ? null : types[chosen[i] - 1];
            }
        }

        return effective;
    }

    private static IEnumerable<ComboAchievement> Achievements(ComboDefinition rule, IReadOnlyList<PlacedStone> stones, string?[] effective)
    {
        int n = stones.Count;
        switch (rule.Family)
        {
            case ComboFamilies.Collection:
            {
                // Only stones drawn as the type count; a Wild never joins a collection.
                var matches = Enumerable.Range(0, n)
                    .Where(i => !IsWild(stones[i]) && string.Equals(stones[i].DefinitionId, rule.StoneId, StringComparison.Ordinal))
                    .ToList();
                int tier = HighestTier(rule.Tiers!, matches.Count);
                if (tier >= 0)
                {
                    int anchor = matches[rule.Tiers![tier].Threshold - 1];
                    yield return Achievement(rule, tier + 1, matches.Count, anchor, stones, matches, rule.Tiers[tier].Rewards);
                }

                break;
            }

            case ComboFamilies.Streak:
            {
                int start = 0;
                while (start < n)
                {
                    if (!string.Equals(effective[start], rule.StoneId, StringComparison.Ordinal))
                    {
                        start++;
                        continue;
                    }

                    int end = start;
                    while (end + 1 < n && string.Equals(effective[end + 1], rule.StoneId, StringComparison.Ordinal))
                    {
                        end++;
                    }

                    int length = end - start + 1;
                    int tier = HighestTier(rule.Tiers!, length);
                    if (tier >= 0)
                    {
                        yield return Achievement(rule, tier + 1, length, end, stones, Enumerable.Range(start, length).ToList(), rule.Tiers![tier].Rewards);
                    }

                    start = end + 1;
                }

                break;
            }

            case ComboFamilies.Interaction:
            {
                var pattern = rule.Pattern!;
                int length = pattern.Count;
                for (int end = length - 1; end < n; end++)
                {
                    int first = end - length + 1;
                    if (WindowMatches(effective, first, pattern, reversed: false) || (!rule.Ordered && WindowMatches(effective, first, pattern, reversed: true)))
                    {
                        yield return Achievement(rule, 1, length, end, stones, Enumerable.Range(first, length).ToList(), rule.Rewards!);
                    }
                }

                break;
            }
        }
    }

    private static IReadOnlyList<ComboProgress> Progress(IReadOnlyList<ComboDefinition> rules, IReadOnlyList<PlacedStone> stones, string?[] effective)
    {
        var progress = new List<ComboProgress>();
        foreach (var rule in rules.Where(r => r.Family != ComboFamilies.Interaction))
        {
            int current;
            if (rule.Family == ComboFamilies.Collection)
            {
                current = Enumerable.Range(0, stones.Count)
                    .Count(i => !IsWild(stones[i]) && string.Equals(stones[i].DefinitionId, rule.StoneId, StringComparison.Ordinal));
            }
            else
            {
                current = 0;
                for (int i = stones.Count - 1; i >= 0 && string.Equals(effective[i], rule.StoneId, StringComparison.Ordinal); i--)
                {
                    current++;
                }
            }

            var next = rule.Tiers!.FirstOrDefault(t => t.Threshold > current);
            if (current > 0 && next is not null)
            {
                progress.Add(new ComboProgress(rule.Id, rule.DisplayName, rule.Family, rule.StoneId!, current, next.Threshold, next.Rewards));
            }
        }

        return progress;
    }

    private static bool WindowMatches(string?[] effective, int first, IReadOnlyList<string> pattern, bool reversed)
    {
        for (int j = 0; j < pattern.Count; j++)
        {
            string expected = pattern[reversed ? pattern.Count - 1 - j : j];
            if (!string.Equals(effective[first + j], expected, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <returns>Index of the highest tier whose threshold is reached, or -1.</returns>
    private static int HighestTier(IReadOnlyList<ComboTier> tiers, int count)
    {
        int best = -1;
        for (int t = 0; t < tiers.Count; t++)
        {
            if (tiers[t].Threshold <= count)
            {
                best = t;
            }
        }

        return best;
    }

    private static ComboAchievement Achievement(
        ComboDefinition rule,
        int tier,
        int count,
        int anchor,
        IReadOnlyList<PlacedStone> stones,
        IReadOnlyList<int> positions,
        IReadOnlyList<RewardAmount> rewards) =>
        new(
            string.Create(CultureInfo.InvariantCulture, $"{rule.Id}@{anchor}"),
            rule.Id,
            rule.DisplayName,
            rule.Family,
            tier,
            count,
            anchor,
            stones[anchor].InstanceId,
            positions,
            rewards.ToList());

    /// <summary>
    /// Exact maximum of the adjacency-combo value over all Wild assignments. The state after each stone is
    /// (type two back, previous type, length of the current run, capped at the longest streak tier), so the
    /// backward pass is linear in the sequence length. A forward pass then follows the stored decisions,
    /// which makes the earliest Wild choose first among the optimal assignments.
    /// </summary>
    private sealed class WildOptimizer
    {
        public const int Choice = -1;

        private readonly Dictionary<string, int> _codes = new(StringComparer.Ordinal);
        private readonly int _start;
        private readonly int _alphabet;
        private readonly int _runCap;
        private readonly bool[] _hasStreak;
        private readonly Int128[,] _runValue;
        private readonly Int128[,] _pairValue;
        private readonly Int128[,,] _tripleValue;
        private readonly int _choices;

        public WildOptimizer(IReadOnlyList<string> types, IReadOnlyList<ComboDefinition> rules, GameConfig config)
        {
            for (int i = 0; i < types.Count; i++)
            {
                _codes[types[i]] = i + 1;
            }

            _choices = types.Count + 1;
            _start = types.Count + 1;
            _alphabet = types.Count + 2;
            _runCap = rules.Where(r => r.Family == ComboFamilies.Streak).SelectMany(r => r.Tiers!).Select(t => t.Threshold).DefaultIfEmpty(0).Max();
            _hasStreak = new bool[_alphabet];
            _runValue = new Int128[_alphabet, _runCap + 1];
            _pairValue = new Int128[_alphabet, _alphabet];
            _tripleValue = new Int128[_alphabet, _alphabet, _alphabet];

            foreach (var rule in rules)
            {
                if (rule.Family == ComboFamilies.Streak)
                {
                    int code = _codes[rule.StoneId!];
                    _hasStreak[code] = true;
                    for (int length = 1; length <= _runCap; length++)
                    {
                        int tier = HighestTier(rule.Tiers!, length);
                        if (tier >= 0)
                        {
                            _runValue[code, length] += ValueOf(rule.Tiers![tier].Rewards, config);
                        }
                    }

                    continue;
                }

                var codes = rule.Pattern!.Select(t => _codes[t]).ToArray();
                Int128 value = ValueOf(rule.Rewards!, config);
                AddWindow(codes, value);
                var reversed = codes.Reverse().ToArray();
                if (!rule.Ordered && !reversed.SequenceEqual(codes))
                {
                    AddWindow(reversed, value);
                }
            }
        }

        public int CodeOf(string type) => _codes.GetValueOrDefault(type, Other);

        /// <param name="codes">Code per position, or <see cref="Choice"/> for a Wild.</param>
        /// <returns>The chosen code per position.</returns>
        public int[] Solve(int[] codes)
        {
            int n = codes.Length;
            int states = _alphabet * _alphabet * (_runCap + 1);
            var next = new Int128[states];
            var current = new Int128[states];
            for (int s = 0; s < states; s++)
            {
                next[s] = Close(s);
            }

            var decisions = new byte[n][];
            for (int i = n - 1; i >= 0; i--)
            {
                if (codes[i] != Choice)
                {
                    for (int s = 0; s < states; s++)
                    {
                        var (gain, after) = Step(s, codes[i]);
                        current[s] = gain + next[after];
                    }
                }
                else
                {
                    var decision = new byte[states];
                    for (int s = 0; s < states; s++)
                    {
                        // Choice order: nothing first, then rule types by rank; only a strictly better total replaces.
                        Int128 best = 0;
                        int bestChoice = -1;
                        for (int x = 0; x < _choices; x++)
                        {
                            var (gain, after) = Step(s, x);
                            Int128 total = gain + next[after];
                            if (bestChoice < 0 || total > best)
                            {
                                best = total;
                                bestChoice = x;
                            }
                        }

                        current[s] = best;
                        decision[s] = (byte)bestChoice;
                    }

                    decisions[i] = decision;
                }

                (current, next) = (next, current);
            }

            var chosen = new int[n];
            int state = Index(_start, _start, 0);
            for (int i = 0; i < n; i++)
            {
                chosen[i] = codes[i] != Choice ? codes[i] : decisions[i][state];
                state = Step(state, chosen[i]).After;
            }

            return chosen;
        }

        private void AddWindow(int[] codes, Int128 value)
        {
            if (codes.Length == 2)
            {
                _pairValue[codes[0], codes[1]] += value;
            }
            else
            {
                _tripleValue[codes[0], codes[1], codes[2]] += value;
            }
        }

        private int Index(int twoBack, int previous, int run) => ((twoBack * _alphabet) + previous) * (_runCap + 1) + run;

        private Int128 Close(int state)
        {
            int run = state % (_runCap + 1);
            int previous = state / (_runCap + 1) % _alphabet;
            return _runValue[previous, run];
        }

        private (Int128 Gain, int After) Step(int state, int code)
        {
            int run = state % (_runCap + 1);
            int previous = state / (_runCap + 1) % _alphabet;
            int twoBack = state / (_runCap + 1) / _alphabet;
            Int128 gain = _pairValue[previous, code] + _tripleValue[twoBack, previous, code];

            bool streak = _runCap > 0 && code != Other && _hasStreak[code];
            int nextRun;
            if (streak && code == previous)
            {
                nextRun = Math.Min(run + 1, _runCap);
            }
            else
            {
                // The run of the previous type ends here and pays its highest reached tier.
                gain += _runValue[previous, run];
                nextRun = streak ? 1 : 0;
            }

            return (gain, Index(previous, code, nextRun));
        }
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace DominoRush.Domain;

public sealed record ConfigIssue(string Path, string Message);

/// <summary>
/// Semantic config invariants (section 12). Structure is checked separately against
/// <c>config/game-config.schema.json</c>; this validator owns cross references and game rules.
/// </summary>
public static partial class GameConfigValidator
{
    public const int MaxAllowedSequenceLength = 10_000;

    /// <summary>
    /// Every ability execution grants at most one stone's entries, so this bounds the work of a TOPPLE and of
    /// the preview built on every PLACE, however densely Chains replay each other. It is never below the
    /// lower bound (one execution per stone of a maximum-length sequence).
    /// </summary>
    public const int MaxAllowedAbilityExecutions = 100_000;

    public const double MaxFastSpeedFactor = 0.4;

    /// <summary>Longest streak tier; it bounds the state space of the Wild optimizer.</summary>
    public const int MaxStreakThreshold = 20;

    public const int MaxPatternLength = 3;

    /// <summary>Stone types Streak and Interaction combos may use; each is a choice for every Wild stone.</summary>
    public const int MaxWildComboTypes = 8;

    public const int MaxValueWeight = 1_000_000;

    /// <summary>Spec 3.4: a Chain replays at most three previous stones.</summary>
    public const int MaxChainReplay = 3;

    public const int MaxReactionRadius = 5;

    public const int MaxReactionTargets = 5;

    public const int MaxReactionPercent = 1_000;

    /// <summary>Largest base reward or Mystery amount; reactions scale it by at most 1000% without overflow.</summary>
    public const long MaxRewardAmount = 1_000_000_000_000;

    /// <summary>Spec 6.4: the multiplier is capped (x1.5 in v4); no config may go beyond x2.0.</summary>
    public const int MaxMultiplierBonusBasisPoints = 10_000;

    public const int MaxLevels = 50;

    public const int MaxLegacySlots = 5;

    public const int MaxLegacyRank = 10;

    /// <summary>Upper bound of any Charge amount in config (costs, thresholds, awards), far below overflow.</summary>
    public const long MaxChargeAmount = 1_000_000_000;

    public static IReadOnlyList<ConfigIssue> Validate(GameConfig config)
    {
        var issues = new List<ConfigIssue>();
        void Add(string path, string message) => issues.Add(new ConfigIssue(path, message));

        if (!IsId(config.ConfigVersion))
        {
            Add("configVersion", "must be an identifier such as 'v1'.");
        }

        ValidateTurns(config.Turns, Add);

        var sequence = config.Sequence;
        if (sequence.MaxTechnicalLength < 1 || sequence.MaxTechnicalLength > MaxAllowedSequenceLength)
        {
            Add("sequence.maxTechnicalLength", F($"must be between 1 and {MaxAllowedSequenceLength}."));
        }

        if (sequence.MinimumQualifyingLength < 1 || sequence.MinimumQualifyingLength > sequence.MaxTechnicalLength)
        {
            Add("sequence.minimumQualifyingLength", "must be between 1 and maxTechnicalLength.");
        }

        if (config.Progression.StartingLevel < 1)
        {
            Add("progression.startingLevel", "must be at least 1.");
        }

        if (config.RewardTypes.Count == 0)
        {
            Add("rewardTypes", "must not be empty.");
        }

        var rewardTypes = UniqueIds(config.RewardTypes.Select(r => r.Id), "rewardTypes", Add);
        for (int i = 0; i < config.RewardTypes.Count; i++)
        {
            if (config.RewardTypes[i].ValueWeight is < 1 or > MaxValueWeight)
            {
                Add(F($"rewardTypes[{i}].valueWeight"), F($"must be between 1 and {MaxValueWeight}."));
            }
        }

        var abilities = UniqueIds(config.Abilities.Select(a => a.Id), "abilities", Add);
        var pools = UniqueIds(config.MysteryPools.Select(p => p.Id), "mysteryPools", Add);

        ValidateMysteryPools(config.MysteryPools, rewardTypes, Add);
        int maxEntriesPerStone = ValidateStones(config, rewardTypes, abilities, pools, Add);
        ValidateReactions(config, Add);
        ValidateFreeze(config, rewardTypes, Add);
        long maxComboEntries = ValidateCombos(config, rewardTypes, Add);
        ValidateProgression(config, rewardTypes, Add);
        ValidatePerfectTopple(config, rewardTypes, Add);
        ValidateLegacy(config, rewardTypes, Add);
        ValidateCaps(config, maxEntriesPerStone, maxComboEntries, Add);
        ValidateAnimation(config.Animation, Add);

        // Continuation spec sections, each validated in its own partial file (GameConfigValidator.<Feature>.cs).
        ValidateEconomy(config, rewardTypes, Add);
        ValidateBattle(config, Add);
        ValidateDaily(config, rewardTypes, Add);
        ValidateNotifications(config, Add);
        ValidateMachine(config, Add);
        ValidateEmpire(config, Add);
        ValidateGenerator(config, Add);
        ValidateSeasons(config, Add);
        ValidateEvents(config, Add);
        ValidateSideGames(config, Add);
        ValidateStoke(config, Add);
        ValidateRun(config, Add);
        ValidateLine(config, Add);

        return issues;
    }

    static partial void ValidateDaily(GameConfig config, HashSet<string> rewardTypes, Action<string, string> add);

    static partial void ValidateNotifications(GameConfig config, Action<string, string> add);

    static partial void ValidateMachine(GameConfig config, Action<string, string> add);

    static partial void ValidateEmpire(GameConfig config, Action<string, string> add);

    static partial void ValidateGenerator(GameConfig config, Action<string, string> add);

    static partial void ValidateSeasons(GameConfig config, Action<string, string> add);

    static partial void ValidateEvents(GameConfig config, Action<string, string> add);

    static partial void ValidateSideGames(GameConfig config, Action<string, string> add);

    static partial void ValidateStoke(GameConfig config, Action<string, string> add);

    static partial void ValidateRun(GameConfig config, Action<string, string> add);

    static partial void ValidateLine(GameConfig config, Action<string, string> add);

    private static void ValidateTurns(TurnRules turns, Action<string, string> add)
    {
        if (turns.RegenerationIntervalSeconds <= 0)
        {
            add("turns.regenerationIntervalSeconds", "must be greater than zero.");
        }

        if (turns.StartingCapacity <= 0)
        {
            add("turns.startingCapacity", "must be greater than zero.");
        }

        if (turns.MaxCapacity is int maxCapacity && maxCapacity < turns.StartingCapacity)
        {
            add("turns.maxCapacity", "must be at least startingCapacity.");
        }

        if (turns.StartingTurns < 0 || turns.StartingTurns > turns.StartingCapacity)
        {
            add("turns.startingTurns", "must be between 0 and startingCapacity.");
        }

        if (turns.PlaceCost != 1)
        {
            add("turns.placeCost", "PLACE consumes exactly one turn; must be 1.");
        }

        if (turns.ToppleCost != 0)
        {
            add("turns.toppleCost", "TOPPLE is free; must be 0.");
        }
    }

    /// <summary>Section 3.2: a Mystery pool is never empty and every outcome is strictly positive.</summary>
    private static void ValidateMysteryPools(IReadOnlyList<MysteryPool> mysteryPools, HashSet<string> rewardTypes, Action<string, string> add)
    {
        for (int i = 0; i < mysteryPools.Count; i++)
        {
            var pool = mysteryPools[i];
            string path = F($"mysteryPools[{i}]");
            if (pool.Outcomes.Count == 0)
            {
                add(path + ".outcomes", "a Mystery pool must not be empty.");
            }

            UniqueIds(pool.Outcomes.Select(o => o.Id), path + ".outcomes", add);
            for (int j = 0; j < pool.Outcomes.Count; j++)
            {
                var outcome = pool.Outcomes[j];
                string outcomePath = F($"{path}.outcomes[{j}]");
                if (!rewardTypes.Contains(outcome.RewardType))
                {
                    add(outcomePath + ".rewardType", $"unknown reward type '{outcome.RewardType}'.");
                }

                if (outcome.MinimumValue <= 0)
                {
                    add(outcomePath + ".minimumValue", "Mystery outcomes must be strictly positive (minimumValue > 0).");
                }

                if (outcome.MaximumValue < outcome.MinimumValue)
                {
                    add(outcomePath + ".maximumValue", "must be at least minimumValue.");
                }
                else if (outcome.MaximumValue > MaxRewardAmount)
                {
                    add(outcomePath + ".maximumValue", F($"must be at most {MaxRewardAmount}."));
                }

                if (outcome.Weight <= 0)
                {
                    add(outcomePath + ".weight", "must be greater than zero.");
                }
            }
        }
    }

    /// <returns>The largest number of ledger entries one enabled stone can produce.</returns>
    private static int ValidateStones(
        GameConfig config,
        HashSet<string> rewardTypes,
        HashSet<string> abilities,
        HashSet<string> pools,
        Action<string, string> add)
    {
        if (config.Stones.Count == 0)
        {
            add("stones", "must not be empty.");
        }

        UniqueIds(config.Stones.Select(s => s.Id), "stones", add);
        int maxEntriesPerStone = 0;
        for (int i = 0; i < config.Stones.Count; i++)
        {
            var stone = config.Stones[i];
            string path = F($"stones[{i}]");
            if (stone.Weight <= 0)
            {
                add(path + ".weight", "draw weights must be greater than zero.");
            }

            if (stone.UnlockLevel < 1)
            {
                add(path + ".unlockLevel", "must be at least 1.");
            }

            if (!StoneRarities.All.Contains(stone.Rarity, StringComparer.Ordinal))
            {
                add(path + ".rarity", $"unknown rarity '{stone.Rarity}'.");
            }

            if (!abilities.Contains(stone.AbilityId))
            {
                add(path + ".abilityId", $"references unknown ability '{stone.AbilityId}'.");
            }
            else if (stone.Enabled && !KnownAbilities.IsImplemented(stone.AbilityId))
            {
                add(path + ".abilityId", $"ability '{stone.AbilityId}' is not implemented by this build; the stone must stay disabled.");
            }

            UniqueIds(stone.BaseRewards.Select(r => r.RewardType), path + ".baseRewards", add);
            for (int j = 0; j < stone.BaseRewards.Count; j++)
            {
                var reward = stone.BaseRewards[j];
                if (!rewardTypes.Contains(reward.RewardType))
                {
                    add(F($"{path}.baseRewards[{j}].rewardType"), $"unknown reward type '{reward.RewardType}'.");
                }

                if (reward.Amount <= 0)
                {
                    add(F($"{path}.baseRewards[{j}].amount"), "reward amounts must be greater than zero.");
                }
                else if (reward.Amount > MaxRewardAmount)
                {
                    add(F($"{path}.baseRewards[{j}].amount"), F($"must be at most {MaxRewardAmount}."));
                }
            }

            bool isMystery = string.Equals(stone.AbilityId, KnownAbilities.MysteryResolve, StringComparison.Ordinal);
            if (isMystery && stone.MysteryPoolId is null)
            {
                add(path + ".mysteryPoolId", "is required for MysteryResolve stones.");
            }

            if (!isMystery && stone.MysteryPoolId is not null)
            {
                add(path + ".mysteryPoolId", "is only allowed for MysteryResolve stones.");
            }

            if (stone.MysteryPoolId is not null && !pools.Contains(stone.MysteryPoolId))
            {
                add(path + ".mysteryPoolId", $"references unknown Mystery pool '{stone.MysteryPoolId}'.");
            }

            if (string.Equals(stone.AbilityId, KnownAbilities.BaseReward, StringComparison.Ordinal) && stone.BaseRewards.Count == 0)
            {
                add(path + ".baseRewards", "BaseReward stones need at least one reward.");
            }

            if (stone.Enabled && string.Equals(stone.AbilityId, KnownAbilities.LegacyDrop, StringComparison.Ordinal) && config.Legacy is not { Pool.Count: > 0 })
            {
                add(path + ".abilityId", "LegacyDrop stones need a 'legacy' section with a drop pool.");
            }

            if (stone.Enabled)
            {
                maxEntriesPerStone = Math.Max(maxEntriesPerStone, stone.BaseRewards.Count + (stone.MysteryPoolId is null ? 0 : 1));
            }
        }

        bool anyStartingStone = config.Stones.Any(s =>
            s.Enabled && s.UnlockLevel <= config.Progression.StartingLevel && KnownAbilities.IsImplemented(s.AbilityId));
        if (!anyStartingStone)
        {
            add("stones", "at least one enabled stone must be unlocked at the starting level.");
        }

        return maxEntriesPerStone;
    }

    /// <summary>Section 3.4: caps are positive and can never cut guaranteed rewards of a valid sequence.</summary>
    private static void ValidateCaps(GameConfig config, int maxEntriesPerStone, long maxComboEntries, Action<string, string> add)
    {
        var caps = config.Caps;
        if (caps.MaxActivationDepth <= 0)
        {
            add("caps.maxActivationDepth", "must be greater than zero.");
        }

        if (caps.MaxAbilityExecutions <= 0)
        {
            add("caps.maxAbilityExecutions", "must be greater than zero.");
        }
        else if (caps.MaxAbilityExecutions < config.Sequence.MaxTechnicalLength)
        {
            add("caps.maxAbilityExecutions", "must allow one execution per stone of a maximum-length sequence.");
        }
        else if (caps.MaxAbilityExecutions > MaxAllowedAbilityExecutions)
        {
            add("caps.maxAbilityExecutions", F($"must be at most {MaxAllowedAbilityExecutions} so a TOPPLE and its preview stay fast."));
        }

        // Combo entries are guaranteed too, so the bound includes the most a maximum-length sequence can earn, plus the
        // entries reserved for the progression stage (Freeze, Legacy, Perfect, multiplier).
        long needed = ((long)config.Sequence.MaxTechnicalLength * maxEntriesPerStone) + maxComboEntries + ProgressionStage.MaxEntries(config);
        if (caps.MaxRewardEvents <= 0)
        {
            add("caps.maxRewardEvents", "must be greater than zero.");
        }
        else if (caps.MaxRewardEvents < needed)
        {
            add("caps.maxRewardEvents", F($"must be at least {needed} so the cap can never cut guaranteed rewards."));
        }
    }

    /// <returns>The most combo ledger entries one TOPPLE of a maximum-length sequence can produce.</returns>
    private static long ValidateCombos(GameConfig config, HashSet<string> rewardTypes, Action<string, string> add)
    {
        UniqueIds(config.Combos.Select(c => c.Id), "combos", add);
        var stones = config.Stones.GroupBy(s => s.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var weights = config.RewardTypes.GroupBy(t => t.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (long)g.First().ValueWeight, StringComparer.Ordinal);
        long length = config.Sequence.MaxTechnicalLength;
        var wildTypes = new HashSet<string>(StringComparer.Ordinal);
        long bound = 0;

        for (int i = 0; i < config.Combos.Count; i++)
        {
            var combo = config.Combos[i];
            string path = F($"combos[{i}]");
            if (combo.Priority < 0)
            {
                add(path + ".priority", "must be zero or greater.");
            }

            switch (combo.Family)
            {
                case ComboFamilies.Collection:
                case ComboFamilies.Streak:
                {
                    bool streak = combo.Family == ComboFamilies.Streak;
                    if (combo.Pattern is not null || !combo.Ordered)
                    {
                        add(path + ".pattern", "pattern and ordered are only used by Interaction combos.");
                    }

                    if (combo.Rewards is not null)
                    {
                        add(path + ".rewards", "Collection and Streak combos pay per tier; use tiers.");
                    }

                    if (CheckComboStone(combo.StoneId, path + ".stoneId", stones, add) && streak)
                    {
                        wildTypes.Add(combo.StoneId!);
                    }

                    if (combo.Tiers is not { Count: > 0 } tiers)
                    {
                        add(path + ".tiers", "needs at least one tier.");
                        break;
                    }

                    int maxThreshold = streak ? MaxStreakThreshold : config.Sequence.MaxTechnicalLength;
                    int previousThreshold = 0;
                    long previousValue = 0;
                    for (int t = 0; t < tiers.Count; t++)
                    {
                        string tierPath = F($"{path}.tiers[{t}]");
                        var tier = tiers[t];
                        if (tier.Threshold < 2 || tier.Threshold > maxThreshold)
                        {
                            add(tierPath + ".threshold", F($"must be between 2 and {maxThreshold}."));
                        }

                        if (tier.Threshold <= previousThreshold)
                        {
                            add(tierPath + ".threshold", "tier thresholds must increase.");
                        }

                        // Extending a run or a collection must never lower its value.
                        long value = ComboRewardsValue(tier.Rewards, tierPath + ".rewards", rewardTypes, weights, add);
                        if (value < previousValue)
                        {
                            add(tierPath + ".rewards", "a higher tier must be worth at least as much as the tier below it.");
                        }

                        previousThreshold = Math.Max(previousThreshold, tier.Threshold);
                        previousValue = Math.Max(previousValue, value);
                    }

                    long rewardsPerTier = tiers.Max(t => (long)(t.Rewards?.Count ?? 0));
                    long minThreshold = Math.Max(1, tiers.Min(t => t.Threshold));

                    // Separate runs of at least minThreshold need one other stone between them.
                    bound += streak ? (length + 1) / (minThreshold + 1) * rewardsPerTier : rewardsPerTier;
                    break;
                }

                case ComboFamilies.Interaction:
                {
                    if (combo.StoneId is not null)
                    {
                        add(path + ".stoneId", "is not used by Interaction combos; use pattern.");
                    }

                    if (combo.Tiers is not null)
                    {
                        add(path + ".tiers", "Interaction combos pay every matching window; use rewards.");
                    }

                    if (combo.Pattern is not { Count: >= 2 and <= MaxPatternLength } pattern)
                    {
                        add(path + ".pattern", F($"needs 2 to {MaxPatternLength} stone ids."));
                    }
                    else
                    {
                        for (int p = 0; p < pattern.Count; p++)
                        {
                            if (CheckComboStone(pattern[p], F($"{path}.pattern[{p}]"), stones, add))
                            {
                                wildTypes.Add(pattern[p]);
                            }
                        }
                    }

                    ComboRewardsValue(combo.Rewards, path + ".rewards", rewardTypes, weights, add);
                    long windows = Math.Max(0, length - (combo.Pattern?.Count ?? 2) + 1);
                    bound += windows * (combo.Rewards?.Count ?? 0);
                    break;
                }

                default:
                    add(path + ".family", $"unknown combo family '{combo.Family}'; use Collection, Streak or Interaction.");
                    break;
            }
        }

        if (wildTypes.Count > MaxWildComboTypes)
        {
            add("combos", F($"Streak and Interaction combos may use at most {MaxWildComboTypes} stone types."));
        }

        return bound;
    }

    /// <returns>True when <paramref name="stoneId"/> names a stone that combos may target.</returns>
    private static bool CheckComboStone(string? stoneId, string path, IReadOnlyDictionary<string, StoneDefinition> stones, Action<string, string> add)
    {
        if (stoneId is null)
        {
            add(path, "is required.");
            return false;
        }

        if (!stones.TryGetValue(stoneId, out var stone))
        {
            add(path, $"references unknown stone '{stoneId}'.");
            return false;
        }

        if (string.Equals(stone.AbilityId, KnownAbilities.WildMatch, StringComparison.Ordinal))
        {
            add(path, "a Wild stone cannot be a combo target; Wild stones complete combos of other types.");
            return false;
        }

        return true;
    }

    /// <returns>The value-weighted worth of <paramref name="rewards"/>, used to keep tiers monotone.</returns>
    private static long ComboRewardsValue(
        IReadOnlyList<RewardAmount>? rewards,
        string path,
        HashSet<string> rewardTypes,
        IReadOnlyDictionary<string, long> weights,
        Action<string, string> add)
    {
        if (rewards is not { Count: > 0 })
        {
            add(path, "needs at least one reward.");
            return 0;
        }

        UniqueIds(rewards.Select(r => r.RewardType), path, add);
        long value = 0;
        for (int i = 0; i < rewards.Count; i++)
        {
            var reward = rewards[i];
            if (!rewardTypes.Contains(reward.RewardType))
            {
                add(F($"{path}[{i}].rewardType"), $"unknown reward type '{reward.RewardType}'.");
            }

            if (reward.Amount <= 0)
            {
                add(F($"{path}[{i}].amount"), "combo rewards must be greater than zero.");
                continue;
            }

            try
            {
                value = checked(value + reward.Amount * weights.GetValueOrDefault(reward.RewardType, 1));
            }
            catch (OverflowException)
            {
                add(F($"{path}[{i}].amount"), "is too large.");
            }
        }

        return value;
    }

    /// <summary>Spec 3.1 and 3.4: reaction abilities are data rules with bounded reach, targets and strength.</summary>
    private static void ValidateReactions(GameConfig config, Action<string, string> add)
    {
        for (int i = 0; i < config.Abilities.Count; i++)
        {
            var ability = config.Abilities[i];
            string path = F($"abilities[{i}].reaction");
            if (!KnownAbilities.IsReaction(ability.Id))
            {
                if (ability.Reaction is not null)
                {
                    add(path, $"only reaction abilities ({KnownAbilities.FireBurst}, {KnownAbilities.LightningStrike}, {KnownAbilities.ChainReplay}, {KnownAbilities.MagnetPull}, {KnownAbilities.EchoBurst}, {KnownAbilities.BombBlast}) take reaction parameters.");
                }

                continue;
            }

            if (ability.Reaction is not { } rule)
            {
                add(path, "is required for reaction abilities.");
                continue;
            }

            void Require(int? value, string name, int minimum, int maximum)
            {
                if (value is null)
                {
                    add(F($"{path}.{name}"), $"is required for {ability.Id}.");
                }
                else if (value < minimum || value > maximum)
                {
                    add(F($"{path}.{name}"), F($"must be between {minimum} and {maximum}."));
                }
            }

            void Forbid(object? value, string name)
            {
                if (value is not null)
                {
                    add(F($"{path}.{name}"), $"is not used by {ability.Id}.");
                }
            }

            switch (ability.Id)
            {
                case KnownAbilities.FireBurst:
                    Require(rule.Radius, "radius", 1, MaxReactionRadius);
                    Require(rule.MinPercent, "minPercent", 1, MaxReactionPercent);
                    Require(rule.MaxPercent, "maxPercent", 1, MaxReactionPercent);
                    if (rule.MinPercent is { } min && rule.MaxPercent is { } max && max < min)
                    {
                        add(path + ".maxPercent", "must be at least minPercent.");
                    }

                    Forbid(rule.Targets, "targets");
                    Forbid(rule.Percent, "percent");
                    CheckEligible(config, rule, path, add);
                    break;
                case KnownAbilities.LightningStrike:
                    Require(rule.Radius, "radius", 1, MaxReactionRadius);
                    Require(rule.Targets, "targets", 1, MaxReactionTargets);
                    Require(rule.Percent, "percent", 1, MaxReactionPercent);
                    Forbid(rule.MinPercent, "minPercent");
                    Forbid(rule.MaxPercent, "maxPercent");
                    CheckEligible(config, rule, path, add);
                    break;
                case KnownAbilities.Splitter:
                    Require(rule.Targets, "targets", 1, MaxReactionTargets);
                    Require(rule.Percent, "percent", 1, MaxReactionPercent);
                    Forbid(rule.Radius, "radius");
                    Forbid(rule.MinPercent, "minPercent");
                    Forbid(rule.MaxPercent, "maxPercent");
                    Forbid(rule.EligibleStoneIds, "eligibleStoneIds");
                    break;
                case KnownAbilities.MagnetPull:
                    Require(rule.Radius, "radius", 1, MaxReactionRadius);
                    Require(rule.Percent, "percent", 1, MaxReactionPercent);
                    Forbid(rule.Targets, "targets");
                    Forbid(rule.MinPercent, "minPercent");
                    Forbid(rule.MaxPercent, "maxPercent");
                    CheckEligible(config, rule, path, add, allowMystery: true);
                    break;
                case KnownAbilities.EchoBurst:
                case KnownAbilities.BombBlast:
                    Require(rule.Targets, "targets", 1, MaxReactionTargets);
                    Forbid(rule.Radius, "radius");
                    Forbid(rule.Percent, "percent");
                    Forbid(rule.MinPercent, "minPercent");
                    Forbid(rule.MaxPercent, "maxPercent");
                    Forbid(rule.EligibleStoneIds, "eligibleStoneIds");
                    break;
                default:
                    Require(rule.Targets, "targets", 1, MaxChainReplay);
                    Forbid(rule.Radius, "radius");
                    Forbid(rule.Percent, "percent");
                    Forbid(rule.MinPercent, "minPercent");
                    Forbid(rule.MaxPercent, "maxPercent");
                    Forbid(rule.EligibleStoneIds, "eligibleStoneIds");
                    break;
            }
        }
    }

    /// <summary>Fire and Lightning scale base rewards, so their targets must be stones that have some; a Magnet may also copy a Mystery outcome.</summary>
    private static void CheckEligible(GameConfig config, ReactionRule rule, string path, Action<string, string> add, bool allowMystery = false)
    {
        if (rule.EligibleStoneIds is not { } ids)
        {
            return;
        }

        if (ids.Count == 0)
        {
            add(path + ".eligibleStoneIds", "must not be empty; omit it to target every stone with base rewards.");
        }

        UniqueIds(ids, path + ".eligibleStoneIds", add);
        for (int j = 0; j < ids.Count; j++)
        {
            var stone = config.FindStone(ids[j]);
            if (stone is null)
            {
                add(F($"{path}.eligibleStoneIds[{j}]"), $"references unknown stone '{ids[j]}'.");
            }
            else if (stone.BaseRewards.Count == 0 && !(allowMystery && stone.MysteryPoolId is not null))
            {
                add(F($"{path}.eligibleStoneIds[{j}]"), $"stone '{ids[j]}' has no base rewards to scale.");
            }
        }
    }

    /// <summary>FreezeBank banks positive, capped amounts; every banked reward type needs its cap (no infinite stack).</summary>
    private static void ValidateFreeze(GameConfig config, HashSet<string> rewardTypes, Action<string, string> add)
    {
        for (int i = 0; i < config.Abilities.Count; i++)
        {
            var ability = config.Abilities[i];
            string path = F($"abilities[{i}].freeze");
            bool isFreeze = string.Equals(ability.Id, KnownAbilities.FreezeBank, StringComparison.Ordinal);
            if (!isFreeze)
            {
                if (ability.Freeze is not null)
                {
                    add(path, $"only {KnownAbilities.FreezeBank} takes freeze parameters.");
                }

                continue;
            }

            if (ability.Freeze is not { } rule)
            {
                add(path, $"is required for {KnownAbilities.FreezeBank}.");
                continue;
            }

            PositiveAmounts(rule.Rewards, path + ".rewards", rewardTypes, add, required: true);
            PositiveAmounts(rule.BankCap, path + ".bankCap", rewardTypes, add, required: true);
            foreach (var reward in rule.Rewards)
            {
                long cap = WalletMath.AmountOf(rule.BankCap, reward.RewardType);
                if (cap < reward.Amount)
                {
                    add(path + ".bankCap", $"must hold at least one Freeze stone's {reward.RewardType}; every banked type needs a cap.");
                }
            }
        }
    }

    /// <summary>Spec 2.2-2.4 and 6.4: levels rise one at a time, Charge is always positive and bounded, the multiplier is capped.</summary>
    private static void ValidateProgression(GameConfig config, HashSet<string> rewardTypes, Action<string, string> add)
    {
        var rules = config.Progression;
        if (rules.Levels.Count > MaxLevels)
        {
            add("progression.levels", F($"must have at most {MaxLevels} levels."));
        }

        int previousLevel = rules.StartingLevel;
        long previousCharge = 0;
        for (int i = 0; i < rules.Levels.Count; i++)
        {
            var threshold = rules.Levels[i];
            string path = F($"progression.levels[{i}]");
            if (threshold.Level != previousLevel + 1)
            {
                add(path + ".level", F($"must be {previousLevel + 1}: levels rise one at a time from the starting level."));
            }

            if (threshold.LifetimeCharge <= previousCharge || threshold.LifetimeCharge > MaxChargeAmount)
            {
                add(path + ".lifetimeCharge", F($"must be above the previous threshold ({previousCharge}) and at most {MaxChargeAmount}."));
            }

            previousLevel = Math.Max(previousLevel, threshold.Level);
            previousCharge = Math.Max(previousCharge, threshold.LifetimeCharge);
        }

        // Without levels the level never changes, so a locked stone simply stays locked (Phase 1 behaviour). With a level
        // curve every level is reachable, so any unlock level can be drawn eventually.
        if (rules.Levels.Count > 0 && rules.LevelCurve is null)
        {
            int maxLevel = ChargeMath.MaxLevel(rules);
            for (int i = 0; i < config.Stones.Count; i++)
            {
                if (config.Stones[i].Enabled && config.Stones[i].UnlockLevel > maxLevel)
                {
                    add(F($"stones[{i}].unlockLevel"), F($"is above the highest level ({maxLevel}); the stone could never be drawn."));
                }
            }
        }

        if (rules.LevelCurve is { } curve)
        {
            // Every endless level must cost Charge, so levels strictly rise and the level search stays exact.
            RequireRange(curve.StepCharge, 1, MaxChargeAmount, "progression.levelCurve.stepCharge", add);
            RequireRange(curve.StepIncrease, 0, MaxChargeAmount, "progression.levelCurve.stepIncrease", add);
        }

        if (rules.Charge is { } charge)
        {
            // Spec 1.4: every qualifying TOPPLE gives tangible progress.
            RequireRange(charge.Completion, 1, 1_000, "progression.charge.completion", add);
            RequireRange(charge.LengthFactor, 0, 100, "progression.charge.lengthFactor", add);
            RequireRange(charge.ChainDepthCap, 0, Math.Max(0, config.Caps.MaxActivationDepth), "progression.charge.chainDepthCap", add);
            RequireRange(charge.CapPerTopple, Math.Max(1, charge.Completion), 100_000, "progression.charge.capPerTopple", add);
            if (charge.ComboTierPoints.Count is < 1 or > 10)
            {
                add("progression.charge.comboTierPoints", "needs 1 to 10 values (points of tier 1, 2, ...).");
            }

            for (int i = 0; i < charge.ComboTierPoints.Count; i++)
            {
                RequireRange(charge.ComboTierPoints[i], 0, 1_000, F($"progression.charge.comboTierPoints[{i}]"), add);
                if (i > 0 && charge.ComboTierPoints[i] < charge.ComboTierPoints[i - 1])
                {
                    add(F($"progression.charge.comboTierPoints[{i}]"), "a higher tier must be worth at least as much as the tier below it.");
                }
            }
        }

        if (rules.CapacityUpgrade is { } upgrade)
        {
            RequireRange(upgrade.Step, 1, Math.Max(1, config.Turns.MaxCapacity ?? int.MaxValue), "progression.capacityUpgrade.step", add);
            RequireRange(upgrade.BaseCost, 1, MaxChargeAmount, "progression.capacityUpgrade.baseCost", add);
            RequireRange(upgrade.CostIncrease, 0, MaxChargeAmount, "progression.capacityUpgrade.costIncrease", add);
            if (config.Turns.MaxCapacity is int maxCapacity2 && maxCapacity2 <= config.Turns.StartingCapacity)
            {
                add("progression.capacityUpgrade", "turns.maxCapacity must be above turns.startingCapacity for upgrades to exist.");
            }
        }

        if (rules.Multiplier is { } multiplier)
        {
            RequireRange(multiplier.MaxBonusBasisPoints, 1, MaxMultiplierBonusBasisPoints, "progression.multiplier.maxBonusBasisPoints", add);
            RequireRange(multiplier.StepBasisPoints, 1, Math.Max(1, multiplier.MaxBonusBasisPoints), "progression.multiplier.stepBasisPoints", add);
            RequireRange(multiplier.MaxBonusPerLevelBasisPoints, 0, MaxMultiplierBonusBasisPoints, "progression.multiplier.maxBonusPerLevelBasisPoints", add);
            if (multiplier.EligibleRewardTypes.Count == 0)
            {
                add("progression.multiplier.eligibleRewardTypes", "must name at least one reward type; the multiplier never applies to every currency by default.");
            }

            UniqueIds(multiplier.EligibleRewardTypes, "progression.multiplier.eligibleRewardTypes", add);
            for (int i = 0; i < multiplier.EligibleRewardTypes.Count; i++)
            {
                if (!rewardTypes.Contains(multiplier.EligibleRewardTypes[i]))
                {
                    add(F($"progression.multiplier.eligibleRewardTypes[{i}]"), $"unknown reward type '{multiplier.EligibleRewardTypes[i]}'.");
                }
            }
        }

        if (rules.LevelUp is { } levelUp)
        {
            // A level that exists only to be passed would be no progress: every listed reward must be positive at level 2.
            if (levelUp.Rewards.Count == 0)
            {
                add("progression.levelUp.rewards", "must list at least one reward; a level-up always pays something.");
            }

            UniqueIds(levelUp.Rewards.Select(r => r.RewardType), "progression.levelUp.rewards", add);
            for (int i = 0; i < levelUp.Rewards.Count; i++)
            {
                var reward = levelUp.Rewards[i];
                string path = F($"progression.levelUp.rewards[{i}]");
                if (!rewardTypes.Contains(reward.RewardType))
                {
                    add(path + ".rewardType", $"unknown reward type '{reward.RewardType}'.");
                }

                RequireRange(reward.BaseAmount, 0, LevelUps.MaxAmountPart, path + ".baseAmount", add);
                RequireRange(reward.AmountPerLevel, 0, LevelUps.MaxAmountPart, path + ".amountPerLevel", add);
                if (reward.BaseAmount + reward.AmountPerLevel <= 0)
                {
                    add(path, "must pay a positive amount from level 2 on.");
                }
            }

            if (rules.Levels.Count == 0 && rules.LevelCurve is null)
            {
                add("progression.levelUp", "needs levels or a level curve; without them no level is ever reached.");
            }
        }

        if (rules.StoneTiers is { } tiers)
        {
            RequireRange(tiers.LevelsPerTier, 1, 1_000, "progression.stoneTiers.levelsPerTier", add);
            RequireRange(tiers.BonusBasisPointsPerTier, 1, 10_000, "progression.stoneTiers.bonusBasisPointsPerTier", add);
            if (tiers.EligibleRewardTypes.Count == 0)
            {
                add("progression.stoneTiers.eligibleRewardTypes", "must name at least one reward type.");
            }

            UniqueIds(tiers.EligibleRewardTypes, "progression.stoneTiers.eligibleRewardTypes", add);
            for (int i = 0; i < tiers.EligibleRewardTypes.Count; i++)
            {
                if (!rewardTypes.Contains(tiers.EligibleRewardTypes[i]))
                {
                    add(F($"progression.stoneTiers.eligibleRewardTypes[{i}]"), $"unknown reward type '{tiers.EligibleRewardTypes[i]}'.");
                }
            }
        }
    }

    /// <summary>
    /// Spec 6.3 and 12: a claim always pays something positive, and every target can be met. A template whose stones can
    /// never be drawn, or that needs more stone types or stones than a sequence can have, is an impossible target.
    /// </summary>
    private static void ValidatePerfectTopple(GameConfig config, HashSet<string> rewardTypes, Action<string, string> add)
    {
        if (config.PerfectTopple is not { } perfect)
        {
            return;
        }

        PositiveAmounts(perfect.Rewards, "perfectTopple.rewards", rewardTypes, add, required: false);
        RequireRange(perfect.Charge, 0, 100_000, "perfectTopple.charge", add);
        if (perfect.Rewards.Count == 0 && perfect.Charge <= 0)
        {
            add("perfectTopple", "a claimed target must pay rewards or Charge.");
        }

        if (perfect.Targets.Count == 0)
        {
            add("perfectTopple.targets", "must not be empty.");
        }

        UniqueIds(perfect.Targets.Select(t => t.Id), "perfectTopple.targets", add);
        int maxLevel = ChargeMath.MaxLevel(config.Progression);
        for (int i = 0; i < perfect.Targets.Count; i++)
        {
            var template = perfect.Targets[i];
            string path = F($"perfectTopple.targets[{i}]");
            RequireRange(template.Weight, 1, 1_000_000, path + ".weight", add);
            if (template.MinLength is { } minLength && (minLength < 1 || minLength > config.Sequence.MaxTechnicalLength))
            {
                add(path + ".minLength", "must be between 1 and maxTechnicalLength.");
            }

            switch (template.Kind)
            {
                case PerfectTargetKinds.CountAtLeast:
                case PerfectTargetKinds.Adjacent:
                    if (template.StoneId is null || config.FindStone(template.StoneId) is null)
                    {
                        add(path + ".stoneId", $"must name a stone of this config for {template.Kind}.");
                    }

                    RequireRange(template.Count, template.Kind == PerfectTargetKinds.Adjacent ? 2 : 1, config.Sequence.MaxTechnicalLength, path + ".count", add);
                    break;
                case PerfectTargetKinds.DistinctTypes:
                    if (template.StoneId is not null)
                    {
                        add(path + ".stoneId", "is not used by DistinctTypes.");
                    }

                    RequireRange(template.Count, 2, Math.Max(2, config.Stones.Count), path + ".count", add);
                    break;
                default:
                    add(path + ".kind", $"unknown target kind '{template.Kind}'; use {string.Join(", ", PerfectTargetKinds.All)}.");
                    continue;
            }

            if (!PerfectTargets.IsFeasible(template, config, maxLevel))
            {
                add(path, $"impossible Perfect target '{template.Id}': it can never be met with the stones a player can draw (disabled, never unlocked, or not enough stone types or length).");
            }
        }

        if (perfect.Targets.Count > 0 && !perfect.Targets.Any(t => PerfectTargets.IsFeasible(t, config, config.Progression.StartingLevel)))
        {
            add("perfectTopple.targets", "no target is possible at the starting level, so a new player would have none.");
        }
    }

    /// <summary>Spec 6.2: positive-only pool, capped ranks (no infinite stack), a positive surplus, bounded effects.</summary>
    private static void ValidateLegacy(GameConfig config, HashSet<string> rewardTypes, Action<string, string> add)
    {
        if (config.Legacy is not { } legacy)
        {
            return;
        }

        RequireRange(legacy.Slots, 1, MaxLegacySlots, "legacy.slots", add);
        RequireRange(legacy.SurplusCharge, 1, 100_000, "legacy.surplusCharge", add);
        if (legacy.Cards is { } cards)
        {
            RequireRange(cards.CopiesBase, 1, 1_000, "legacy.cards.copiesBase", add);
            RequireRange(cards.CopiesIncrease, 0, 1_000, "legacy.cards.copiesIncrease", add);
        }

        if (legacy.Items.Count == 0)
        {
            add("legacy.items", "must not be empty.");
        }

        UniqueIds(legacy.Items.Select(i => i.Id), "legacy.items", add);
        for (int i = 0; i < legacy.Items.Count; i++)
        {
            var item = legacy.Items[i];
            string path = F($"legacy.items[{i}]");
            if (!StoneRarities.All.Contains(item.Rarity, StringComparer.Ordinal))
            {
                add(path + ".rarity", $"unknown rarity '{item.Rarity}'.");
            }

            RequireRange(item.MaxRank, 1, MaxLegacyRank, path + ".maxRank", add);
            ValidateLegacyEffect(config, item, path + ".effect", rewardTypes, add);
        }

        if (legacy.Pool.Count == 0)
        {
            add("legacy.pool", "must not be empty: a Legacy stone always reveals a positive item.");
        }

        UniqueIds(legacy.Pool.Select(p => p.ItemId), "legacy.pool", add);
        for (int i = 0; i < legacy.Pool.Count; i++)
        {
            var entry = legacy.Pool[i];
            if (legacy.FindItem(entry.ItemId) is null)
            {
                add(F($"legacy.pool[{i}].itemId"), $"references unknown item '{entry.ItemId}'.");
            }

            RequireRange(entry.Weight, 1, 1_000_000, F($"legacy.pool[{i}].weight"), add);
        }
    }

    private static void ValidateLegacyEffect(GameConfig config, LegacyItemDefinition item, string path, HashSet<string> rewardTypes, Action<string, string> add)
    {
        var effect = item.Effect;
        int maxRank = Math.Clamp(item.MaxRank, 1, MaxLegacyRank);
        bool cards = config.Legacy?.Cards is not null;
        // The largest value an effect can reach: perRank x maxRank, or with endless Legacy card levels just under twice that.
        long Top(long perRank) => cards ? (2 * perRank * maxRank) - 1 : perRank * maxRank;
        var used = new HashSet<string>(StringComparer.Ordinal);
        void Need(object? value, string name)
        {
            used.Add(name);
            if (value is null)
            {
                add(F($"{path}.{name}"), $"is required for {effect.Kind}.");
            }
        }

        ReactionRule? ReactionOf(string? abilityId, params string[] allowed)
        {
            if (abilityId is null || !allowed.Contains(abilityId, StringComparer.Ordinal) || config.FindAbility(abilityId)?.Reaction is not { } rule)
            {
                add(path + ".abilityId", $"must be a configured reaction ability: {string.Join(" or ", allowed)}.");
                return null;
            }

            return rule;
        }

        switch (effect.Kind)
        {
            case LegacyEffectKinds.RewardBonus:
                Need(effect.RewardType, "rewardType");
                Need(effect.PercentPerRank, "percentPerRank");
                Need(effect.CapPerRank, "capPerRank");
                if (effect.RewardType is { } type && !rewardTypes.Contains(type))
                {
                    add(path + ".rewardType", $"unknown reward type '{type}'.");
                }

                if (effect.PercentPerRank is { } percent && (percent < 1 || Top(percent) > 100))
                {
                    add(path + ".percentPerRank", "must be at least 1, and at the highest rank at most 100% of the base rewards.");
                }

                if (effect.CapPerRank is { } cap)
                {
                    RequireRange(cap, 1, MaxRewardAmount / (cards ? 2 * maxRank : maxRank), path + ".capPerRank", add);
                }

                break;
            case LegacyEffectKinds.ReactionBoost:
                Need(effect.AbilityId, "abilityId");
                Need(effect.PercentPerRank, "percentPerRank");
                if (ReactionOf(effect.AbilityId, KnownAbilities.LightningStrike, KnownAbilities.MagnetPull) is { Percent: { } basePercent }
                    && effect.PercentPerRank is { } boost && (boost < 1 || basePercent + Top(boost) > MaxReactionPercent))
                {
                    add(path + ".percentPerRank", F($"must be at least 1, and the boosted percent at the highest rank at most {MaxReactionPercent}."));
                }

                break;
            case LegacyEffectKinds.DrawWeight:
                Need(effect.StoneId, "stoneId");
                Need(effect.WeightPerRank, "weightPerRank");
                if (effect.StoneId is { } stoneId && config.FindStone(stoneId) is not { Enabled: true })
                {
                    add(path + ".stoneId", $"must name an enabled stone; '{stoneId}' is not one.");
                }
                else if (effect.StoneId is not null && effect.WeightPerRank is { } weight
                    && (weight < 1 || config.FindStone(effect.StoneId)!.Weight + Top(weight) > 1_000_000))
                {
                    add(path + ".weightPerRank", "must be at least 1, and the boosted weight at most 1000000.");
                }

                break;
            case LegacyEffectKinds.ReplayBoost:
                Need(effect.AbilityId, "abilityId");
                Need(effect.TargetsPerRank, "targetsPerRank");
                if (ReactionOf(effect.AbilityId, KnownAbilities.ChainReplay) is { Targets: { } targets }
                    && effect.TargetsPerRank is { } extra && (extra < 1 || targets + Top(extra) > MaxChainReplay))
                {
                    add(path + ".targetsPerRank", F($"must be at least 1, and a Chain may replay at most {MaxChainReplay} stones even at the highest rank (spec 3.4)."));
                }

                break;
            case LegacyEffectKinds.LuckyBonus:
                Need(effect.ChancePercentPerRank, "chancePercentPerRank");
                Need(effect.MysteryPoolId, "mysteryPoolId");
                if (effect.ChancePercentPerRank is { } chance && (chance < 1 || Top(chance) > 100))
                {
                    add(path + ".chancePercentPerRank", "must be at least 1, and at the highest rank at most 100%.");
                }

                if (effect.MysteryPoolId is { } poolId && config.FindPool(poolId) is null)
                {
                    add(path + ".mysteryPoolId", $"references unknown Mystery pool '{poolId}'.");
                }

                break;
            default:
                add(path + ".kind", $"unknown effect kind '{effect.Kind}'; use {string.Join(", ", LegacyEffectKinds.All)}.");
                return;
        }

        foreach (var (name, value) in new (string, object?)[]
        {
            ("rewardType", effect.RewardType), ("percentPerRank", effect.PercentPerRank), ("capPerRank", effect.CapPerRank),
            ("abilityId", effect.AbilityId), ("stoneId", effect.StoneId), ("weightPerRank", effect.WeightPerRank),
            ("targetsPerRank", effect.TargetsPerRank), ("chancePercentPerRank", effect.ChancePercentPerRank), ("mysteryPoolId", effect.MysteryPoolId),
        })
        {
            if (value is not null && !used.Contains(name))
            {
                add(F($"{path}.{name}"), $"is not used by {effect.Kind}.");
            }
        }
    }

    /// <summary>Optional amounts that, when given, are unique per reward type, known and strictly positive.</summary>
    private static void PositiveAmounts(IReadOnlyList<RewardAmount> amounts, string path, HashSet<string> rewardTypes, Action<string, string> add, bool required)
    {
        if (required && amounts.Count == 0)
        {
            add(path, "needs at least one amount.");
        }

        UniqueIds(amounts.Select(a => a.RewardType), path, add);
        for (int i = 0; i < amounts.Count; i++)
        {
            if (!rewardTypes.Contains(amounts[i].RewardType))
            {
                add(F($"{path}[{i}].rewardType"), $"unknown reward type '{amounts[i].RewardType}'.");
            }

            if (amounts[i].Amount <= 0 || amounts[i].Amount > MaxRewardAmount)
            {
                add(F($"{path}[{i}].amount"), F($"must be between 1 and {MaxRewardAmount}."));
            }
        }
    }

    private static void RequireRange(long value, long minimum, long maximum, string path, Action<string, string> add)
    {
        if (value < minimum || value > maximum)
        {
            add(path, F($"must be between {minimum} and {maximum}."));
        }
    }

    private static void ValidateAnimation(AnimationRules animation, Action<string, string> add)
    {
        if (animation.NormalTargetDurationMs <= 0 || animation.NormalTargetDurationMs > 60_000)
        {
            add("animation.normalTargetDurationMs", "must be between 1 and 60000.");
        }

        if (animation.MinStoneIntervalMs <= 0 || animation.MaxStoneIntervalMs < animation.MinStoneIntervalMs || animation.MaxStoneIntervalMs > 5_000)
        {
            add("animation.minStoneIntervalMs", "must satisfy 0 < minStoneIntervalMs <= maxStoneIntervalMs <= 5000.");
        }

        if (animation.FallDurationMs <= 0 || animation.FallDurationMs > 5_000)
        {
            add("animation.fallDurationMs", "must be between 1 and 5000.");
        }

        if (animation.RewardDelayMs < 0 || animation.RewardDelayMs > 5_000 || animation.SummaryDelayMs < 0 || animation.SummaryDelayMs > 5_000)
        {
            add("animation.rewardDelayMs", "reward and summary delays must be between 0 and 5000.");
        }

        if (animation.ComboDelayMs < 0 || animation.ComboDelayMs > 5_000)
        {
            add("animation.comboDelayMs", "must be between 0 and 5000.");
        }

        if (animation.ReactionStepMs < 0 || animation.ReactionStepMs > 2_000)
        {
            add("animation.reactionStepMs", "must be between 0 and 2000.");
        }

        if (animation.BonusStageMs < 0 || animation.BonusStageMs > 2_000)
        {
            add("animation.bonusStageMs", "must be between 0 and 2000.");
        }

        if (!(animation.FastSpeedFactor > 0 && animation.FastSpeedFactor <= MaxFastSpeedFactor))
        {
            add("animation.fastSpeedFactor", F($"must be greater than 0 and at most {MaxFastSpeedFactor}."));
        }
    }

    private static HashSet<string> UniqueIds(IEnumerable<string> ids, string path, Action<string, string> add)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        var caseInsensitive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        foreach (string id in ids)
        {
            if (!IsId(id))
            {
                add(F($"{path}[{index}]"), $"'{id}' is not a valid identifier.");
            }

            if (!caseInsensitive.Add(id))
            {
                add(F($"{path}[{index}]"), $"duplicate id '{id}'.");
            }

            set.Add(id);
            index++;
        }

        return set;
    }

    private static bool IsId(string? value) => value is not null && IdRegex().IsMatch(value);

    private static string F(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9-]{0,39}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdRegex();
}


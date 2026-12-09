using System.Globalization;

namespace DominoRush.Domain;

/// <summary>Topple Charge (spec 2.4) and the levels it reaches (spec 2.2). Integer math only.</summary>
public static class ChargeMath
{
    /// <summary>
    /// The award of one TOPPLE. Only a qualifying TOPPLE earns Charge: the capped formula plus the Charge of a
    /// claimed Perfect target and of Legacy drops whose item is already at its highest rank.
    /// </summary>
    public static ChargeAward Award(
        int length,
        int minimumQualifyingLength,
        IReadOnlyList<ComboAchievement> paidCombos,
        IReadOnlyList<ReactionBurst> reactions,
        ChargeRules? rules,
        int perfectCharge,
        int legacyCharge)
    {
        bool qualifying = length >= minimumQualifyingLength;
        if (!qualifying)
        {
            return new ChargeAward(false, 0, 0, 0, 0, 0, rules?.CapPerTopple ?? 0, 0, 0, 0, 0);
        }

        int completion = 0, lengthScore = 0, tierPoints = 0, depth = 0, formula = 0, capped = 0;
        if (rules is not null)
        {
            completion = rules.Completion;
            lengthScore = checked((int)ISqrt(checked((long)rules.LengthFactor * rules.LengthFactor * length)));
            foreach (var combo in paidCombos)
            {
                tierPoints = checked(tierPoints + TierPoints(rules, combo.Tier));
            }

            depth = Math.Min(reactions.Select(r => r.Depth).DefaultIfEmpty(0).Max(), rules.ChainDepthCap);
            formula = checked(completion + lengthScore + tierPoints + depth);
            capped = Math.Min(rules.CapPerTopple, formula);
        }

        return new ChargeAward(true, completion, lengthScore, tierPoints, depth, formula, rules?.CapPerTopple ?? 0, capped, perfectCharge, legacyCharge, checked(capped + perfectCharge + legacyCharge));
    }

    /// <summary>Points of one paid combo; tiers above the configured list use its last value.</summary>
    public static int TierPoints(ChargeRules rules, int tier) =>
        rules.ComboTierPoints.Count == 0 ? 0 : rules.ComboTierPoints[Math.Clamp(tier, 1, rules.ComboTierPoints.Count) - 1];

    /// <summary>floor(sqrt(value)) exactly, so floor(sqrt(length) x factor) = ISqrt(factor^2 x length) has no rounding drift.</summary>
    public static long ISqrt(long value)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        long root = (long)Math.Sqrt(value);
        while (root * root > value)
        {
            root--;
        }

        while ((root + 1) * (root + 1) <= value)
        {
            root++;
        }

        return root;
    }

    /// <summary>The level a lifetime Charge reaches; without thresholds or a curve the level stays at the starting level.</summary>
    public static int LevelFor(ProgressionRules rules, long lifetimeCharge)
    {
        int level = rules.StartingLevel;
        foreach (var threshold in rules.Levels)
        {
            if (lifetimeCharge >= threshold.LifetimeCharge)
            {
                level = Math.Max(level, threshold.Level);
            }
        }

        if (rules.LevelCurve is { } curve)
        {
            var (baseLevel, baseCharge) = CurveBase(rules);
            if (lifetimeCharge >= baseCharge)
            {
                // The largest k whose threshold is reached; thresholds strictly rise, so binary search is exact.
                long low = 0, high = int.MaxValue - (long)baseLevel;
                while (low < high)
                {
                    long mid = low + ((high - low + 1) / 2);
                    if (CurveValue(curve, baseCharge, mid) <= lifetimeCharge)
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid - 1;
                    }
                }

                level = Math.Max(level, (int)(baseLevel + low));
            }
        }

        return level;
    }

    /// <summary>The highest level a player can reach; <see cref="int.MaxValue"/> when the levels never end.</summary>
    public static int MaxLevel(ProgressionRules rules) =>
        rules.LevelCurve is not null ? int.MaxValue : HighestListedLevel(rules);

    public static int HighestListedLevel(ProgressionRules rules) =>
        rules.Levels.Count == 0 ? rules.StartingLevel : Math.Max(rules.StartingLevel, rules.Levels.Max(l => l.Level));

    /// <summary>
    /// The highest level that still changes what a player draws or can target: the listed levels and every unlock.
    /// Above it only the curve continues, so tools that show every level stop here.
    /// </summary>
    public static int ContentLevel(GameConfig config) =>
        Math.Max(HighestListedLevel(config.Progression), config.Stones.Where(s => s.Enabled).Select(s => s.UnlockLevel).DefaultIfEmpty(1).Max());

    /// <summary>Lifetime Charge that reaches <paramref name="level"/>; 0 at or below the starting level, null if unreachable.</summary>
    public static long? ThresholdOf(ProgressionRules rules, int level)
    {
        if (level <= rules.StartingLevel)
        {
            return 0;
        }

        if (rules.Levels.FirstOrDefault(l => l.Level == level) is { } listed)
        {
            return listed.LifetimeCharge;
        }

        if (rules.LevelCurve is not { } curve)
        {
            return null;
        }

        var (baseLevel, baseCharge) = CurveBase(rules);
        if (level <= baseLevel)
        {
            return null;
        }

        // A threshold beyond the range of lifetime Charge can never be reached.
        Int128 value = CurveValue(curve, baseCharge, (long)level - baseLevel);
        return value > long.MaxValue ? null : (long)value;
    }

    /// <summary>Technical ceiling of any level's multiplier cap (x101): far above play, far below overflow.</summary>
    public const int MultiplierSafetyCapBasisPoints = 1_000_000;

    /// <summary>The Topple Multiplier cap at <paramref name="level"/>: the base cap plus the configured rise per level (ADR-0015).</summary>
    public static int MultiplierCap(ProgressionRules rules, int level)
    {
        if (rules.Multiplier is not { } multiplier)
        {
            return 0;
        }

        long cap = multiplier.MaxBonusBasisPoints + ((long)multiplier.MaxBonusPerLevelBasisPoints * Math.Max(0, (long)level - rules.StartingLevel));
        return (int)Math.Min(cap, MultiplierSafetyCapBasisPoints);
    }

    /// <summary>The next level above <paramref name="level"/> and the lifetime Charge it needs; null at the top.</summary>
    public static LevelThreshold? NextLevel(ProgressionRules rules, int level)
    {
        if (rules.Levels.Where(l => l.Level > level).OrderBy(l => l.Level).FirstOrDefault() is { } listed)
        {
            return listed;
        }

        return level < int.MaxValue && rules.LevelCurve is not null && ThresholdOf(rules, level + 1) is { } charge
            ? new LevelThreshold(level + 1, charge)
            : null;
    }

    /// <summary>The curve starts after the last listed level (or the starting level at 0 Charge).</summary>
    private static (int Level, long Charge) CurveBase(ProgressionRules rules) =>
        rules.Levels.Count == 0
            ? (rules.StartingLevel, 0)
            : (HighestListedLevel(rules), rules.Levels.Max(l => l.LifetimeCharge));

    /// <summary><c>base + k x step + k(k-1)/2 x increase</c>, exact (k is below 2^31, so it fits Int128).</summary>
    private static Int128 CurveValue(LevelCurveRules curve, long baseCharge, long k) =>
        baseCharge + ((Int128)k * curve.StepCharge) + ((Int128)k * (k - 1) / 2 * curve.StepIncrease);
}

/// <param name="Index">Upgrades bought before this one.</param>
public sealed record CapacityUpgradeQuote(int Index, long Cost, int Step, int CapacityBefore, int CapacityAfter);

/// <summary>Turn capacity upgrades bought with Charge (spec 2.2, 2.3).</summary>
public static class CapacityUpgrades
{
    /// <summary>The next upgrade, or null when the config has none or capacity is already at its maximum.</summary>
    public static CapacityUpgradeQuote? Next(PlayerState state, GameConfig config)
    {
        if (config.Progression.CapacityUpgrade is not { } rules)
        {
            return null;
        }

        int capacity = state.TurnWallet.Capacity;
        int? ceiling = config.Turns.MaxCapacity;
        if (ceiling is int maximum && capacity >= maximum)
        {
            return null;
        }

        int step = ceiling is int room ? Math.Min(rules.Step, room - capacity) : rules.Step;
        // An unbounded wallet can still not exceed int.MaxValue; stop there instead of overflowing.
        if (step <= 0 || capacity > int.MaxValue - step)
        {
            return null;
        }

        long cost = checked(rules.BaseCost + (state.Progression.CapacityUpgrades * rules.CostIncrease));
        return new CapacityUpgradeQuote(state.Progression.CapacityUpgrades, cost, step, capacity, capacity + step);
    }

    /// <summary>
    /// Spends the Charge and raises capacity by one step. Regeneration is settled at the old capacity first, and the
    /// new room is not filled (spec 2.3): only regeneration fills it, one turn per interval.
    /// </summary>
    public static GameResult<PlayerState> Apply(PlayerState state, GameConfig config, DateTimeOffset now)
    {
        if (config.Progression.CapacityUpgrade is null)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "The active configuration has no capacity upgrades.");
        }

        if (Next(state, config) is not { } quote)
        {
            string message = config.Turns.MaxCapacity is int maximum
                ? string.Create(CultureInfo.InvariantCulture, $"Turn capacity is already at the maximum of {maximum}.")
                : "Turn capacity is unbounded.";
            return new GameError(
                GameErrorCode.CapacityAtMaximum,
                message,
                new Dictionary<string, object?> { ["capacity"] = state.TurnWallet.Capacity, ["maxCapacity"] = config.Turns.MaxCapacity });
        }

        if (state.Progression.Charge < quote.Cost)
        {
            return new GameError(
                GameErrorCode.NotEnoughCharge,
                string.Create(CultureInfo.InvariantCulture, $"The upgrade costs {quote.Cost} Charge; {state.Progression.Charge} is available."),
                new Dictionary<string, object?> { ["charge"] = state.Progression.Charge, ["cost"] = quote.Cost });
        }

        var settled = TurnMath.Regenerate(state.TurnWallet, now);
        var progression = state.Progression;
        return GameResult<PlayerState>.Ok(state with
        {
            Revision = state.Revision + 1,
            TurnWallet = settled with { Capacity = quote.CapacityAfter },
            Progression = progression with
            {
                Charge = progression.Charge - quote.Cost,
                ChargeSpent = checked(progression.ChargeSpent + quote.Cost),
                CapacityUpgrades = progression.CapacityUpgrades + 1,
                CapacityGained = checked(progression.CapacityGained + quote.Step),
            },
        });
    }
}

/// <param name="Current">Progress towards <see cref="Needed"/>, capped at it.</param>
public sealed record PerfectProgress(bool Satisfied, int Current, int Needed, int Length, int MinLength);

/// <summary>
/// Perfect Topple targets (spec 6.3). A target is drawn only from templates whose stones the player can draw at
/// the current level, so it is always feasible; it is generated from its own random context and kept until claimed.
/// </summary>
public static class PerfectTargets
{
    public const string RandomPurpose = "perfect-target";

    public static string RandomContextId(string playerId, int generation) =>
        string.Create(CultureInfo.InvariantCulture, $"perfect|{playerId}|{generation}");

    public static string TargetId(int generation) => string.Create(CultureInfo.InvariantCulture, $"perfect-{generation:D4}");

    public static int MinLengthOf(PerfectTemplate template, GameConfig config) =>
        Math.Max(template.MinLength ?? 0, config.Sequence.MinimumQualifyingLength);

    public static bool IsFeasible(PerfectTemplate template, GameConfig config, int level) =>
        IsFeasible(template.Kind, template.StoneId, template.Count, MinLengthOf(template, config), config, level);

    /// <summary>A stored target stays feasible while its stones can still be drawn at the level under this config.</summary>
    public static bool IsFeasible(PerfectTarget target, GameConfig config, int level) =>
        IsFeasible(target.Kind, target.StoneId, target.Count, target.MinLength, config, level);

    public static PerfectTarget? Generate(GameConfig config, int level, string playerId, int generation, IRandomStreamFactory random)
    {
        if (config.PerfectTopple is not { } rules)
        {
            return null;
        }

        var feasible = rules.Targets
            .Where(t => IsFeasible(t, config, level))
            .OrderBy(t => t.Id, StringComparer.Ordinal)
            .ToList();
        if (feasible.Count == 0)
        {
            return null;
        }

        var stream = random.Create(RandomPurpose, RandomContextId(playerId, generation));
        var template = WeightedDraw.Pick(feasible, t => t.Weight, stream);
        return new PerfectTarget(
            TargetId(generation),
            generation,
            template.Id,
            template.DisplayName,
            template.Kind,
            template.StoneId,
            template.Count,
            MinLengthOf(template, config),
            rules.Rewards.ToList(),
            rules.Charge);
    }

    public static PerfectProgress Evaluate(PerfectTarget target, IReadOnlyList<PlacedStone> stones)
    {
        int current = target.Kind switch
        {
            PerfectTargetKinds.CountAtLeast => stones.Count(s => string.Equals(s.DefinitionId, target.StoneId, StringComparison.Ordinal)),
            PerfectTargetKinds.Adjacent => LongestRun(stones, target.StoneId),
            PerfectTargetKinds.DistinctTypes => stones.Select(s => s.DefinitionId).Distinct(StringComparer.Ordinal).Count(),
            _ => 0,
        };
        current = Math.Min(current, target.Count);
        return new PerfectProgress(current >= target.Count && stones.Count >= target.MinLength, current, target.Count, stones.Count, target.MinLength);
    }

    /// <summary>
    /// Gives a player without a target their first one (a new player, or a save from before Phase 4). Pure: the caller
    /// persists it with its next mutation, and a read shows the same target because its random context is fixed.
    /// </summary>
    public static PlayerState Ensure(PlayerState state, GameConfig config, IRandomStreamFactory random)
    {
        if (state.PerfectTarget is not null || config.PerfectTopple is null)
        {
            return state;
        }

        var target = Generate(config, state.Progression.Level, state.PlayerId, state.Progression.PerfectGeneration, random);
        return target is null
            ? state
            : state with
            {
                PerfectTarget = target,
                Progression = state.Progression with { PerfectGeneration = Math.Max(state.Progression.PerfectGeneration, target.Generation + 1) },
            };
    }

    /// <summary>Player-facing text of a target, for example "15+ stones with 6 Gold".</summary>
    public static string Describe(PerfectTarget target) => target.Kind switch
    {
        PerfectTargetKinds.CountAtLeast => string.Create(CultureInfo.InvariantCulture, $"{target.MinLength}+ stones with {target.Count} {target.StoneId}"),
        PerfectTargetKinds.Adjacent => string.Create(CultureInfo.InvariantCulture, $"{target.Count} {target.StoneId} stones in a row ({target.MinLength}+ stones)"),
        PerfectTargetKinds.DistinctTypes => string.Create(CultureInfo.InvariantCulture, $"{target.Count} different stone types ({target.MinLength}+ stones)"),
        _ => target.DisplayName,
    };

    private static bool IsFeasible(string kind, string? stoneId, int count, int minLength, GameConfig config, int level)
    {
        int maxLength = config.Sequence.MaxTechnicalLength;
        if (count < 1 || count > maxLength || minLength > maxLength)
        {
            return false;
        }

        var drawable = PlaceRules.EligibleStones(config, level);
        return kind switch
        {
            PerfectTargetKinds.CountAtLeast or PerfectTargetKinds.Adjacent =>
                stoneId is not null && drawable.Any(s => string.Equals(s.Id, stoneId, StringComparison.Ordinal)),
            PerfectTargetKinds.DistinctTypes => count <= drawable.Count,
            _ => false,
        };
    }

    private static int LongestRun(IReadOnlyList<PlacedStone> stones, string? stoneId)
    {
        int best = 0, run = 0;
        foreach (var stone in stones)
        {
            run = string.Equals(stone.DefinitionId, stoneId, StringComparison.Ordinal) ? run + 1 : 0;
            best = Math.Max(best, run);
        }

        return best;
    }
}

/// <summary>Legacy items (spec 6.2): the loadout locked into a sequence, its effects, drops and the inventory.</summary>
public static class LegacyItems
{
    /// <summary>Stream purpose of Legacy drops and LuckyBonus rolls at TOPPLE.</summary>
    public const string RandomPurpose = "topple-legacy";

    public static bool IsLegacy(PlacedStone stone) =>
        string.Equals(stone.VisibleAttributes.AbilityId, KnownAbilities.LegacyDrop, StringComparison.Ordinal);

    /// <summary>
    /// A per-level amount at a level. Without Legacy cards: <c>perRank x min(level, maxRank)</c> (v4). With cards every
    /// level up to the full-strength level (maxRank) adds <c>perRank</c>, and the levels after it add
    /// <c>perRank x maxRank x (level - maxRank) / level</c>: always growing, never reaching twice the full-strength value.
    /// </summary>
    public static long Scaled(long perRank, LegacyItemDefinition item, int level, GameConfig config)
    {
        int full = Math.Max(1, item.MaxRank);
        int l = Math.Max(1, level);
        long value = perRank * Math.Min(l, full);
        return config.Legacy?.Cards is null || l <= full
            ? value
            : value + (long)((Int128)perRank * full * (l - full) / l);
    }

    /// <summary>Copies a card at <paramref name="level"/> needs for the next level; 0 without Legacy cards.</summary>
    public static int CopiesForNextLevel(LegacyCardRules? cards, int level) =>
        cards is null || level < 1 ? 0 : (int)Math.Min(int.MaxValue, cards.CopiesBase + ((long)(level - 1) * cards.CopiesIncrease));

    /// <summary>
    /// One revealed item. Without cards: one rank up to maxRank, then surplus Charge (v4). With cards: a new card is level
    /// 1; a duplicate is a copy, and enough copies raise the level by one (the copies are used up).
    /// </summary>
    public static (int Rank, int Copies, int Surplus) Collect(LegacyRules rules, LegacyItemDefinition item, int rank, int copies)
    {
        if (rules.Cards is { } cards)
        {
            if (rank < 1)
            {
                return (1, 0, 0);
            }

            int collected = copies + 1;
            return collected >= CopiesForNextLevel(cards, rank) && rank < int.MaxValue ? (rank + 1, 0, 0) : (rank, collected, 0);
        }

        return rank >= item.MaxRank ? (rank, copies, rules.SurplusCharge) : (rank + 1, copies, 0);
    }

    /// <summary>
    /// The loadout a sequence locks at its first PLACE: the chosen items the player owns and the config defines, with
    /// their current ranks, at most one per item and never more than the slots.
    /// </summary>
    public static IReadOnlyList<LegacySlot> Lock(IReadOnlyList<string> loadout, IReadOnlyList<LegacyItemStack> inventory, GameConfig config)
    {
        if (config.Legacy is not { } rules)
        {
            return [];
        }

        var slots = new List<LegacySlot>();
        foreach (string id in loadout.Distinct(StringComparer.Ordinal))
        {
            if (slots.Count >= rules.Slots)
            {
                break;
            }

            int rank = inventory.FirstOrDefault(i => string.Equals(i.ItemId, id, StringComparison.Ordinal))?.Rank ?? 0;
            if (rules.FindItem(id) is { } item && rank >= 1)
            {
                slots.Add(new LegacySlot(id, rules.Cards is null ? Math.Min(rank, item.MaxRank) : rank, item.DisplayName));
            }
        }

        return slots;
    }

    /// <summary>Equipped items this config defines, with their locked ranks, in slot order.</summary>
    public static IReadOnlyList<(LegacyItemDefinition Item, int Rank)> Effects(IReadOnlyList<LegacySlot>? loadout, GameConfig config)
    {
        if (config.Legacy is not { } rules || loadout is null)
        {
            return [];
        }

        var effects = new List<(LegacyItemDefinition, int)>();
        foreach (var slot in loadout)
        {
            if (rules.FindItem(slot.ItemId) is { } item)
            {
                effects.Add((item, rules.Cards is null ? Math.Clamp(slot.Rank, 1, item.MaxRank) : Math.Max(1, slot.Rank)));
            }
        }

        return effects;
    }

    /// <summary>A stone's draw weight with every equipped DrawWeight bonus for it.</summary>
    public static int DrawWeight(StoneDefinition stone, IReadOnlyList<LegacySlot>? loadout, GameConfig config)
    {
        long weight = stone.Weight;
        foreach (var (item, rank) in Effects(loadout, config))
        {
            if (item.Effect.Kind == LegacyEffectKinds.DrawWeight && string.Equals(item.Effect.StoneId, stone.Id, StringComparison.Ordinal))
            {
                weight += Scaled(item.Effect.WeightPerRank ?? 0, item, rank, config);
            }
        }

        return (int)Math.Min(weight, int.MaxValue);
    }

    /// <summary>
    /// The reaction rules of the config with the equipped ReactionBoost and ReplayBoost effects applied, bounded by the
    /// validator's hard caps; the config itself when nothing applies. Only the TOPPLE engine and the preview use it.
    /// </summary>
    public static GameConfig Boosted(GameConfig config, IReadOnlyList<LegacySlot>? loadout)
    {
        var boosts = Effects(loadout, config)
            .Where(e => e.Item.Effect.Kind is LegacyEffectKinds.ReactionBoost or LegacyEffectKinds.ReplayBoost)
            .ToList();
        if (boosts.Count == 0)
        {
            return config;
        }

        var abilities = config.Abilities.Select(ability =>
        {
            if (ability.Reaction is not { } rule)
            {
                return ability;
            }

            int percent = (int)Math.Min(int.MaxValue, boosts
                .Where(b => b.Item.Effect.Kind == LegacyEffectKinds.ReactionBoost && string.Equals(b.Item.Effect.AbilityId, ability.Id, StringComparison.Ordinal))
                .Sum(b => Scaled(b.Item.Effect.PercentPerRank ?? 0, b.Item, b.Rank, config)));
            int targets = (int)Math.Min(int.MaxValue, boosts
                .Where(b => b.Item.Effect.Kind == LegacyEffectKinds.ReplayBoost && string.Equals(b.Item.Effect.AbilityId, ability.Id, StringComparison.Ordinal))
                .Sum(b => Scaled(b.Item.Effect.TargetsPerRank ?? 0, b.Item, b.Rank, config)));
            if ((percent == 0 || rule.Percent is null) && (targets == 0 || rule.Targets is null))
            {
                return ability;
            }

            return ability with
            {
                Reaction = rule with
                {
                    Percent = rule.Percent is { } p && percent > 0 ? Math.Min(p + percent, GameConfigValidator.MaxReactionPercent) : rule.Percent,
                    Targets = rule.Targets is { } t && targets > 0 && string.Equals(ability.Id, KnownAbilities.ChainReplay, StringComparison.Ordinal)
                        ? Math.Min(t + targets, GameConfigValidator.MaxChainReplay)
                        : rule.Targets,
                },
            };
        }).ToList();
        return config with { Abilities = abilities };
    }

    /// <summary>
    /// PUT /legacy-loadout: only while the active sequence is empty, at most the configured slots, every item once,
    /// defined by the config and owned.
    /// </summary>
    public static GameResult<PlayerState> SetLoadout(PlayerState state, GameConfig config, IReadOnlyList<string> items)
    {
        // The Legacy Vault (Machine) adds slots.
        config = MetaTuning.For(state, config);
        if (config.Legacy is not { } rules)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "The active configuration has no Legacy items.");
        }

        if (state.ActiveSequence.Stones.Count > 0)
        {
            return new GameError(GameErrorCode.SequenceNotEmpty, "The Legacy loadout is locked by the first PLACE; it can change again after the next TOPPLE.");
        }

        if (items.Count > rules.Slots)
        {
            return new GameError(GameErrorCode.ValidationFailed, string.Create(CultureInfo.InvariantCulture, $"At most {rules.Slots} items can be equipped."));
        }

        if (items.Distinct(StringComparer.Ordinal).Count() != items.Count)
        {
            return new GameError(GameErrorCode.ValidationFailed, "An item can be equipped only once.");
        }

        foreach (string id in items)
        {
            if (rules.FindItem(id) is null)
            {
                return new GameError(GameErrorCode.ValidationFailed, $"Unknown Legacy item '{Clip(id)}'.");
            }

            if (state.RankOf(id) < 1)
            {
                return new GameError(GameErrorCode.ValidationFailed, $"The Legacy item '{id}' is not in the inventory.");
            }
        }

        return GameResult<PlayerState>.Ok(state with { Revision = state.Revision + 1, LegacyLoadout = items.ToList() });
    }

    /// <summary>The inventory after a TOPPLE's drops; new items are appended in drop order.</summary>
    public static IReadOnlyList<LegacyItemStack> ApplyDrops(IReadOnlyList<LegacyItemStack> inventory, IReadOnlyList<LegacyDrop> drops)
    {
        var result = inventory.ToList();
        foreach (var drop in drops)
        {
            int index = result.FindIndex(i => string.Equals(i.ItemId, drop.ItemId, StringComparison.Ordinal));
            if (index < 0)
            {
                result.Add(new LegacyItemStack(drop.ItemId, drop.RankAfter) { Copies = drop.CopiesAfter });
            }
            else
            {
                // Drops are applied in order, so the last one carries the card's level and copies.
                result[index] = drop.RankAfter >= result[index].Rank
                    ? result[index] with { Rank = drop.RankAfter, Copies = drop.CopiesAfter }
                    : result[index];
            }
        }

        return result;
    }

    /// <summary>New items fill free loadout slots in drop order, so a first item is active at once.</summary>
    public static IReadOnlyList<string> AutoEquip(IReadOnlyList<string> loadout, IReadOnlyList<LegacyDrop> drops, int slots)
    {
        var result = loadout.ToList();
        foreach (var drop in drops.Where(d => d.RankBefore == 0))
        {
            if (result.Count < slots && !result.Contains(drop.ItemId, StringComparer.Ordinal))
            {
                result.Add(drop.ItemId);
            }
        }

        return result;
    }

    /// <summary>Player-facing text of what an item does at a rank (a card level with Legacy cards).</summary>
    public static string Describe(LegacyItemDefinition item, int rank, GameConfig config)
    {
        var e = item.Effect;
        int r = config.Legacy?.Cards is null ? Math.Clamp(rank, 1, Math.Max(1, item.MaxRank)) : Math.Max(1, rank);
        long V(long? perRank) => Scaled(perRank ?? 0, item, r, config);
        string abilityName = e.AbilityId switch
        {
            KnownAbilities.LightningStrike => "Lightning strikes",
            KnownAbilities.MagnetPull => "Magnet pulls",
            KnownAbilities.ChainReplay => "Chain",
            _ => e.AbilityId ?? string.Empty,
        };
        long targets = V(e.TargetsPerRank);
        return e.Kind switch
        {
            LegacyEffectKinds.RewardBonus => string.Create(CultureInfo.InvariantCulture, $"+{V(e.PercentPerRank)}% of the base {e.RewardType} (up to {V(e.CapPerRank)}) on a qualifying TOPPLE"),
            LegacyEffectKinds.ReactionBoost => string.Create(CultureInfo.InvariantCulture, $"{abilityName} grant +{V(e.PercentPerRank)} percentage points"),
            LegacyEffectKinds.DrawWeight => string.Create(CultureInfo.InvariantCulture, $"{e.StoneId} is drawn more often (weight +{V(e.WeightPerRank)})"),
            LegacyEffectKinds.ReplayBoost => string.Create(CultureInfo.InvariantCulture, $"{abilityName} replays {targets} more stone{(targets == 1 ? string.Empty : "s")} (never more than {GameConfigValidator.MaxChainReplay})"),
            LegacyEffectKinds.LuckyBonus => string.Create(CultureInfo.InvariantCulture, $"{Math.Min(100, V(e.ChancePercentPerRank))}% chance of an extra {config.FindPool(e.MysteryPoolId ?? string.Empty)?.DisplayName ?? "bonus"} on a qualifying TOPPLE"),
            _ => item.DisplayName,
        };
    }

    private static string Clip(string text) => text.Length > 40 ? text[..40] : text;
}

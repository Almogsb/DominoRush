namespace DominoRush.Domain;

/// <summary>Validation of the Machine, Empire and generator sections (continuation spec 8, 9).</summary>
public static partial class GameConfigValidator
{
    public const int MaxMachineLevel = 100;

    /// <summary>Growth per level or world: at least x1 (costs never fall), at most x10.</summary>
    public const int MinGrowthBasisPoints = 10_000;

    public const int MaxGrowthBasisPoints = 100_000;

    public const int MaxEmpireTiers = 50;

    public const int MaxTierLevelCap = 1_000;

    /// <summary>Themes the renderer can draw; generated worlds may only recombine these.</summary>
    public static readonly IReadOnlyList<string> KnownThemes = ["meadow", "golden-temple", "frozen-kingdom", "space-invasion", "dragon-awakening"];

    /// <summary>Palette variants the Empire screen has prepared for every theme.</summary>
    public static readonly IReadOnlyList<string> KnownPaletteVariants = ["day", "dusk", "night", "festival"];

    /// <summary>Building variants (decorations) the Empire screen can draw.</summary>
    public static readonly IReadOnlyList<string> KnownBuildingVariants = ["classic", "crystal", "banner", "lantern", "mossy", "royal"];

    static partial void ValidateMachine(GameConfig config, Action<string, string> add)
    {
        if (config.Machine is not { } machine)
        {
            return;
        }

        if (!config.RewardTypes.Any(r => r.Id == Currencies.Coins))
        {
            add("machine", "needs the Coins reward type: upgrades are paid in Coins.");
        }

        if (machine.Tracks.Count == 0)
        {
            add("machine.tracks", "must not be empty.");
        }

        UniqueIds(machine.Tracks.Select(t => t.Id), "machine.tracks", add);
        for (int i = 0; i < machine.Tracks.Count; i++)
        {
            var track = machine.Tracks[i];
            string path = F($"machine.tracks[{i}]");
            ValidateCost(track.BaseCost, track.GrowthBasisPoints, path, add);
            if (track.MaxLevel is < 1 or > MaxMachineLevel)
            {
                add(path + ".maxLevel", F($"must be between 1 and {MaxMachineLevel}."));
                continue;
            }

            var effect = track.Effect;
            if (!MetaEffectKinds.Machine.Contains(effect.Kind))
            {
                add(path + ".effect.kind", $"'{effect.Kind}' is not a known Machine effect.");
                continue;
            }

            if (effect.MaxValue < 1 || effect.HalfLevel is < 0 or > 10_000 || effect.Cap < 1)
            {
                add(path + ".effect", "needs maxValue and cap of at least 1 and a halfLevel between 0 and 10000.");
                continue;
            }

            if (MachineEffectBound(config, effect.Kind) is int bound && effect.Cap > bound)
            {
                add(path + ".effect.cap", F($"must be at most {bound} for {effect.Kind}."));
            }

            // Diminishing returns come from the curve; this keeps every paid level worth at least 1.
            for (int level = 1; level <= track.MaxLevel; level++)
            {
                if (MachineMath.Effect(effect, level) - MachineMath.Effect(effect, level - 1) < 1)
                {
                    add(path + ".maxLevel", F($"level {level} would add nothing: lower maxLevel or raise maxValue or cap."));
                    break;
                }
            }
        }
    }

    static partial void ValidateEmpire(GameConfig config, Action<string, string> add)
    {
        if (config.Empire is not { } empire)
        {
            return;
        }

        if (!config.RewardTypes.Any(r => r.Id == Currencies.Coins))
        {
            add("empire", "needs the Coins reward type: buildings are paid in Coins.");
        }

        if (empire.Buildings.Count == 0)
        {
            add("empire.buildings", "must not be empty.");
        }

        var buildings = UniqueIds(empire.Buildings.Select(b => b.Id), "empire.buildings", add);
        for (int i = 0; i < empire.Buildings.Count; i++)
        {
            var building = empire.Buildings[i];
            string path = F($"empire.buildings[{i}]");
            ValidateCost(building.BaseCost, building.GrowthBasisPoints, path, add);
            if (building.Unlock is { } unlock)
            {
                ValidateUnlock(config, unlock, path + ".unlock", add);
            }
        }

        if (empire.Layers.Count == 0)
        {
            add("empire.layers", "must not be empty.");
        }

        UniqueIds(empire.Layers.Select(l => l.Id), "empire.layers", add);
        for (int i = 0; i < empire.Layers.Count; i++)
        {
            int previous = i == 0 ? 0 : empire.Layers[i - 1].AtLevel;
            if (empire.Layers[i].AtLevel <= previous || (i == 0 && empire.Layers[i].AtLevel != 1))
            {
                add(F($"empire.layers[{i}].atLevel"), "must start at 1 and rise from layer to layer.");
            }
        }

        if (empire.Tiers.Count == 0 && config.Generator is null)
        {
            add("empire.tiers", "must not be empty without a generator.");
        }

        if (empire.Tiers.Count > MaxEmpireTiers)
        {
            add("empire.tiers", F($"must have at most {MaxEmpireTiers} tiers."));
        }

        UniqueIds(empire.Tiers.Select(t => t.Id), "empire.tiers", add);
        for (int i = 0; i < empire.Tiers.Count; i++)
        {
            var tier = empire.Tiers[i];
            string path = F($"empire.tiers[{i}]");
            var previous = i > 0 ? empire.Tiers[i - 1] : null;
            if (string.IsNullOrWhiteSpace(tier.DisplayName))
            {
                add(path + ".displayName", "must not be empty.");
            }

            ValidateVisuals(tier.ThemeId, tier.PaletteVariant, tier.BuildingVariant, path, add);
            if (tier.LevelCap < 1 || tier.LevelCap > MaxTierLevelCap || (previous is not null && tier.LevelCap <= previous.LevelCap))
            {
                add(path + ".levelCap", F($"must be between 1 and {MaxTierLevelCap} and above the previous tier's cap."));
            }

            if (tier.CostMultiplierBasisPoints < MachineMath.OneX || tier.CostMultiplierBasisPoints > ProgressionGenerator.MaxCostMultiplierBasisPoints
                || (previous is not null && tier.CostMultiplierBasisPoints < previous.CostMultiplierBasisPoints))
            {
                add(path + ".costMultiplierBasisPoints", "must be at least 10000 (x1) and never below the previous tier's.");
            }

            if (tier.Buildings.Count == 0)
            {
                add(path + ".buildings", "must not be empty.");
            }

            if (tier.Buildings.Distinct(StringComparer.Ordinal).Count() != tier.Buildings.Count)
            {
                add(path + ".buildings", "must not repeat a building.");
            }

            foreach (string id in tier.Buildings.Where(b => !buildings.Contains(b)))
            {
                add(path + ".buildings", $"references unknown building '{id}'.");
            }

            // Levels are kept from tier to tier, so a later tier keeps every building of the earlier one.
            if (previous is not null && previous.Buildings.Except(tier.Buildings, StringComparer.Ordinal).Any())
            {
                add(path + ".buildings", "must keep every building of the previous tier.");
            }
        }
    }

    static partial void ValidateGenerator(GameConfig config, Action<string, string> add)
    {
        if (config.Generator is not { } generator)
        {
            return;
        }

        if (config.Empire is null)
        {
            add("generator", "requires the empire section: it generates Empire worlds.");
        }

        ValidatePool(generator.Themes, KnownThemes, "generator.themes", add);
        ValidatePool(generator.PaletteVariants, KnownPaletteVariants, "generator.paletteVariants", add);
        ValidatePool(generator.BuildingVariants, KnownBuildingVariants, "generator.buildingVariants", add);
        if ((generator.NamePrefixes.Count == 0) != (generator.NameSuffixes.Count == 0)
            || generator.NamePrefixes.Concat(generator.NameSuffixes).Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 30))
        {
            add("generator.namePrefixes", "name prefixes and suffixes must both be empty or both hold names of 1 to 30 characters.");
        }

        RequireRange(generator.FirstLevelCap, 1, MaxTierLevelCap, "generator.firstLevelCap", add);
        RequireRange(generator.LevelsPerWorld, 1, 100, "generator.levelsPerWorld", add);
        RequireRange(generator.BaseCostMultiplierBasisPoints, MachineMath.OneX, 1_000_000, "generator.baseCostMultiplierBasisPoints", add);
        RequireRange(generator.WorldCostGrowthBasisPoints, MinGrowthBasisPoints, 50_000, "generator.worldCostGrowthBasisPoints", add);
        RequireRange(generator.LevelCostBasisPoints, 0, MachineMath.OneX, "generator.levelCostBasisPoints", add);
        RequireRange(generator.MaxLevelCostBasisPoints, 0, 5 * MachineMath.OneX, "generator.maxLevelCostBasisPoints", add);

        // Generated worlds continue the hand-made tiers: a higher cap and costs that never fall.
        if (config.Empire is { Tiers.Count: > 0 } empire)
        {
            var last = empire.Tiers[^1];
            int first = empire.Tiers.Count;
            if (ProgressionGenerator.LevelCap(generator, first) <= last.LevelCap)
            {
                add("generator.firstLevelCap", F($"the first generated world's cap ({ProgressionGenerator.LevelCap(generator, first)}) must be above the last tier's ({last.LevelCap})."));
            }

            if (ProgressionGenerator.CostMultiplier(generator, config.Progression.StartingLevel, first) < last.CostMultiplierBasisPoints)
            {
                add("generator.worldCostGrowthBasisPoints", "the first generated world must not be cheaper than the last tier.");
            }
        }
    }

    private static void ValidateCost(long baseCost, int growthBasisPoints, string path, Action<string, string> add)
    {
        if (baseCost is < 1 or > MaxRewardAmount)
        {
            add(path + ".baseCost", F($"must be between 1 and {MaxRewardAmount}."));
        }

        if (growthBasisPoints is < MinGrowthBasisPoints or > MaxGrowthBasisPoints)
        {
            add(path + ".growthBasisPoints", F($"must be between {MinGrowthBasisPoints} (x1) and {MaxGrowthBasisPoints}."));
        }
    }

    private static void ValidateUnlock(GameConfig config, EmpireUnlockRule unlock, string path, Action<string, string> add)
    {
        if (unlock.AtLevel is < 1 or > MaxTierLevelCap)
        {
            add(path + ".atLevel", F($"must be between 1 and {MaxTierLevelCap}."));
        }

        if (!MetaEffectKinds.Unlocks.Contains(unlock.Kind))
        {
            add(path + ".kind", $"'{unlock.Kind}' is not a known Empire unlock.");
            return;
        }

        int? bound;
        if (unlock.Kind == MetaEffectKinds.ReactionBonus)
        {
            bound = MetaEffects.MaxReactionBonusPercent;
            if (unlock.AbilityId is null || config.FindAbility(unlock.AbilityId) is null || !KnownAbilities.IsReaction(unlock.AbilityId))
            {
                add(path + ".abilityId", "must name a reaction ability of this config.");
            }
        }
        else
        {
            bound = MachineEffectBound(config, unlock.Kind);
            if (unlock.AbilityId is not null)
            {
                add(path + ".abilityId", "is only allowed for a ReactionBonus.");
            }
        }

        if (unlock.Amount < 1 || (bound is int maxAmount && unlock.Amount > maxAmount))
        {
            add(path + ".amount", bound is int limit ? F($"must be between 1 and {limit} for {unlock.Kind}.") : F($"must be at least 1 for {unlock.Kind}."));
        }
    }

    /// <summary>The hard bound of an effect kind; null when the turn capacity bound applies at runtime instead.</summary>
    private static int? MachineEffectBound(GameConfig config, string kind) => kind switch
    {
        MetaEffectKinds.TurnCapacity => config.Turns.MaxCapacity is int max ? Math.Max(0, max - config.Turns.StartingCapacity) : (int?)null,
        MetaEffectKinds.DiscoveryLevels => MetaEffects.MaxDiscoveryLevels,
        MetaEffectKinds.ExtraChainReplays => MetaEffects.MaxExtraChainReplays,
        MetaEffectKinds.ExtraLegacySlots => config.Legacy is null ? 0 : Math.Min(MetaEffects.MaxExtraLegacySlots, MaxLegacySlots - config.Legacy.Slots),
        MetaEffectKinds.RewardBonusBasisPoints => MetaEffects.MaxRewardBonusBasisPoints,
        MetaEffectKinds.ExtraShieldCapacity => config.Battle is { } battle ? Math.Max(0, battle.Shield.Cap - battle.Shield.StartMax) : 0,
        _ => null,
    };

    private static void ValidateVisuals(string theme, string palette, string variant, string path, Action<string, string> add)
    {
        if (!KnownThemes.Contains(theme))
        {
            add(path + ".themeId", $"'{theme}' is not a theme the renderer can draw.");
        }

        if (!KnownPaletteVariants.Contains(palette))
        {
            add(path + ".paletteVariant", $"'{palette}' is not a prepared palette variant.");
        }

        if (!KnownBuildingVariants.Contains(variant))
        {
            add(path + ".buildingVariant", $"'{variant}' is not a prepared building variant.");
        }
    }

    private static void ValidatePool(IReadOnlyList<string> pool, IReadOnlyList<string> known, string path, Action<string, string> add)
    {
        if (pool.Count == 0)
        {
            add(path, "must not be empty.");
        }

        if (pool.Distinct(StringComparer.Ordinal).Count() != pool.Count)
        {
            add(path, "must not repeat an id.");
        }

        foreach (string id in pool.Where(p => !known.Contains(p)))
        {
            add(path, $"'{id}' is not a prepared asset variant ({string.Join(", ", known)}).");
        }
    }
}

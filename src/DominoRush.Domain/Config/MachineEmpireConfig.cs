namespace DominoRush.Domain;

// The GameConfig properties Machine, Empire and Generator keep these types. A null section switches the feature off.

/// <summary>Domino Machine upgrade tracks (continuation spec 8.1). Every number is config; the code only bounds it.</summary>
public sealed record MachineRules
{
    public IReadOnlyList<MachineTrackRule> Tracks { get; init; } = [];

    public MachineTrackRule? FindTrack(string id) =>
        Tracks.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.Ordinal));
}

/// <summary>
/// One upgrade track. Upgrading from level L costs <c>round(BaseCost x (GrowthBasisPoints / 10000)^L)</c> Coins;
/// the effect at level L is <see cref="MachineEffectRule"/>'s diminishing curve.
/// </summary>
public sealed record MachineTrackRule(string Id, string DisplayName, long BaseCost, int GrowthBasisPoints, int MaxLevel, MachineEffectRule Effect);

/// <summary>
/// A diminishing effect with a hard cap: <c>value(L) = min(Cap, floor(MaxValue x L / (L + HalfLevel)))</c>. The curve
/// reaches half of <see cref="MaxValue"/> at level <see cref="HalfLevel"/> and flattens after it; every level the
/// validator accepts adds at least 1, so no upgrade is bought for nothing.
/// </summary>
/// <param name="Kind">One of <see cref="MetaEffectKinds"/>.</param>
public sealed record MachineEffectRule(string Kind, int MaxValue, int HalfLevel, int Cap);

/// <summary>Effects a Machine track or an Empire unlock may have.</summary>
public static class MetaEffectKinds
{
    /// <summary>Turn capacity, applied to the turn wallet by the upgrade itself (never above turns.maxCapacity).</summary>
    public const string TurnCapacity = "TurnCapacity";

    public const string DiscoveryLevels = "DiscoveryLevels";
    public const string ExtraChainReplays = "ExtraChainReplays";
    public const string ExtraLegacySlots = "ExtraLegacySlots";

    /// <summary>Extra share of a TOPPLE's own Coins, in basis points.</summary>
    public const string RewardBonusBasisPoints = "RewardBonusBasisPoints";

    public const string ExtraShieldCapacity = "ExtraShieldCapacity";

    /// <summary>Empire only: extra percent for the reaction ability named by the unlock.</summary>
    public const string ReactionBonus = "ReactionBonus";

    public static readonly IReadOnlyList<string> Machine = [TurnCapacity, DiscoveryLevels, ExtraChainReplays, ExtraLegacySlots, RewardBonusBasisPoints, ExtraShieldCapacity];

    public static readonly IReadOnlyList<string> Unlocks = [DiscoveryLevels, ExtraChainReplays, ExtraLegacySlots, RewardBonusBasisPoints, ExtraShieldCapacity, ReactionBonus];
}

/// <summary>
/// Domino Empire (continuation spec 8.2). Buildings level up inside prestige tiers: a tier names the buildings it uses
/// and the level cap they may reach. When every building of the tier reaches the cap, the Empire moves to the next tier
/// automatically; levels are kept and the next tier raises the cap (and may add buildings) in a new world. After the
/// hand-made <see cref="Tiers"/> the generator continues with procedural worlds.
/// </summary>
public sealed record EmpireRules
{
    public IReadOnlyList<EmpireBuildingRule> Buildings { get; init; } = [];

    /// <summary>Visual layers in drawing order; a building shows every layer whose level it has reached.</summary>
    public IReadOnlyList<EmpireLayerRule> Layers { get; init; } = [];

    /// <summary>Hand-made tiers (Empire I, II, ...), each in its own world.</summary>
    public IReadOnlyList<EmpireTierRule> Tiers { get; init; } = [];

    public EmpireBuildingRule? FindBuilding(string id) =>
        Buildings.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.Ordinal));
}

/// <summary>Building level L costs <c>round(BaseCost x growth^L x worldCostMultiplier)</c> Coins; levels never reset.</summary>
public sealed record EmpireBuildingRule(string Id, string DisplayName, long BaseCost, int GrowthBasisPoints)
{
    /// <summary>An optional small gameplay bonus from <see cref="EmpireUnlockRule.AtLevel"/> on.</summary>
    public EmpireUnlockRule? Unlock { get; init; }
}

/// <param name="Kind">One of <see cref="MetaEffectKinds.Unlocks"/>.</param>
/// <param name="AbilityId">The reaction ability of a <see cref="MetaEffectKinds.ReactionBonus"/>.</param>
public sealed record EmpireUnlockRule(int AtLevel, string Kind, int Amount)
{
    public string? AbilityId { get; init; }
}

/// <param name="AtLevel">The building level that adds this layer (base, towers, statues, effects).</param>
public sealed record EmpireLayerRule(string Id, int AtLevel);

/// <summary>A hand-made prestige tier and its world.</summary>
/// <param name="LevelCap">Level every building of the tier must reach to complete it; rises from tier to tier.</param>
/// <param name="CostMultiplierBasisPoints">Scales every building cost in this world (10000 = x1).</param>
public sealed record EmpireTierRule(
    string Id,
    string DisplayName,
    string ThemeId,
    string PaletteVariant,
    string BuildingVariant,
    int LevelCap,
    int CostMultiplierBasisPoints,
    IReadOnlyList<string> Buildings);

/// <summary>
/// The procedural progression generator (continuation spec 9). A generated world recombines only these configured
/// pools: a theme, a palette variant, a building variant per building and a name from two parts. Its numbers follow
/// formulas: <c>levelCap(w) = FirstLevelCap + LevelsPerWorld x w</c> and <c>costMultiplier(w) =
/// round(BaseCostMultiplierBasisPoints x (WorldCostGrowthBasisPoints / 10000)^w) x (1 + min(MaxLevelCostBasisPoints,
/// LevelCostBasisPoints x (playerLevel - 1)))</c>.
/// </summary>
public sealed record GeneratorRules
{
    public IReadOnlyList<string> Themes { get; init; } = [];

    public IReadOnlyList<string> PaletteVariants { get; init; } = [];

    public IReadOnlyList<string> BuildingVariants { get; init; } = [];

    public IReadOnlyList<string> NamePrefixes { get; init; } = [];

    public IReadOnlyList<string> NameSuffixes { get; init; } = [];

    public int FirstLevelCap { get; init; } = 3;

    public int LevelsPerWorld { get; init; } = 2;

    public int BaseCostMultiplierBasisPoints { get; init; } = 10_000;

    public int WorldCostGrowthBasisPoints { get; init; } = 12_500;

    public int LevelCostBasisPoints { get; init; }

    public int MaxLevelCostBasisPoints { get; init; }
}

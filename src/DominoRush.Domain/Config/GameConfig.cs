namespace DominoRush.Domain;

/// <summary>
/// Immutable, versioned economy and rules configuration. A balance change creates a new
/// <see cref="ConfigVersion"/>; a sequence is always resolved with the version it was started with.
/// </summary>
public sealed record GameConfig(
    string ConfigVersion,
    TurnRules Turns,
    SequenceRules Sequence,
    ProgressionRules Progression,
    IReadOnlyList<RewardTypeDefinition> RewardTypes,
    IReadOnlyList<AbilityDefinition> Abilities,
    IReadOnlyList<StoneDefinition> Stones,
    IReadOnlyList<MysteryPool> MysteryPools,
    SafetyCaps Caps,
    AnimationRules Animation)
{
    /// <summary>Phase 2 combination rules. Optional, so configs written before Phase 2 stay valid.</summary>
    public IReadOnlyList<ComboDefinition> Combos { get; init; } = [];

    /// <summary>Phase 4 Perfect Topple targets and reward; null switches Perfect Topple off.</summary>
    public PerfectToppleRules? PerfectTopple { get; init; }

    /// <summary>Phase 4 Legacy items, drop pool and loadout slots; null switches Legacy off.</summary>
    public LegacyRules? Legacy { get; init; }

    /// <summary>Continuation spec 5: ledger display size and Gem packs; null means no Gem packs.</summary>
    public EconomyRules? Economy { get; init; }

    /// <summary>Continuation spec 2-4: attacks, shields and the timing game; null switches battles off.</summary>
    public BattleRules? Battle { get; init; }

    /// <summary>Continuation spec 6: daily gift and login streak; null switches it off.</summary>
    public DailyRules? Daily { get; init; }

    /// <summary>Continuation spec 10: in-app notifications; null switches them off.</summary>
    public NotificationRules? Notifications { get; init; }

    /// <summary>Continuation spec 8.1: Domino Machine upgrade tracks; null switches the Machine off.</summary>
    public MachineRules? Machine { get; init; }

    /// <summary>Continuation spec 8.2: Domino Empire buildings and prestige; null switches the Empire off.</summary>
    public EmpireRules? Empire { get; init; }

    /// <summary>Live events; null or empty means no event is running.</summary>
    public IReadOnlyList<GameEventDefinition>? Events { get; init; }

    /// <summary>Temporary side games and their event windows (ADR-0038); null switches side games off.</summary>
    public SideGamesRules? SideGames { get; init; }

    /// <summary>Continuation spec 9: procedural progression generator; null switches procedural worlds off.</summary>
    public GeneratorRules? Generator { get; init; }

    /// <summary>Continuation spec 7: global season rules (seasons are config/seasons/*.json); null switches seasons off.</summary>
    public SeasonRules? Seasons { get; init; }

    /// <summary>Domino Rush 2.0 WP2.1: the Stoke timing bar, Sparks and Heat; null switches Stoke off, as in v1-v11.</summary>
    public StokeRules? Stoke { get; init; }

    /// <summary>Domino Rush 2.0 WP2.1: the run-start Blueprint offers; null switches Blueprints off.</summary>
    public BlueprintRules? Blueprints { get; init; }

    /// <summary>Domino Rush 2.0 WP3.1: the spatial run graph and its flag; null keeps the linear sequence.</summary>
    public RunRules? Run { get; init; }

    /// <summary>Domino Rush 2.0 core rework: which core a new player plays (v15+). Null keeps the v14 sequence core.</summary>
    public CoreRules? Core { get; init; }

    /// <summary>The endless line rules; required when <see cref="CoreRules.Mode"/> is <c>line</c>.</summary>
    public LineRules? Line { get; init; }

    /// <summary>The five-zone tower of the attack side game; required when <see cref="CoreRules.Mode"/> is <c>line</c>.</summary>
    public TowerRules? Tower { get; init; }

    public StoneDefinition? FindStone(string id) =>
        Stones.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));

    public MysteryPool? FindPool(string id) =>
        MysteryPools.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal));

    public AbilityDefinition? FindAbility(string id) =>
        Abilities.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.Ordinal));
}

public sealed record TurnRules(
    int RegenerationIntervalSeconds,
    int StartingCapacity,
    int StartingTurns,
    int? MaxCapacity,
    int PlaceCost,
    int ToppleCost);

public sealed record SequenceRules(int MaxTechnicalLength, int MinimumQualifyingLength);

/// <summary>
/// Player progression (spec 2.2, 2.4, 6.4). Every Phase 4 section is optional, so configs written before
/// Phase 4 stay valid and simply have no Charge, levels, capacity upgrades or multiplier.
/// </summary>
public sealed record ProgressionRules(int StartingLevel)
{
    /// <summary>Lifetime Charge that reaches each level above <see cref="StartingLevel"/>, in ascending order.</summary>
    public IReadOnlyList<LevelThreshold> Levels { get; init; } = [];

    /// <summary>Levels after the listed ones, without end; null means the last listed level is the highest.</summary>
    public LevelCurveRules? LevelCurve { get; init; }

    public ChargeRules? Charge { get; init; }

    public CapacityUpgradeRules? CapacityUpgrade { get; init; }

    public MultiplierRules? Multiplier { get; init; }

    /// <summary>Rewards and a turn refill for every level reached (ADR-0019); null: a level gives nothing of its own.</summary>
    public LevelUpRules? LevelUp { get; init; }

    /// <summary>Stones that grow stronger every few levels without end (ADR-0019); null: stones never change with the level.</summary>
    public StoneTierRules? StoneTiers { get; init; }
}

/// <summary>
/// Level-up rewards (ADR-0019): reaching level L grants <c>BaseAmount + AmountPerLevel x (L - 1)</c> of each reward type,
/// exactly once, in the TOPPLE whose Charge reaches it; with <see cref="RefillTurns"/> that TOPPLE also fills the turn
/// wallet to its capacity.
/// </summary>
public sealed record LevelUpRules(IReadOnlyList<LevelUpReward> Rewards, bool RefillTurns);

public sealed record LevelUpReward(string RewardType, long BaseAmount, long AmountPerLevel);

/// <summary>
/// Stone tiers (ADR-0019): at level L stones are tier <c>1 + floor((L - 1) / LevelsPerTier)</c>, and every tier above 1
/// adds <see cref="BonusBasisPointsPerTier"/> of the sequence's own <see cref="EligibleRewardTypes"/> rewards at TOPPLE.
/// The level cannot change while a sequence is built, so the tier is fixed for the whole sequence.
/// </summary>
public sealed record StoneTierRules(int LevelsPerTier, int BonusBasisPointsPerTier, IReadOnlyList<string> EligibleRewardTypes);

public sealed record LevelThreshold(int Level, long LifetimeCharge);

/// <summary>
/// Endless levels: k levels above the last listed level (threshold T) need
/// <c>T + k x StepCharge + k(k-1)/2 x StepIncrease</c> lifetime Charge, so every level costs a little more than the last.
/// </summary>
public sealed record LevelCurveRules(long StepCharge, long StepIncrease);

/// <summary>
/// Topple Charge (spec 2.4) for a qualifying TOPPLE: <c>min(CapPerTopple, Completion + floor(sqrt(length) x
/// LengthFactor) + comboTierPoints + min(chainDepth, ChainDepthCap))</c>. A paid combo of tier t adds
/// <c>ComboTierPoints[min(t, count) - 1]</c>; chainDepth is the deepest reaction of the run.
/// </summary>
public sealed record ChargeRules(int Completion, int LengthFactor, int ChainDepthCap, int CapPerTopple, IReadOnlyList<int> ComboTierPoints);

/// <summary>Capacity upgrade n (0-based) costs <c>BaseCost + n x CostIncrease</c> Charge and adds <see cref="Step"/> turns of capacity.</summary>
public sealed record CapacityUpgradeRules(int Step, long BaseCost, long CostIncrease);

/// <summary>
/// Capped Topple Multiplier (spec 6.4), in basis points above x1.0. It rises by <see cref="StepBasisPoints"/> on a
/// qualifying TOPPLE with at least one paid combo, never beyond the cap of the player's level, and applies only
/// to <see cref="EligibleRewardTypes"/>. The cap is <see cref="MaxBonusBasisPoints"/> at the starting level and rises by
/// <see cref="MaxBonusPerLevelBasisPoints"/> per level above it (ADR-0015), so it is bounded at every level but never ends.
/// </summary>
public sealed record MultiplierRules(int StepBasisPoints, int MaxBonusBasisPoints, IReadOnlyList<string> EligibleRewardTypes)
{
    public int MaxBonusPerLevelBasisPoints { get; init; }
}

/// <summary>Perfect Topple (spec 6.3): target templates and the positive reward a claim pays.</summary>
public sealed record PerfectToppleRules(IReadOnlyList<RewardAmount> Rewards, int Charge, IReadOnlyList<PerfectTemplate> Targets);

/// <summary>
/// One kind of Perfect target. <see cref="PerfectTargetKinds.CountAtLeast"/>: <see cref="Count"/> stones of
/// <see cref="StoneId"/> in a sequence of at least <see cref="MinLength"/>; <see cref="PerfectTargetKinds.Adjacent"/>:
/// <see cref="Count"/> stones of <see cref="StoneId"/> next to each other; <see cref="PerfectTargetKinds.DistinctTypes"/>:
/// <see cref="Count"/> different stone types. Every target also needs a qualifying TOPPLE.
/// </summary>
public sealed record PerfectTemplate(string Id, string DisplayName, string Kind, int Count, int Weight)
{
    public string? StoneId { get; init; }

    public int? MinLength { get; init; }
}

public static class PerfectTargetKinds
{
    public const string CountAtLeast = "CountAtLeast";
    public const string Adjacent = "Adjacent";
    public const string DistinctTypes = "DistinctTypes";

    public static readonly IReadOnlyList<string> All = [CountAtLeast, Adjacent, DistinctTypes];
}

/// <summary>
/// Legacy collection (spec 6.2): items with capped ranks, the positive-only pool Legacy stones draw from at TOPPLE,
/// the Charge an item already at its highest rank converts into, and the number of active loadout slots.
/// </summary>
public sealed record LegacyRules(int Slots, int SurplusCharge, IReadOnlyList<LegacyItemDefinition> Items, IReadOnlyList<LegacyPoolEntry> Pool)
{
    public LegacyItemDefinition? FindItem(string id) =>
        Items.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.Ordinal));

    /// <summary>Legacy cards (ADR-0015): endless card levels from duplicate copies; null keeps the capped ranks of v4.</summary>
    public LegacyCardRules? Cards { get; init; }
}

/// <summary>
/// Legacy cards: going from level L to L+1 needs <c>CopiesBase + (L - 1) x CopiesIncrease</c> duplicate copies, so levels
/// never end but come slower. An item's <see cref="LegacyItemDefinition.MaxRank"/> becomes its full-strength level: every
/// level up to it adds the whole per-level bonus, and every level after it still adds, with diminishing returns that never
/// reach twice the full-strength bonus.
/// </summary>
public sealed record LegacyCardRules(int CopiesBase, int CopiesIncrease);

public sealed record LegacyItemDefinition(string Id, string DisplayName, string Rarity, int MaxRank, LegacyEffect Effect);

public sealed record LegacyPoolEntry(string ItemId, int Weight);

/// <summary>
/// What an equipped item does per rank. RewardBonus: <see cref="PercentPerRank"/> of the sequence's base
/// <see cref="RewardType"/>, at most <see cref="CapPerRank"/>, on a qualifying TOPPLE. ReactionBoost: adds
/// <see cref="PercentPerRank"/> to the percent of the reaction <see cref="AbilityId"/>. DrawWeight: adds
/// <see cref="WeightPerRank"/> to the draw weight of <see cref="StoneId"/>. ReplayBoost: <see cref="TargetsPerRank"/>
/// more replays for <see cref="AbilityId"/> (never above the Chain cap). LuckyBonus: <see cref="ChancePercentPerRank"/>
/// chance, on a qualifying TOPPLE, of one extra outcome from the Mystery pool <see cref="MysteryPoolId"/>.
/// </summary>
public sealed record LegacyEffect(string Kind)
{
    public string? RewardType { get; init; }

    public int? PercentPerRank { get; init; }

    public long? CapPerRank { get; init; }

    public string? AbilityId { get; init; }

    public string? StoneId { get; init; }

    public int? WeightPerRank { get; init; }

    public int? TargetsPerRank { get; init; }

    public int? ChancePercentPerRank { get; init; }

    public string? MysteryPoolId { get; init; }
}

public static class LegacyEffectKinds
{
    public const string RewardBonus = "RewardBonus";
    public const string ReactionBoost = "ReactionBoost";
    public const string DrawWeight = "DrawWeight";
    public const string ReplayBoost = "ReplayBoost";
    public const string LuckyBonus = "LuckyBonus";

    public static readonly IReadOnlyList<string> All = [RewardBonus, ReactionBoost, DrawWeight, ReplayBoost, LuckyBonus];
}

public sealed record RewardTypeDefinition(string Id, string DisplayName)
{
    /// <summary>Relative worth of one unit, used only to compare combo options when placing Wild stones.</summary>
    public int ValueWeight { get; init; } = 1;
}

public sealed record AbilityDefinition(string Id, string Description)
{
    /// <summary>Parameters of a reaction ability (FireBurst, LightningStrike, ChainReplay, MagnetPull); null for other abilities.</summary>
    public ReactionRule? Reaction { get; init; }

    /// <summary>Parameters of FreezeBank (Phase 4); null for other abilities.</summary>
    public FreezeRule? Freeze { get; init; }
}

/// <summary>
/// FreezeBank: on a qualifying TOPPLE every Freeze stone banks <see cref="Rewards"/> for the player's next
/// qualifying TOPPLE. The bank holds at most <see cref="BankCap"/> per reward type, so it never stacks without end.
/// </summary>
public sealed record FreezeRule(IReadOnlyList<RewardAmount> Rewards, IReadOnlyList<RewardAmount> BankCap);

/// <summary>
/// Data rule of a reaction ability (spec 3.1, 3.4). Which members apply depends on the ability:
/// FireBurst uses <see cref="Radius"/>, <see cref="MinPercent"/>, <see cref="MaxPercent"/> and
/// <see cref="EligibleStoneIds"/>; LightningStrike uses <see cref="Radius"/>, <see cref="Targets"/>,
/// <see cref="Percent"/> and <see cref="EligibleStoneIds"/>; ChainReplay uses <see cref="Targets"/>;
/// MagnetPull uses <see cref="Radius"/>, <see cref="Percent"/> and <see cref="EligibleStoneIds"/>.
/// </summary>
public sealed record ReactionRule
{
    /// <summary>FireBurst: neighbours burned on each side. LightningStrike: how far it looks on each side.</summary>
    public int? Radius { get; init; }

    /// <summary>LightningStrike: stones struck per firing. ChainReplay: previous stones replayed per firing.</summary>
    public int? Targets { get; init; }

    /// <summary>LightningStrike: bonus granted to each struck stone, in percent of its base rewards.</summary>
    public int? Percent { get; init; }

    /// <summary>FireBurst: lowest strength, in percent of a burned stone's base rewards.</summary>
    public int? MinPercent { get; init; }

    /// <summary>FireBurst: highest strength. The strength of each firing is drawn at TOPPLE (spec 5.2).</summary>
    public int? MaxPercent { get; init; }

    /// <summary>Stone types FireBurst and LightningStrike may target; null means every stone with base rewards.</summary>
    public IReadOnlyList<string>? EligibleStoneIds { get; init; }
}

public sealed record StoneDefinition(
    string Id,
    string DisplayName,
    string Rarity,
    int Weight,
    int UnlockLevel,
    string AbilityId,
    string VisualToken,
    bool Enabled,
    IReadOnlyList<RewardAmount> BaseRewards,
    string? MysteryPoolId)
{
    /// <summary>Line family (Value, Bridge, Reaction, Trigger, Defense, Save); null for v14 and older configs.</summary>
    public string? Family { get; init; }
}

/// <summary>The four line families. Combo checks are family based, never exact-type streaks.</summary>
public static class StoneFamilies
{
    public const string Value = "Value";
    public const string Bridge = "Bridge";
    public const string Reaction = "Reaction";
    public const string Trigger = "Trigger";
    public const string Defense = "Defense";
    public const string Save = "Save";

    public static readonly IReadOnlyList<string> All = [Value, Bridge, Reaction, Trigger, Defense, Save];
}

public sealed record MysteryPool(string Id, string DisplayName, IReadOnlyList<MysteryOutcome> Outcomes);

public sealed record MysteryOutcome(string Id, string RewardType, long MinimumValue, long MaximumValue, int Weight);

public sealed record SafetyCaps(int MaxActivationDepth, int MaxAbilityExecutions, int MaxRewardEvents);

public sealed record AnimationRules(
    int NormalTargetDurationMs,
    int MinStoneIntervalMs,
    int MaxStoneIntervalMs,
    int FallDurationMs,
    int RewardDelayMs,
    int SummaryDelayMs,
    double FastSpeedFactor)
{
    /// <summary>Gap between the anchor stone's own reward and a combo it completes (presentation pacing only).</summary>
    public int ComboDelayMs { get; init; } = 200;

    /// <summary>Gap between a reaction and the reactions it sets off one level deeper (presentation pacing only).</summary>
    public int ReactionStepMs { get; init; } = 180;

    /// <summary>Gap between the progression bonus stages after the last stone (presentation pacing only).</summary>
    public int BonusStageMs { get; init; } = 300;
}

/// <summary>
/// One combination rule (section 4). Collection and Streak use <see cref="StoneId"/> and <see cref="Tiers"/>;
/// Interaction uses <see cref="Pattern"/>, <see cref="Ordered"/> and <see cref="Rewards"/>.
/// Lower <see cref="Priority"/> wins ties when a Wild stone could complete either of two rules.
/// </summary>
public sealed record ComboDefinition(
    string Id,
    string DisplayName,
    string Family,
    int Priority,
    string? StoneId = null,
    IReadOnlyList<string>? Pattern = null,
    bool Ordered = true,
    IReadOnlyList<ComboTier>? Tiers = null,
    IReadOnlyList<RewardAmount>? Rewards = null);

/// <param name="Threshold">Collection: stones of the type in the sequence; Streak: length of one adjacent run.</param>
public sealed record ComboTier(int Threshold, IReadOnlyList<RewardAmount> Rewards);

public static class ComboFamilies
{
    public const string Collection = "Collection";
    public const string Streak = "Streak";
    public const string Interaction = "Interaction";

    public static readonly IReadOnlyList<string> All = [Collection, Streak, Interaction];
}

/// <summary>Abilities implemented by this build. Config may define others only on disabled stones.</summary>
public static class KnownAbilities
{
    public const string BaseReward = "BaseReward";
    public const string MysteryResolve = "MysteryResolve";

    /// <summary>Wild: counts as the stone type that gives the sequence the most combo value.</summary>
    public const string WildMatch = "WildMatch";

    /// <summary>Fire: burns its neighbours for a share of their base rewards; the strength is drawn at TOPPLE.</summary>
    public const string FireBurst = "FireBurst";

    /// <summary>Lightning: strikes the nearest eligible stones and multiplies their base rewards.</summary>
    public const string LightningStrike = "LightningStrike";

    /// <summary>Chain: replays the previous stones; a replayed reaction stone fires again one level deeper.</summary>
    public const string ChainReplay = "ChainReplay";

    /// <summary>Magnet: copies a share of what its neighbours grant (base rewards and a revealed Mystery outcome).</summary>
    public const string MagnetPull = "MagnetPull";

    /// <summary>Splitter: pushes a share of its own base rewards to the next stones (v9 MVP).</summary>
    public const string Splitter = "Splitter";

    /// <summary>Freeze: banks a capped bonus for the player's next qualifying TOPPLE.</summary>
    public const string FreezeBank = "FreezeBank";

    /// <summary>Legacy: a hidden draw from the Legacy pool, revealed as an inventory item by a qualifying TOPPLE.</summary>
    public const string LegacyDrop = "LegacyDrop";

    /// <summary>ATTACK (continuation spec 2): the stones of a toppled sequence earn one attack charge with a multiplier.</summary>
    public const string AttackCharge = "AttackCharge";

    /// <summary>SHIELD (continuation spec 2): grants shields at TOPPLE; shields beyond capacity become Coins.</summary>
    public const string ShieldGrant = "ShieldGrant";

    /// <summary>Key (Domino Rush 2.0 line): bridges exactly one mismatched edge, then is consumed.</summary>
    public const string KeyBridge = "KeyBridge";

    /// <summary>Echo (line v16): queues three extra stream tiles at 50% power when matched.</summary>
    public const string EchoBurst = "EchoBurst";

    /// <summary>Bomb (line v16): queues two forced-match stream tiles when matched.</summary>
    public const string BombBlast = "BombBlast";

    /// <summary>Skip (line v16): arms one save that turns the next mismatch into a skipped reveal.</summary>
    public const string SkipSave = "SkipSave";

    private static readonly HashSet<string> Implemented = new(StringComparer.Ordinal)
    {
        BaseReward, MysteryResolve, WildMatch, FireBurst, LightningStrike, ChainReplay, MagnetPull, Splitter, FreezeBank, LegacyDrop, AttackCharge, ShieldGrant, KeyBridge,
        EchoBurst, BombBlast, SkipSave,
    };

    private static readonly HashSet<string> Reactions = new(StringComparer.Ordinal)
    {
        FireBurst, LightningStrike, ChainReplay, MagnetPull, Splitter, EchoBurst, BombBlast,
    };

    public static bool IsImplemented(string abilityId) => Implemented.Contains(abilityId);

    /// <summary>Abilities that set off events on other stones when they fire (the FIFO queue of spec 4.3 step 8).</summary>
    public static bool IsReaction(string abilityId) => Reactions.Contains(abilityId);
}

public static class StoneRarities
{
    public static readonly IReadOnlyList<string> All = ["Common", "Uncommon", "Rare", "Epic"];
}


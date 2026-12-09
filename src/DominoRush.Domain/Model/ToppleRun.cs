namespace DominoRush.Domain;

public sealed record MysteryResolution(string StoneInstanceId, string PoolId, string OutcomeId, string RewardType, long Amount);

/// <summary>
/// One ability execution. Depth 0 is a stone's own activation when it falls; depth 1 and deeper are reaction
/// effects (burn, strike, replay) taken from the FIFO queue, with the firing stone as source.
/// </summary>
public sealed record AbilityEvent(int Sequence, string AbilityId, string SourceStoneId, string TargetStoneId, int Depth, string RuleId);

/// <summary>
/// One firing of a reaction ability and the effects it executed (Phase 3). A stone fires when it falls, and
/// again each time a Chain replays it; a replayed firing sets off its effects one level deeper.
/// </summary>
/// <param name="Depth">Depth of the effects this firing executed (1 for a firing on the stone's own fall).</param>
/// <param name="TriggerEvent">The replay event that re-activated the source; null when it fired on its own fall.</param>
/// <param name="Events">Sequences of the ability events (effects) it executed, in queue order.</param>
/// <param name="TargetPositions">Positions of the stones those effects targeted, in the same order.</param>
/// <param name="StrengthPercent">Fire strength drawn at TOPPLE, or the Lightning or Magnet percent; null for Chain.</param>
public sealed record ReactionBurst(
    int Index,
    string AbilityId,
    string SourceStoneId,
    int SourcePosition,
    int Depth,
    int? TriggerEvent,
    IReadOnlyList<int> Events,
    IReadOnlyList<int> TargetPositions,
    int? StrengthPercent);

/// <summary>A positive grant. Debit, delete or decrease entries do not exist by construction.</summary>
public sealed record RewardLedgerEntry(
    string EntryId,
    string RewardType,
    long Amount,
    string SourceType,
    string SourceId,
    string RuleId,
    bool IsGuaranteed);

public static class LedgerSourceTypes
{
    public const string Stone = "Stone";
    public const string Mystery = "Mystery";

    /// <summary>A combo grant; the entry's SourceId is the combo's anchor stone.</summary>
    public const string Combo = "Combo";

    /// <summary>A reaction grant; SourceId is the target stone and RuleId is <c>reaction:{ability event sequence}</c>.</summary>
    public const string Reaction = "Reaction";

    /// <summary>The Freeze bank paid by a qualifying TOPPLE; SourceId is <c>frozen</c>.</summary>
    public const string Frozen = "Frozen";

    /// <summary>An equipped Legacy item's bonus (RewardBonus, LuckyBonus); SourceId is the item id.</summary>
    public const string Legacy = "Legacy";

    /// <summary>The reward of a claimed Perfect target; SourceId is the target id.</summary>
    public const string Perfect = "Perfect";

    /// <summary>The Topple Multiplier's share; SourceId is <c>multiplier</c>. Computed from Stone, Mystery, Combo and Reaction entries only.</summary>
    public const string Multiplier = "Multiplier";

    /// <summary>Rewards for the levels a TOPPLE reaches (ADR-0019); SourceId is <c>level-up</c>.</summary>
    public const string LevelUp = "LevelUp";

    /// <summary>Progression stage sources (Phase 4): granted after the sequence's own rewards, never on a stone.</summary>
    public static readonly IReadOnlyList<string> Progression = [Frozen, Legacy, Perfect, Multiplier, LevelUp];

    public static bool IsProgression(string sourceType) => Progression.Contains(sourceType, StringComparer.Ordinal);

    /// <summary>
    /// The stone tier's share of the sequence's own rewards (ADR-0019); SourceId is <c>tier</c>. Paid at every TOPPLE, so it
    /// is not progression (which needs a qualifying TOPPLE), but it is shown as a bonus stage.
    /// </summary>
    public const string Tier = "Tier";

    /// <summary>
    /// Battle Coins (continuation spec 2): a charge or shields with no room; SourceId is <c>attack-charge</c> or
    /// <c>shield</c>. Not progression (it needs no qualifying TOPPLE), but it is shown as a bonus stage the same way.
    /// </summary>
    public const string Battle = "Battle";

    /// <summary>The Machine's Reward Engine share (continuation spec 8.1); SourceId is <c>reward-engine</c>. Shown as a bonus stage.</summary>
    public const string Machine = "Machine";

    /// <summary>Sources granted after the whole sequence, each group announced by a BonusStage.</summary>
    public static bool IsStage(string sourceType) => IsProgression(sourceType) || sourceType == Battle || sourceType == Machine || sourceType == Tier;
}

/// <summary>Presentation of an already computed outcome. Nothing in the timeline can grant a reward.</summary>
/// <param name="OutcomeId">Mystery outcome of a MysteryReveal, the achievement id of a ComboBonus, the item of a
/// LegacyReveal, or the stage id <c>{sourceType}:{sourceId}</c> of a BonusStage.</param>
/// <param name="Amount">Reward events: the granted amount; ChargeAward: the Charge the TOPPLE awarded.</param>
public sealed record TimelineEvent(
    int Sequence,
    int AtMs,
    string Kind,
    string? StoneInstanceId = null,
    int? Position = null,
    string? EntryId = null,
    string? RewardType = null,
    long? Amount = null,
    string? OutcomeId = null)
{
    /// <summary>ChainReaction: positions of the stones the firing reached.</summary>
    public IReadOnlyList<int>? TargetPositions { get; init; }

    /// <summary>ChainReaction: depth of the effects (1 for a firing on the stone's own fall).</summary>
    public int? Depth { get; init; }

    /// <summary>ChainReaction: the reaction ability that fired.</summary>
    public string? AbilityId { get; init; }
}

public sealed record AnimationTimeline(
    int TimelineVersion,
    int NormalDurationMs,
    int StoneIntervalMs,
    int FallDurationMs,
    IReadOnlyList<TimelineEvent> Events);

public static class TimelineEventKinds
{
    public const string StoneFall = "StoneFall";
    public const string Reward = "Reward";
    public const string MysteryReveal = "MysteryReveal";

    /// <summary>Emphasis of one combo achievement; its grants follow as Reward events at the same time.</summary>
    public const string ComboBonus = "ComboBonus";

    /// <summary>One reaction firing (source, targets, depth); its grants follow as Reward events at the same time.</summary>
    public const string ChainReaction = "ChainReaction";

    /// <summary>A Legacy stone reveals the item it drops (qualifying TOPPLE only); no wallet grant.</summary>
    public const string LegacyReveal = "LegacyReveal";

    /// <summary>A progression bonus stage after the last stone; its grants follow as Reward events without a stone.</summary>
    public const string BonusStage = "BonusStage";

    /// <summary>The Topple Charge awarded (progression currency, not a wallet grant).</summary>
    public const string ChargeAward = "ChargeAward";

    /// <summary>An attack charge earned (continuation spec 2); Amount is its multiplier. Not a wallet grant.</summary>
    public const string AttackCharge = "AttackCharge";

    /// <summary>Shields gained (continuation spec 2); Amount is the shields added. Not a wallet grant.</summary>
    public const string ShieldGain = "ShieldGain";
    public const string Summary = "Summary";

    public static readonly IReadOnlyList<string> All = [StoneFall, Reward, MysteryReveal, ComboBonus, ChainReaction, LegacyReveal, BonusStage, ChargeAward, AttackCharge, ShieldGain, Summary];
}

/// <summary>
/// Immutable, saved result of one TOPPLE. Replays are served from this record; nothing is recomputed.
/// </summary>
public sealed record ToppleRun(
    int RunSchemaVersion,
    string RunId,
    string PlayerId,
    string SequenceId,
    long StateRevisionBefore,
    long StateRevisionAfter,
    string ConfigVersion,
    string RandomContextId,
    string OutcomeHash,
    IReadOnlyList<PlacedStone> Stones,
    IReadOnlyList<MysteryResolution> MysteryResolutions,
    IReadOnlyList<AbilityEvent> AbilityEvents,
    IReadOnlyList<RewardLedgerEntry> RewardLedger,
    IReadOnlyList<RewardAmount> Totals,
    AnimationTimeline AnimationTimeline,
    bool SafetyLimitReached,
    bool IsQualifying,
    DateTimeOffset CreatedAt,
    string RequestedAnimationMode,
    string NextSequenceId,
    IReadOnlyList<RewardAmount> WalletAfter)
{
    /// <summary>2 adds the config fingerprint, Wild assignments and combo achievements (Phase 2); 3 adds reactions (Phase 3);     4 adds progression (Phase 4); 5 adds battle grants (continuation spec 2).</summary>
        public const int CurrentSchemaVersion = 5;

    /// <summary>Config snapshot the run was resolved with; null for runs saved before snapshots existed.</summary>
    public string? ConfigFingerprint { get; init; }

    public IReadOnlyList<WildAssignment> WildAssignments { get; init; } = [];

    public IReadOnlyList<ComboAchievement> ComboAchievements { get; init; } = [];

    /// <summary>Reaction firings that executed at least one effect, in firing order.</summary>
    public IReadOnlyList<ReactionBurst> Reactions { get; init; } = [];

    /// <summary>Charge, level, multiplier, Perfect, Legacy and Freeze results (Phase 4); null when the config has no progression.</summary>
    public ToppleProgress? Progress { get; init; }

    /// <summary>Attack charge and shields granted (continuation spec 2); null for configs without battles.</summary>
    public ToppleBattle? Battle { get; init; }
}

/// <summary>
/// The Charge a TOPPLE awarded (spec 2.4). <see cref="Base"/> is the capped formula; <see cref="Perfect"/> comes from a
/// claimed Perfect target and <see cref="Legacy"/> from Legacy drops of items already at their highest rank.
/// </summary>
public sealed record ChargeAward(
    bool Qualifying,
    int Completion,
    int LengthScore,
    int ComboTierPoints,
    int ChainDepth,
    int Formula,
    int Cap,
    int Base,
    int Perfect,
    int Legacy,
    int Total);

/// <summary>
/// An item a Legacy stone dropped; without Legacy cards an item at its highest rank converts into <see cref="SurplusCharge"/>
/// instead. With cards a duplicate adds a copy (<see cref="CopiesBefore"/> to <see cref="CopiesAfter"/>), and enough copies
/// raise the level (the copies are used up).
/// </summary>
public sealed record LegacyDrop(string StoneInstanceId, int Position, string ItemId, string DisplayName, int RankBefore, int RankAfter, int SurplusCharge)
{
    public int CopiesBefore { get; init; }

    public int CopiesAfter { get; init; }
}

/// <summary>A LuckyBonus roll: it wins when <see cref="Roll"/> (0-99) is below <see cref="ChancePercent"/>.</summary>
public sealed record LuckyRoll(string ItemId, int ChancePercent, int Roll, bool Won, string? OutcomeId);

/// <summary>The Freeze bank: paid in full by a qualifying TOPPLE, then refilled by its Freeze stones up to the cap.</summary>
public sealed record FrozenChange(
    IReadOnlyList<RewardAmount> BankBefore,
    IReadOnlyList<RewardAmount> Paid,
    IReadOnlyList<RewardAmount> Banked,
    IReadOnlyList<RewardAmount> BankAfter);

/// <param name="Current">Progress towards the target's count when the TOPPLE resolved.</param>
public sealed record PerfectResult(PerfectTarget Target, bool Satisfied, bool Claimed, int Current, int Needed);

/// <summary>Progression results of one TOPPLE (Phase 4), resolved with the sequence's frozen config and loadout.</summary>
/// <param name="MultiplierBasisPoints">The multiplier this TOPPLE applied: the value before its own increase.</param>
/// <param name="Loadout">The loadout the sequence locked at its first PLACE.</param>
/// <param name="LoadoutAfter">The player's loadout for the next sequence: new items fill free slots.</param>
/// <param name="NextPerfectTarget">The target of the next sequence: unchanged unless claimed or no longer drawable.</param>
public sealed record ToppleProgress(
    ChargeAward Charge,
    int LevelBefore,
    int LevelAfter,
    int MultiplierBasisPoints,
    int MultiplierAfterBasisPoints,
    IReadOnlyList<LegacySlot> Loadout,
    IReadOnlyList<LegacyDrop> LegacyDrops,
    IReadOnlyList<LuckyRoll> LuckyRolls,
    IReadOnlyList<string> LoadoutAfter,
    FrozenChange Frozen,
    PerfectResult? Perfect,
    PerfectTarget? NextPerfectTarget)
{
    /// <summary>The stone tier's bonus this TOPPLE applied, in basis points (ADR-0019); 0 without tiers.</summary>
    public int TierBonusBasisPoints { get; init; }

    /// <summary>What the levels gained pay (ADR-0019), one amount per reward type; empty without a level-up.</summary>
    public IReadOnlyList<RewardAmount> LevelUpRewards { get; init; } = [];

    /// <summary>The level-up fills the turn wallet to its capacity when the TOPPLE is committed (ADR-0019).</summary>
    public bool RefillTurns { get; init; }
}

public static class AnimationModes
{
    public const string Normal = "Normal";
    public const string Fast = "Fast";
    public const string Skip = "Skip";

    public static readonly IReadOnlyList<string> All = [Normal, Fast, Skip];

    public static bool IsValid(string? mode) => mode is not null && All.Contains(mode, StringComparer.Ordinal);
}

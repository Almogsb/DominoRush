using System.Text.Json.Serialization;
using DominoRush.Domain;

namespace DominoRush.Application;

// Client-facing contracts. Stone views deliberately omit the hidden Mystery token, the random
// context and the command id; the client only ever receives what it is allowed to see.

public sealed record TurnWalletView(int Current, int Capacity, int RegenerationIntervalSeconds, DateTimeOffset? NextTurnAt);

public sealed record StoneView(
    string InstanceId,
    string DefinitionId,
    int Position,
    DateTimeOffset PlacedAt,
    string Rarity,
    string VisualToken,
    bool IsMystery,
    IReadOnlyList<RewardAmount> GuaranteedRewards);

public sealed record SequenceView(string SequenceId, string Status, string? ConfigVersion, IReadOnlyList<StoneView> Stones, SequencePreview Preview);

public sealed record RewardTypeView(string Id, string DisplayName);

/// <param name="AbilityId">What the stone does when it falls, for example FireBurst; see <see cref="Ability"/>.</param>
/// <param name="Ability">The config's description of that ability.</param>
public sealed record StoneCatalogView(
    string Id,
    string DisplayName,
    string Rarity,
    string VisualToken,
    bool IsMystery,
    IReadOnlyList<RewardAmount> GuaranteedRewards,
    string AbilityId,
    string Ability);

/// <summary>Player progression (Phase 4); every member after <see cref="Level"/> is empty when the config has none.</summary>
public sealed record ProgressionView(int Level)
{
    public long Charge { get; init; }

    public long LifetimeCharge { get; init; }

    /// <summary>The next level and the lifetime Charge it needs; null at the highest level or without levels.</summary>
    public LevelThreshold? NextLevel { get; init; }

    /// <summary>Stones that unlock at a higher level, lowest level first.</summary>
    public IReadOnlyList<UnlockView> Unlocks { get; init; } = [];

    /// <summary>Topple Multiplier above x1.0 in basis points; it applies to <see cref="MultiplierRewardTypes"/> only.</summary>
    public int MultiplierBonusBasisPoints { get; init; }

    public int MultiplierStepBasisPoints { get; init; }

    public int MultiplierMaxBonusBasisPoints { get; init; }

    /// <summary>How much the multiplier cap rises per level (ADR-0015); 0 when the cap is fixed.</summary>
    public int MultiplierMaxBonusPerLevelBasisPoints { get; init; }

    public IReadOnlyList<string> MultiplierRewardTypes { get; init; } = [];

    /// <summary>The next capacity upgrade; null when the config has no capacity upgrades.</summary>
    public CapacityUpgradeView? CapacityUpgrade { get; init; }

    public PerfectTargetView? PerfectTarget { get; init; }

    public int PerfectClaims { get; init; }

    public IReadOnlyList<LegacyItemView> Inventory { get; init; } = [];

    /// <summary>Items chosen for the next sequence (locked into it by its first PLACE).</summary>
    public IReadOnlyList<string> Loadout { get; init; } = [];

    public int LoadoutSlots { get; init; }

    /// <summary>The loadout can change only while the active sequence is empty.</summary>
    public bool LoadoutEditable { get; init; }

    /// <summary>Bonus banked by Freeze stones; the next qualifying TOPPLE pays all of it.</summary>
    public IReadOnlyList<RewardAmount> FrozenBank { get; init; } = [];

    public IReadOnlyList<RewardAmount> FrozenBankCap { get; init; } = [];

    /// <summary>The stones' tier at this level (ADR-0019); 1 without tiers.</summary>
    public int StoneTier { get; init; } = 1;

    /// <summary>The tier's bonus on the sequence's own rewards, in basis points; 0 at tier 1 or without tiers.</summary>
    public int TierBonusBasisPoints { get; init; }

    /// <summary>Whether a level-up refills the turns (ADR-0019).</summary>
    public bool LevelUpRefillsTurns { get; init; }

    /// <summary>The next levels with the Charge, rewards, tier and unlocks each brings (the level road); empty at the top.</summary>
    public IReadOnlyList<LevelRoadStep> Road { get; init; } = [];
}

/// <param name="Tier">The stone tier from this level on; <paramref name="NewTier"/> when it is the first level of that tier.</param>
public sealed record LevelRoadStep(int Level, long LifetimeCharge, IReadOnlyList<RewardAmount> Rewards, int Tier, bool NewTier, IReadOnlyList<string> Unlocks);

public sealed record UnlockView(string StoneId, string DisplayName, string VisualToken, int UnlockLevel);

/// <param name="Cost">Charge the next upgrade costs; null at the maximum capacity.</param>
/// <param name="MaxCapacity">The configured ceiling; null means turn capacity is unbounded and upgrades never end.</param>
public sealed record CapacityUpgradeView(int Capacity, int? MaxCapacity, int Upgrades, long? Cost, int? Step, int? CapacityAfter, bool AtMaximum, bool Affordable);
public sealed record PerfectTargetView(PerfectTarget Target, string Description);

public sealed record LegacyItemView(string ItemId, string DisplayName, string Rarity, int Rank, int MaxRank, string Effect, bool Equipped)
{
    /// <summary>Legacy cards: levels never end; <see cref="MaxRank"/> is the full-strength level.</summary>
    public bool Endless { get; init; }

    /// <summary>Legacy cards: duplicate copies collected towards the next level, and how many it needs.</summary>
    public int Copies { get; init; }

    public int CopiesNeeded { get; init; }

    /// <summary>What the item does one level higher; null when it cannot rise.</summary>
    public string? NextEffect { get; init; }
}

public sealed record RunSummaryView(string RunId, string SequenceId, DateTimeOffset CreatedAt, int StoneCount, IReadOnlyList<RewardAmount> Totals, string OutcomeHash);

/// <param name="DevTools">The server runs the dev sandbox (--dev): dev config, dev panel and dev shortcuts.</param>
public sealed record FeatureFlagsView(bool Combos, bool ChainReactions, bool ToppleCharge, bool PerfectTopple, bool Legacy, bool FastAnimationUi, bool DevTools)
{
    public bool CapacityUpgrades { get; init; }

    public bool ToppleMultiplier { get; init; }
}

/// <param name="Modes">Values accepted by the API.</param>
/// <param name="UiModes">Values offered by the UI (presentation only; every mode has the same outcome).</param>
public sealed record AnimationSettingsView(IReadOnlyList<string> Modes, IReadOnlyList<string> UiModes, double FastSpeedFactor);

public sealed record EventView(string Id, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Theme);

public sealed record BootstrapResponse(
    DateTimeOffset ServerTime,
    long Revision,
    string ConfigVersion,
    TurnWalletView TurnWallet,
    IReadOnlyList<RewardAmount> Wallet,
    IReadOnlyList<RewardTypeView> RewardTypes,
    SequenceView ActiveSequence,
    ProgressionView Progression,
    IReadOnlyList<StoneCatalogView> StoneCatalog,
    RunSummaryView? LastRun,
    FeatureFlagsView FeatureFlags,
    AnimationSettingsView Animation,
    EventView? Event)
{
    /// <summary>
    /// Who is playing, in the shared authentication modes (ADR-0013). Omitted in the single-player <c>local</c> mode, whose
    /// bootstrap stays exactly as before.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SessionView? Session { get; init; }

    /// <summary>The continuation spec features (economy, battle, daily gift, notifications, Machine, Empire, season).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MetaView? Meta { get; init; }

    /// <summary>Domino Rush 2.0: which core this player plays and what a STRIKE costs (v15+).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CoreView? Core { get; init; }

    /// <summary>Domino Rush 2.0: the endless line state; null on the sequence core.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LineView? Line { get; init; }
}

/// <param name="AuthMode"><c>dev-users</c> or <c>jwt</c>.</param>
/// <param name="DisplayName">Not sensitive: the dev user name, or a label derived from the random player id (never a token claim).</param>
public sealed record SessionView(string AuthMode, string DisplayName);

public sealed record PlaceResponse(long Revision, TurnWalletView TurnWallet, StoneView PlacedStone, SequencePreview SequencePreview);

/// <param name="GuaranteedTotals">Base rewards, combos and fixed reaction grants: everything that was known before TOPPLE.</param>
/// <param name="BonusTotals">Mystery reveals and Fire strengths: resolved at TOPPLE, always positive.</param>
/// <param name="ReactionTotals">Everything Fire, Lightning, Chain and Magnet added (guaranteed and bonus parts).</param>
public sealed record LedgerSummaryView(
    int EntryCount,
    IReadOnlyList<RewardAmount> Totals,
    IReadOnlyList<RewardAmount> GuaranteedTotals,
    IReadOnlyList<RewardAmount> BonusTotals,
    IReadOnlyList<RewardAmount> BaseTotals,
    IReadOnlyList<RewardAmount> ComboTotals,
    IReadOnlyList<RewardAmount> ReactionTotals)
{
    /// <summary>Freeze bank, Legacy bonuses, Perfect reward and multiplier (Phase 4).</summary>
    public IReadOnlyList<RewardAmount> ProgressionTotals { get; init; } = [];
}

public sealed record NewSequenceView(string SequenceId, int Length);

/// <summary>Returned by TOPPLE and, byte for byte, by the saved replay endpoint.</summary>
public sealed record ToppleResponse(
    string RunId,
    long Revision,
    string SequenceId,
    string ConfigVersion,
    string OutcomeHash,
    DateTimeOffset CreatedAt,
    string AnimationMode,
    int StoneCount,
    bool IsQualifying,
    bool SafetyLimitReached,
    LedgerSummaryView LedgerSummary,
    IReadOnlyList<RewardLedgerEntry> Ledger,
    IReadOnlyList<MysteryResolution> MysteryReveals,
    IReadOnlyList<ComboAchievement> Combos,
    IReadOnlyList<WildAssignment> WildAssignments,
    IReadOnlyList<ReactionBurst> Reactions,
    IReadOnlyList<StoneView> Stones,
    AnimationTimeline Timeline,
    IReadOnlyList<RewardAmount> Wallet,
    NewSequenceView NewSequence)
{
    /// <summary>Charge award, level, multiplier change, Perfect result, Legacy changes and Freeze bank (Phase 4); null for older runs.</summary>
    public ToppleProgress? Progress { get; init; }

    /// <summary>Attack charge and shields granted (continuation spec 2); omitted for runs without battles.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ToppleBattle? Battle { get; init; }
}

/// <summary>Answer of a capacity upgrade or a loadout change: the new revision and the player's progression.</summary>
public sealed record ProgressionResponse(long Revision, TurnWalletView TurnWallet, ProgressionView Progression);

public sealed record PlaceCommand(string IdempotencyKey, long ExpectedRevision);

public sealed record ToppleCommand(string IdempotencyKey, long ExpectedRevision, string SequenceId, string AnimationMode);

public sealed record UpgradeCapacityCommand(string IdempotencyKey, long ExpectedRevision);

public sealed record SetLegacyLoadoutCommand(string IdempotencyKey, long ExpectedRevision, IReadOnlyList<string> Items);

/// <summary>An open Stoke tap: the client shows the bar until it expires. The target comes from the server seed.</summary>
public sealed record StokePendingView(int TargetMs, DateTimeOffset StartedAt, DateTimeOffset ExpiresAt, int BarMilliseconds);

/// <summary>The Stoke wallet (WP2.1): Sparks, Heat, qualifying runs, free placements and whether a miss sealed the run.</summary>
public sealed record StokeView(int Sparks, int Heat, long QualifyingTopples, int BonusStones, bool MissSeal)
{
    public StokePendingView? Pending { get; init; }

    public int UnlockQualifyingTopples { get; init; }

    public int SparkCost { get; init; }

    public int MaxHeat { get; init; }

    public int MaxSparks { get; init; }

    public IReadOnlyList<BlueprintOfferView> BlueprintOffers { get; init; } = [];

    public string? BlueprintChosen { get; init; }

    public string? BlueprintCompleted { get; init; }
}

/// <summary>One of the three run-start Blueprint offers (WP2.1).</summary>
public sealed record BlueprintOfferView(
    string Id,
    string Title,
    string Trigger,
    int Threshold,
    string Weakness,
    int CoinsBonusBasisPoints,
    int Gems,
    int Heat,
    int Sparks,
    int TowerDamage);

public sealed record StokeStartCommand(string IdempotencyKey, long ExpectedRevision);

public sealed record StokeResolveCommand(string IdempotencyKey, long ExpectedRevision, int ElapsedMs);

public sealed record StokeStartResponse(long Revision, StokeView Stoke);

public sealed record BlueprintSelectCommand(string IdempotencyKey, long ExpectedRevision, string CardId);

public sealed record BlueprintSelectResponse(long Revision, StokeView Stoke);

public sealed record StokeResolveResponse(long Revision, StokeView Stoke, string Zone, int Stones, int HeatDelta, int SparkRefund, bool SealsRun, bool Expired);

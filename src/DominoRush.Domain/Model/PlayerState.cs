using System.Text.Json.Serialization;
namespace DominoRush.Domain;

/// <summary>A reward or balance amount of one reward type (for example Coins).</summary>
public sealed record RewardAmount(string RewardType, long Amount);

/// <summary>Current turns may exceed <paramref name="Capacity"/> after a bonus; capacity is the regeneration target.</summary>
public sealed record TurnWallet(int Current, int Capacity, int RegenerationIntervalSeconds, DateTimeOffset LastRegenerationAt);

/// <summary>
/// <see cref="Toppling"/> is never persisted: a topple is resolved and committed inside one locked unit of work.
/// </summary>
public enum SequenceStatus
{
    Building,
    Toppling,
    Consumed,
}

/// <summary>Properties fixed when a stone is placed; later config changes cannot alter them.</summary>
public sealed record StoneAttributes(
    string AbilityId,
    string Rarity,
    string VisualToken,
    bool IsMystery,
    IReadOnlyList<RewardAmount> BaseRewards,
    string? MysteryPoolId);

/// <param name="HiddenResolutionToken">Mystery nonce; server-side only, never mapped to a client view.</param>
public sealed record PlacedStone(
    string InstanceId,
    string DefinitionId,
    int Position,
    DateTimeOffset PlacedAt,
    string PlaceCommandId,
    string RandomContextId,
    StoneAttributes VisibleAttributes,
    string? HiddenResolutionToken);

/// <param name="ConfigVersion">Stamped by the first PLACE; null while the sequence is empty.</param>
public sealed record ActiveSequence(
    string SequenceId,
    DateTimeOffset CreatedAt,
    SequenceStatus Status,
    string? ConfigVersion,
    IReadOnlyList<PlacedStone> Stones)
{
    /// <summary>
    /// Fingerprint of the config snapshot stamped by the first PLACE. The sequence is resolved with exactly
    /// that snapshot; null while empty, and for sequences started before snapshots existed.
    /// </summary>
    public string? ConfigFingerprint { get; init; }

    /// <summary>
    /// The Legacy loadout locked by the first PLACE (spec 6.2): item ids with the ranks they had then. Every PLACE
    /// and the TOPPLE of this sequence use exactly these effects; null while empty and for sequences from before Phase 4.
    /// </summary>
    public IReadOnlyList<LegacySlot>? LockedLegacyLoadout { get; init; }
}

/// <summary>
/// An owned Legacy item. Without Legacy cards its rank is capped by the item's maxRank (v4); with cards the rank is an
/// endless card level and <see cref="Copies"/> counts the duplicates collected towards the next level.
/// </summary>
public sealed record LegacyItemStack(string ItemId, int Rank)
{
    public int Copies { get; init; }
}

/// <summary>An equipped item as locked into a sequence; the name is kept for display only.</summary>
public sealed record LegacySlot(string ItemId, int Rank, string DisplayName);

/// <summary>
/// The persisted Perfect Topple target (spec 6.3), a frozen copy of its template and reward, so a config change can
/// never alter or break it. It is generated only from stones the player can draw and lasts until a TOPPLE claims it.
/// </summary>
/// <param name="MinLength">Stones the sequence needs, never below the qualifying length.</param>
public sealed record PerfectTarget(
    string TargetId,
    int Generation,
    string TemplateId,
    string DisplayName,
    string Kind,
    string? StoneId,
    int Count,
    int MinLength,
    IReadOnlyList<RewardAmount> Rewards,
    int Charge);

/// <summary>
/// Player progression. <see cref="Charge"/> is a progression currency, never part of the reward wallet; it is always
/// <c>LifetimeCharge - ChargeSpent</c>. Everything here changes only by TOPPLE, capacity upgrades and dev tools.
/// </summary>
public sealed record Progression(int Level)
{
    public long Charge { get; init; }

    public long LifetimeCharge { get; init; }

    /// <summary>Charge spent on capacity upgrades.</summary>
    public long ChargeSpent { get; init; }

    public int CapacityUpgrades { get; init; }

    /// <summary>Turn capacity bought with upgrades.</summary>
    public int CapacityGained { get; init; }

    /// <summary>Topple Multiplier above x1.0 in basis points (500 = x1.05); never decreases in the prototype.</summary>
    public int MultiplierBonusBasisPoints { get; init; }

    public int PerfectClaims { get; init; }

    /// <summary>Perfect targets generated so far; it is the random context of the next one.</summary>
    public int PerfectGeneration { get; init; }

    /// <summary>Bonus banked by Freeze stones, paid by the next qualifying TOPPLE.</summary>
    public IReadOnlyList<RewardAmount> FrozenBank { get; init; } = [];
}

public sealed record ToppleHistoryEntry(
    string RunId,
    string SequenceId,
    long RevisionAfter,
    DateTimeOffset CreatedAt,
    int StoneCount,
    IReadOnlyList<RewardAmount> Totals,
    string OutcomeHash);

public sealed record PlayerState(
    string PlayerId,
    long Revision,
    DateTimeOffset CreatedAt,
    string ConfigVersion,
    IReadOnlyList<RewardAmount> Wallet,
    TurnWallet TurnWallet,
    ActiveSequence ActiveSequence,
    Progression Progression,
    IReadOnlyList<ToppleHistoryEntry> ToppleHistory)
{
    /// <summary>Owned Legacy items (Phase 4); the inventory may hold more items than the loadout has slots.</summary>
    public IReadOnlyList<LegacyItemStack> Inventory { get; init; } = [];

    /// <summary>Items chosen for the next sequence; locked into it by its first PLACE.</summary>
    public IReadOnlyList<string> LegacyLoadout { get; init; } = [];

    /// <summary>Current Perfect Topple target; null until the first one is generated.</summary>
    public PerfectTarget? PerfectTarget { get; init; }

    /// <summary>Every Coin and Gem change (continuation spec 5); the wallet always equals what the ledger explains.</summary>
    public CurrencyLedger Ledger { get; init; } = new();

    /// <summary>Attack charges, shields, the open attack session and the attack log (continuation spec 2-4).</summary>
    public BattleState Battle { get; init; } = new();

    /// <summary>Daily gift and login streak (continuation spec 6).</summary>
    public DailyRewardState Daily { get; init; } = new();

    /// <summary>Domino Machine upgrade levels (continuation spec 8.1); permanent.</summary>
    public MachineState Machine { get; init; } = new();

    /// <summary>Domino Empire buildings and prestige tier (continuation spec 8.2); permanent.</summary>
    public EmpireState Empire { get; init; } = new();

    /// <summary>Progress in the current season (continuation spec 7); reset when a new season starts.</summary>
    public SeasonProgress Season { get; init; } = new();

    /// <summary>Relics of completed seasons; permanent and never competitive power.</summary>
    public IReadOnlyList<Relic> Relics { get; init; } = [];

    /// <summary>In-app notification queue (continuation spec 10).</summary>
    public NotificationState Notifications { get; init; } = new();

    /// <summary>Progress in temporary side-game events (ADR-0038).</summary>
    public SideGamesState SideGames { get; init; } = new();

    /// <summary>Domino Rush 2.0 Stoke wallet and tap (WP2.1); null until the player first plays a v13 config.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StokeState? Stoke { get; init; }

    /// <summary>Domino Rush 2.0 endless line state; null until the player first plays a line-mode config.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LineState? Line { get; init; }

    /// <summary>Analytics and personalization consent (WP5.2); null means both are off.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConsentState? Consent { get; init; }

    /// <summary>Domino Rush 2.0 tower; null until the player first plays a line-mode config.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TowerState? Tower { get; init; }

    /// <summary>The newest committed line knocks (bounded), next to the topple history; null when the player has none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LineKnock>? LineHistory { get; init; }

    public long Balance(string rewardType) =>
        Wallet.FirstOrDefault(b => string.Equals(b.RewardType, rewardType, StringComparison.Ordinal))?.Amount ?? 0;

    public int RankOf(string itemId) =>
        Inventory.FirstOrDefault(i => string.Equals(i.ItemId, itemId, StringComparison.Ordinal))?.Rank ?? 0;
}

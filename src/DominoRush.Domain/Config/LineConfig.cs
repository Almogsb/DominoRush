namespace DominoRush.Domain;

/// <summary>
/// Which core a player plays (Domino Rush 2.0). <c>line</c> is the one-button endless first-person line; <c>sequence</c>
/// is the frozen v14 build-then-topple core kept for replays and rollback.
/// </summary>
public sealed record CoreRules(string Mode, int KnockCostTurns, int AutoKnockMs)
{
    public const string Line = "line";
    public const string Sequence = "sequence";

    public static readonly IReadOnlyList<string> All = [Line, Sequence];

    public bool IsLine => IsLineMode(Mode);

    public static bool IsLineMode(string? mode) => string.Equals(mode, Line, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The endless line (Domino Rush 2.0 core rework). Every value is configuration so the line simulator can tune the
/// economy without a code change; a released version freezes them.
/// </summary>
/// <param name="Bets">The base bet levels (v16+). Absent or empty means x1 only, as in v15.</param>
/// <param name="BetGrowth">
/// v17+: when true the base levels repeat in every decade (x10, x100, ...) for as long as a STRIKE with them is
/// affordable, so the top multiplier grows with the player's turns (10,000 turns unlock up to x10,000). False keeps
/// the fixed ladder, as in v16.
/// </param>
/// <param name="Effects">
/// v18+: tuned percentages for the line ability stones. Absent keeps the v16 behaviour (Echo +3 at 50%, Bomb +2 at 50%,
/// Chain last 3 at 50%, Key bridge at full value, Fire queues two 50% stream tiles).
/// </param>
public sealed record LineRules(
    int Pips,
    LineMultiplierRules Multiplier,
    LineTokenRules Tokens,
    LineShieldRules Shields,
    LineSafetyRules Safety,
    LinePatternRules Patterns,
    IReadOnlyList<int>? Bets = null,
    bool BetGrowth = false,
    LineStoneEffectRules? Effects = null);

/// <summary>v18 line stone percentages; every field defaults to the frozen v16 value.</summary>
public sealed record LineStoneEffectRules(
    int EchoTargets = 3,
    int EchoShareBp = 5_000,
    int BombTargets = 2,
    int BombShareBp = 5_000,
    int ChainTargets = 3,
    int ChainShareBp = 5_000,
    int KeyBridgeShareBp = 10_000,
    bool FireForcesNext = false,
    int GraceSaves = 0);

/// <param name="BaseBp">Multiplier of streak 0 and 1, in basis points (10000 = x1.0).</param>
/// <param name="SqrtStepBp">Added per whole step of sqrt(streak); the streak multiplier is sub-linear.</param>
public sealed record LineMultiplierRules(int BaseBp, int SqrtStepBp, int CapBp);

/// <param name="PerfectLineAt">Consecutive matches that grant one attack token.</param>
/// <param name="RevealsPerToken">Reveals in one knock that also grant a token.</param>
public sealed record LineTokenRules(int PerfectLineAt, int RevealsPerToken, int MaxPerKnock);

public sealed record LineShieldRules(int RevealsPerShield, int MaxPerKnock);

/// <summary>Technical caps mirroring ADR-0032: beyond them the visual continues but payouts stop.</summary>
public sealed record LineSafetyRules(int MaxRewardEvents, int MaxCascadeTiles);

/// <summary>
/// Patterns paid at the completing tile (or at run end for a Mystery). Family based, never exact-type streaks:
/// a Value Run counts stones of the Value family, and the reaction duo is Fire + Chain in one knock.
/// </summary>
public sealed record LinePatternRules(
    IReadOnlyList<LineValueRunStep> ValueRuns,
    RewardAmount ReactionDuo,
    int ArmedRunStreak,
    int ArmedDamageBp,
    int MysteryStreakBp,
    long MysteryCap)
{
    public LineValueRunStep? ValueRunStep(int count) =>
        ValueRuns.FirstOrDefault(step => step.Count == count);
}

/// <param name="Count">Value stones in a row that complete the step.</param>
public sealed record LineValueRunStep(int Count, long Coins, long Gems);

/// <summary>
/// The player's tower (Domino Rush 2.0): five zones, each with a level, tribute and shield slots. An attacker sees the
/// zones marked visible and picks one; attacks loot tribute, never the defender's main wallet.
/// </summary>
public sealed record TowerRules(
    int Levels,
    IReadOnlyList<TowerZoneDefinition> Zones,
    TowerUpgradeRules Upgrade,
    int ShieldSlotsBase,
    int ShieldSlotsPerLevel,
    long TributeCapBase,
    long TributeCapPerLevel,
    long DailyGrant,
    int LootShareBp,
    long DailyCap,
    long ProtectedFloor)
{
    public int ShieldSlotsAt(int level) => ShieldSlotsBase + Math.Max(0, level - 1) * ShieldSlotsPerLevel;

    public long TributeCapAt(int level) => TributeCapBase + Math.Max(0, level - 1) * TributeCapPerLevel;
}

/// <param name="AttackerVisible">Whether an attacker may pick this zone; three of the five are visible.</param>
public sealed record TowerZoneDefinition(string Id, string DisplayName, bool AttackerVisible);

/// <param name="CoinsStep">Added per level above the first, so later levels cost more.</param>
public sealed record TowerUpgradeRules(long CoinsBase, long CoinsStep, long GemsBase, long GemsStep)
{
    public long CoinsAt(int level) => CoinsBase + Math.Max(0, level - 1) * CoinsStep;

    public long GemsAt(int level) => GemsBase + Math.Max(0, level - 1) * GemsStep;
}

/// <summary>Elo rating of the attack side game; the result is damage / maxDamage in [0, 1].</summary>
public sealed record RatingRules(int Start, int K)
{
    public static readonly RatingRules Default = new(1000, 24);
}

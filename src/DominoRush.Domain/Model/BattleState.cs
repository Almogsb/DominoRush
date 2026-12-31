namespace DominoRush.Domain;

/// <summary>An attack earned by a TOPPLE with ATTACK stones (continuation spec 2), waiting to be used.</summary>
/// <param name="Multiplier">The attack reward multiplier earned by the toppled sequence (at least 1, capped by config).</param>
public sealed record AttackCharge(string ChargeId, int Multiplier, string SourceRunId, DateTimeOffset EarnedAt);

public static class AttackTargetKinds
{
    /// <summary>Another real player of the shared modes.</summary>
    public const string Player = "Player";

    /// <summary>A server-simulated practice rival (the only targets in the single-player local mode).</summary>
    public const string Rival = "Rival";
}

/// <param name="Level">The target's level when the session started (for display and the reward table).</param>
public sealed record AttackTarget(string Kind, string TargetId, string DisplayName, int Level);

/// <summary>
/// The marker of the timing mini-game (continuation spec 4), derived from the session seed. The marker starts at
/// <see cref="PhaseBasisPoints"/> of the bar (0-10000), moves in <see cref="Direction"/> (+1 right, -1 left) and crosses
/// the whole bar every <see cref="PeriodMs"/>, bouncing at both ends; the server recomputes its position from these
/// numbers and the elapsed tap time alone.
/// </summary>
public sealed record TimingPattern(int PeriodMs, int PhaseBasisPoints, int Direction, int DurationMs);

public static class AttackSessionStatus
{
    public const string Open = "Open";
    public const string Resolved = "Resolved";
}

/// <summary>How an attack session measures its tap. v14 attacks use the bouncing marker; line attacks reuse StokeMath.</summary>
public static class AttackTimingModes
{
    public const string Marker = "marker";
    public const string Stoke = "stoke";
}

/// <summary>
/// One attack in progress (continuation spec 3.1). Starting it locks the charge (it leaves the stored charges), freezes
/// the target's shield count and the multiplier, and fixes the seed of the timing game; a session is resolved once.
/// </summary>
public sealed record AttackSession(
    string SessionId,
    AttackCharge Charge,
    AttackTarget Target,
    int TargetShieldSnapshot,
    long Seed,
    TimingPattern Pattern,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string Status)
{
    /// <summary>The source of a revenge attack (the session in which the target attacked this player); null otherwise.</summary>
    public string? RevengeOf { get; init; }

    /// <summary>The attacker's base reward, fixed at start from the attacker's level; the defender's loss uses it too.</summary>
    public long BaseReward { get; init; }

    /// <summary>The tower zone the attacker picked (Domino Rush 2.0 line attacks); null for a v14 attack.</summary>
    public string? ZoneId { get; init; }

    /// <summary>Damage bonus of an armed Attack tile at run end (10000 = no bonus).</summary>
    public int ArmedBonusBasisPoints { get; init; } = BattleMath.NoBonusBasisPoints;

    /// <summary>The target's Elo rating when the session started (Domino Rush 2.0).</summary>
    public int TargetRating { get; init; } = 1000;

    /// <summary><see cref="AttackTimingModes.Marker"/> (v14) or <see cref="AttackTimingModes.Stoke"/> (line mode).</summary>
    public string TimingMode { get; init; } = AttackTimingModes.Marker;

    /// <summary>The server seed of the Stoke bar in line mode; null for a v14 marker session.</summary>
    public int? StokeSeed { get; init; }
}

/// <summary>The timing part of an attack's result, judged once from the session, the tap and the server's time.</summary>
public sealed record AttackJudgement(
    string TimingZone,
    int TimingBonusBasisPoints,
    long? TapMs,
    int? MarkerBasisPoints,
    int ShieldFactorBasisPoints,
    int EffectiveMultiplierBasisPoints,
    long AttackerReward,
    bool TimedOut);

public static class TimingZones
{
    public const string Perfect = "PERFECT";
    public const string Great = "GREAT";
    public const string Good = "GOOD";
    public const string Miss = "MISS";
}

/// <summary>The server-calculated outcome of one attack (continuation spec 3.3, 3.4, 4).</summary>
/// <param name="TapMs">Elapsed milliseconds of the tap as the client reported it; null when nobody tapped (MISS).</param>
/// <param name="MarkerBasisPoints">Where the marker was at <paramref name="TapMs"/> (0-10000); null without a tap.</param>
/// <param name="EffectiveMultiplierBasisPoints">max(1, attackMultiplier x shieldFactor) in basis points (10000 = x1).</param>
/// <param name="TimedOut">The session expired without a valid tap and resolved as MISS.</param>
public sealed record AttackResult(
    string SessionId,
    string TimingZone,
    int TimingBonusBasisPoints,
    long? TapMs,
    int? MarkerBasisPoints,
    int AttackMultiplier,
    int ShieldSnapshot,
    int ShieldFactorBasisPoints,
    int EffectiveMultiplierBasisPoints,
    long BaseReward,
    long AttackerReward,
    long DefenderLoss,
    int ShieldsConsumed,
    bool TimedOut,
    DateTimeOffset ResolvedAt)
{
    /// <summary>Tower damage of a line attack (0 for a v14 attack).</summary>
    public int TowerDamage { get; init; }

    /// <summary>Tribute looted from the target's tower (0 for a v14 attack).</summary>
    public long TowerLoot { get; init; }

    /// <summary>The attacker's Elo change (Domino Rush 2.0); 0 when rating is not configured.</summary>
    public int RatingDelta { get; init; }
}

public static class AttackRoles
{
    public const string Attacker = "Attacker";
    public const string Defender = "Defender";
}

/// <summary>One line of a player's attack log; a defender's line offers revenge on the attacker.</summary>
/// <param name="Coins">Coins won (attacker) or lost (defender).</param>
public sealed record AttackLogEntry(
    string SessionId,
    string Role,
    string OpponentKind,
    string OpponentId,
    string OpponentName,
    DateTimeOffset At,
    string TimingZone,
    long Coins,
    int ShieldsConsumed)
{
    public bool RevengeTaken { get; init; }
}

/// <summary>What an incoming attack did to this defender, kept so that applying it again changes nothing.</summary>
public sealed record IncomingAttack(string SessionId, string AttackerId, int ShieldsConsumed, long Loss, DateTimeOffset At)
{
    /// <summary>Tribute looted from the defender's tower by a Domino Rush 2.0 attack.</summary>
    public long TowerLoot { get; init; }

    /// <summary>Damage done to the defender's tower zone.</summary>
    public int TowerDamage { get; init; }

    /// <summary>The defender's Elo change; the attacker's is the opposite.</summary>
    public int RatingDelta { get; init; }
}

/// <summary>The earliest time this player may attack <paramref name="TargetId"/> again (per-target cooldown).</summary>
public sealed record TargetCooldown(string TargetId, DateTimeOffset Until);

/// <summary>What a player knows about the practice rival of a server day; rivals never touch a real player's state.</summary>
public sealed record RivalState(string RivalId, int Shields, long Coins, string Day);

/// <summary>
/// What a TOPPLE granted for battles (continuation spec 2), stored with the run and covered by its outcome hash: at most
/// one attack charge (or its overflow Coins) and the shields of its SHIELD stones (beyond capacity, Coins).
/// </summary>
/// <param name="Retriggers">Chain replays of ATTACK stones; they count toward the multiplier when the config says so.</param>
/// <param name="ChargeId">The charge granted; null when the sequence had no ATTACK stone or the charge overflowed.</param>
public sealed record ToppleBattle(
    int AttackStones,
    int BestConsecutive,
    int Retriggers,
    int Multiplier,
    string? ChargeId,
    long ChargeOverflowCoins,
    int ShieldStones,
    int ShieldsGranted,
    int ShieldsBefore,
    int ShieldsAfter,
    int MaxShields,
    long ShieldOverflowCoins);

/// <summary>Battle state of one player (continuation spec 2, 3, 4, 11).</summary>
public sealed record BattleState
{
    public IReadOnlyList<AttackCharge> Charges { get; init; } = [];

    public int Shields { get; init; }

    /// <summary>Counter of earned charges and started sessions; it makes their ids unique per player.</summary>
    public long Serial { get; init; }

    public AttackSession? ActiveSession { get; init; }

    public AttackResult? LastResult { get; init; }

    public IReadOnlyList<AttackLogEntry> Log { get; init; } = [];

    public IReadOnlyList<IncomingAttack> Incoming { get; init; } = [];

    public IReadOnlyList<TargetCooldown> Cooldowns { get; init; } = [];

    public IReadOnlyList<RivalState> Rivals { get; init; } = [];

    /// <summary>Server day (yyyy-MM-dd) that <see cref="LossToday"/> counts.</summary>
    public string? LossDay { get; init; }

    public long LossToday { get; init; }

    public long AttacksMade { get; init; }

    public long AttacksReceived { get; init; }

    public int TimingAttempts { get; init; }

    public int TimingPerfects { get; init; }

    /// <summary>Set when the PERFECT rate is above the configured threshold, for review; it never changes a result.</summary>
    public bool TimingFlagged { get; init; }

    /// <summary>Elo rating of the attack side game (Domino Rush 2.0); 1000 until the first rated attack.</summary>
    public int Rating { get; init; } = 1000;
}

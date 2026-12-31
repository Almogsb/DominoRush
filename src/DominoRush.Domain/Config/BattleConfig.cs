namespace DominoRush.Domain;

/// <summary>
/// Battle rules of continuation spec 2-4: what ATTACK and SHIELD stones grant, how an attack is scored, what a
/// defender may lose, who can be attacked and how the timing mini-game is judged. Null switches attacks off.
/// </summary>
public sealed record BattleRules(
    AttackRules Attack,
    ShieldRules Shield,
    DefenderRules Defender,
    TargetingRules Targeting,
    TimingRules Timing,
    RivalRules Rivals)
{
    /// <summary>Whether only a TOPPLE of the qualifying length grants attack charges and shields (BALANCING_TODO B-01).</summary>
    public bool RequiresQualifyingTopple { get; init; }

    /// <summary>Charges a player may store; a charge beyond this pays <see cref="AttackRules.ChargeOverflowCoins"/> instead.</summary>
    public int MaxAttackCharges { get; init; } = 3;

    /// <summary>Lines kept in each player's attack log.</summary>
    public int LogSize { get; init; } = 30;

    /// <summary>Elo rating of the attack side game (Domino Rush 2.0); v14 configs keep the default.</summary>
    public RatingRules Rating { get; init; } = RatingRules.Default;
}

/// <summary>
/// One attack charge per TOPPLE with ATTACK stones. Its multiplier is the larger of the <see cref="ByCount"/> step for the
/// number of ATTACK stones (plus Chain re-triggers when <see cref="ReplaysCount"/>) and the <see cref="ByConsecutive"/>
/// step for the longest adjacent run of ATTACK stones, never above <see cref="MaxAttackMultiplier"/>.
/// </summary>
public sealed record AttackRules(
    IReadOnlyList<AttackMultiplierStep> ByCount,
    IReadOnlyList<AttackMultiplierStep> ByConsecutive,
    int MaxAttackMultiplier,
    IReadOnlyList<AttackRewardStep> BaseRewardByLevel,
    long BaseRewardPerLevelAbove,
    long MaxRewardPerAttack)
{
    public bool ReplaysCount { get; init; } = true;

    /// <summary>Coins paid instead of a charge the player has no room for, so nothing is wasted.</summary>
    public long ChargeOverflowCoins { get; init; }
}

/// <param name="AtLeast">Stones (or adjacent stones) needed for <paramref name="Multiplier"/>.</param>
public sealed record AttackMultiplierStep(int AtLeast, int Multiplier);

/// <summary>Base attack reward of an attacker at <paramref name="Level"/> (and above, until the next step).</summary>
public sealed record AttackRewardStep(int Level, long Coins);

/// <summary>
/// Shields from SHIELD stones. A player holds at most <see cref="StartMax"/> plus the Machine's Shield Capacity bonus,
/// never above <see cref="Cap"/>; shields beyond that pay <see cref="OverflowCoins"/> each. Each shield of the target
/// lowers the attack multiplier by <see cref="ReductionPerShieldBasisPoints"/>, never below
/// <see cref="MinFactorBasisPoints"/> of it, and each attack consumes <see cref="ConsumedPerAttack"/> shields.
/// </summary>
public sealed record ShieldRules(
    int StartMax,
    int Cap,
    int PerStone,
    long OverflowCoins,
    int ReductionPerShieldBasisPoints,
    int MinFactorBasisPoints,
    int ConsumedPerAttack)
{
    public bool ReplaysGrant { get; init; } = true;
}

/// <summary>
/// What a real defender loses (continuation spec 3.4): <see cref="LossPercentOfBase"/> of the attacker's base reward,
/// at most <see cref="MaxLossPercentOfBalance"/> of the balance, at most <see cref="DailyLossCap"/> per server day, and
/// never below <see cref="ProtectedCoinFloor"/>. The attacker's reward is computed separately.
/// </summary>
public sealed record DefenderRules(bool LossEnabled, int LossPercentOfBase, int MaxLossPercentOfBalance, long DailyLossCap, long ProtectedCoinFloor);

/// <param name="LevelRange">A random target is at most this many levels away from the attacker.</param>
/// <param name="CooldownSeconds">The same target cannot be attacked again by the same player within this time.</param>
/// <param name="RevengeWindowSeconds">How long a defender may take revenge on an attacker.</param>
public sealed record TargetingRules(int LevelRange, int CooldownSeconds, int RevengeWindowSeconds);

/// <summary>
/// The timing mini-game (continuation spec 4). The marker crosses the bar every PeriodMs drawn between
/// <see cref="MinPeriodMs"/> and <see cref="MaxPeriodMs"/> from the session seed; a tap is valid from
/// <see cref="MinReactionMs"/> to <see cref="DurationMs"/> after the start and never later than the server has observed
/// (plus <see cref="ClockSlackMs"/>). Zones are distances from the bar centre; outside all of them is MISS (bonus x1).
/// </summary>
public sealed record TimingRules(
    int DurationMs,
    int MinReactionMs,
    int GraceMs,
    int ClockSlackMs,
    int MinPeriodMs,
    int MaxPeriodMs,
    IReadOnlyList<TimingZoneRule> Zones)
{
    /// <summary>A PERFECT rate above this (basis points) after <see cref="SuspiciousMinAttempts"/> attempts flags the player.</summary>
    public int SuspiciousPerfectRateBasisPoints { get; init; } = 6000;

    public int SuspiciousMinAttempts { get; init; } = 20;
}

/// <param name="HalfWidthBasisPoints">Distance from the centre, in basis points of the bar width (5000 = the whole half).</param>
/// <param name="BonusBasisPoints">The timing bonus (10000 = x1.0).</param>
public sealed record TimingZoneRule(string Id, int HalfWidthBasisPoints, int BonusBasisPoints);

/// <summary>Server-simulated practice rivals: the targets of the single-player mode and the fallback of the shared modes.</summary>
public sealed record RivalRules(IReadOnlyList<string> Names, int MaxShields, long MinCoins, long MaxCoins);

/// <summary>Economy settings (continuation spec 5): ledger display size and the Gem packs.</summary>
public sealed record EconomyRules
{
    /// <summary>Newest currency transactions kept in the player state for display.</summary>
    public int LedgerRecentLimit { get; init; } = Economy.DefaultRecentLimit;

    /// <summary>What Gems can buy; the only way Gems become Coins. Real-money purchase is not part of this build.</summary>
    public IReadOnlyList<GemPack> GemPacks { get; init; } = [];
}

/// <summary>A Gem pack: <see cref="Gems"/> buys <see cref="Coins"/> and/or <see cref="Turns"/> (turns may exceed capacity).</summary>
public sealed record GemPack(string Id, string DisplayName, long Gems)
{
    public long Coins { get; init; }

    public int Turns { get; init; }
}

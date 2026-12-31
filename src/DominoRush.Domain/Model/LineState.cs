namespace DominoRush.Domain;

/// <summary>
/// A delayed Mystery reward, stored when a Mystery tile is revealed and resolved exactly once at the end of the run.
/// </summary>
/// <param name="TileId">The revealed tile that produced it; part of the run's audit trail and outcome hash.</param>
public sealed record PendingMystery(string TileId, string Family, string RewardType, long BaseMin, long BaseMax);

/// <summary>
/// The endless line (Domino Rush 2.0). <see cref="OpenPip"/> is the edge the next tile must match; it is null exactly when
/// the streak is 0 (a fresh line or right after a break). <see cref="StreamSeed"/> never leaves the server.
/// </summary>
/// <param name="RevealsThisKnock">Reveals of the last knock, for the client's cascade display; it does not gate anything.</param>
/// <param name="ArmedAttack">An Attack tile is armed and fires when this run ends.</param>
/// <param name="ArmedBonus">The armed attack earned the Armed Run bonus (+50% damage).</param>
public sealed record LineState(
    string LineId,
    string StreamSeed,
    long Position,
    int? OpenPip,
    int Streak,
    int MultiplierBp,
    int RevealsThisKnock,
    bool KeyArmed,
    bool ArmedAttack,
    bool ArmedBonus,
    IReadOnlyList<PendingMystery> PendingMysteries,
    IReadOnlyList<string> RecentFamilies,
    long TotalKnocks,
    long TotalReveals,
    DateTimeOffset UpdatedAt,
    bool SkipArmed = false,
    bool FireArmed = false,
    int GraceSavesLeft = -1)
{
    public const int RecentFamilyLimit = 8;

    public static LineState Initial(string lineId, string streamSeed, DateTimeOffset now) =>
        new(lineId, streamSeed, 0, null, 0, LineMath.BaseMultiplierBp, 0, false, false, false, [], [], 0, 0, now, false, false, -1);

    public bool IsEmpty => TotalKnocks == 0;
}

/// <summary>One tile revealed by a knock (or replayed by a Chain).</summary>
/// <param name="IsReplay">A Chain re-light of an earlier reveal: it pays 50% and does not advance the stream.</param>
/// <param name="Rewards">What the reveal paid, after the multiplier and any reaction share.</param>
public sealed record LineReveal(
    int Index,
    string TypeId,
    int LeftPip,
    int RightPip,
    int? OpenPipBefore,
    bool Matched,
    bool IsReplay,
    bool IsWild,
    int MultiplierBp,
    IReadOnlyList<RewardAmount> Rewards,
    string? AbilityId);

/// <summary>
/// One committed knock, stored next to the topple history. It carries everything the client was told and the outcome
/// hash that seals it; replays are served from it.
/// </summary>
public sealed record LineKnock(
    string KnockId,
    long StateRevisionAfter,
    DateTimeOffset CreatedAt,
    string ConfigVersion,
    string LineId,
    long FirstPosition,
    IReadOnlyList<LineReveal> Reveals,
    IReadOnlyList<RewardAmount> Totals,
    IReadOnlyList<string> Patterns,
    bool Broke,
    int StreakAfter,
    int MultiplierBpAfter,
    bool SafetyLimitReached,
    string? TokenChargeId,
    int ShieldsGranted,
    bool ArmedAttack,
    bool AttackPending,
    string OutcomeHash,
    int Bet = 1)
{
    public int RevealCount => Reveals.Count;
}

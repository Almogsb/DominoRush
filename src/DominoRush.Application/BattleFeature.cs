using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>The battle screen (continuation spec 2-4): charges, shields, the open session, the last result and the log.</summary>
public sealed record BattleView(
    IReadOnlyList<AttackChargeView> Charges,
    int MaxCharges,
    int Shields,
    int MaxShields,
    AttackSessionView? ActiveSession,
    AttackResult? LastResult,
    IReadOnlyList<AttackLogView> Log,
    TimingView Timing)
{
    /// <summary>Elo rating of the attack side game (Domino Rush 2.0).</summary>
    public int Rating { get; init; } = 1000;

    /// <summary>An Attack tile is armed and fires when the line run ends.</summary>
    public bool ArmedAttack { get; init; }
}

public sealed record AttackChargeView(string ChargeId, int Multiplier, DateTimeOffset EarnedAt);

/// <summary>An open attack: what the client needs to draw the timing game. The seed itself stays on the server.</summary>
/// <param name="Expired">The session timed out; submitting it (with or without a tap) resolves it as MISS.</param>
public sealed record AttackSessionView(
    string SessionId,
    int Multiplier,
    AttackTarget Target,
    int TargetShields,
    TimingPattern Pattern,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    bool Expired)
{
    /// <summary>The tower zone an attacker picked (line mode); null for a v14 attack.</summary>
    public string? ZoneId { get; init; }

    /// <summary><c>marker</c> for a v14 attack, <c>stoke</c> for a line attack (D11).</summary>
    public string TimingMode { get; init; } = AttackTimingModes.Marker;

    /// <summary>The Stoke bar length in line mode; null for a marker session.</summary>
    public int? StokeBarMs { get; init; }

    /// <summary>The Stoke target ms the server drew; the client shows it, never chooses it.</summary>
    public int? StokeTargetMs { get; init; }

    /// <summary>Widths of the Stoke zones in percent of the bar, best first.</summary>
    public int? StokePerfectPercent { get; init; }

    public int? StokeGreatPercent { get; init; }

    public int? StokeGoodPercent { get; init; }

    /// <summary>Base reward of the attacker's level for this session, before multipliers.</summary>
    public long BaseReward { get; init; }

    /// <summary>The token multiplier after the target's shields, in basis points (10000 = x1).</summary>
    public int EffectiveMultiplierBasisPoints { get; init; }

    /// <summary>The target's shield factor in basis points (10000 = no reduction).</summary>
    public int ShieldFactorBasisPoints { get; init; }

    /// <summary>The armed-run tower damage bonus in basis points (10000 = none).</summary>
    public int ArmedBonusBasisPoints { get; init; }

    /// <summary>The exact coins each timing zone would pay right now: PERFECT, GREAT, GOOD and MISS.</summary>
    public IReadOnlyList<AttackZoneRewardView> RewardPreview { get; init; } = [];
}

/// <summary>What one timing zone of an open attack would pay before the tap.</summary>
public sealed record AttackZoneRewardView(string Zone, int BonusBasisPoints, long Reward);

/// <param name="CanRevenge">A defender line within the revenge window that was not avenged yet.</param>
public sealed record AttackLogView(
    string SessionId,
    string Role,
    string OpponentKind,
    string OpponentName,
    DateTimeOffset At,
    string TimingZone,
    long Coins,
    int ShieldsConsumed,
    bool CanRevenge);

/// <summary>The zones of the timing bar, for drawing; MISS is everything outside them.</summary>
public sealed record TimingView(int DurationMs, IReadOnlyList<TimingZoneRule> Zones);

public static class BattleViews
{
    public static BattleView? Build(PlayerState state, GameConfig active, DateTimeOffset now)
    {
        if (active.Battle is not { } rules)
        {
            return null;
        }

        var battle = state.Battle;
        var session = battle.ActiveSession is { Status: AttackSessionStatus.Open } open
            ? BuildSession(open, active, rules, now)
            : null;
        return new BattleView(
            battle.Charges.Select(c => new AttackChargeView(c.ChargeId, c.Multiplier, c.EarnedAt)).ToList(),
            rules.MaxAttackCharges,
            battle.Shields,
            BattleMath.MaxShields(state, active),
            session,
            battle.LastResult,
            battle.Log.Reverse().Select(l => new AttackLogView(
                l.SessionId, l.Role, l.OpponentKind, l.OpponentName, l.At, l.TimingZone, l.Coins, l.ShieldsConsumed,
                BattleMath.CanRevenge(l, rules, now))).ToList(),
            new TimingView(rules.Timing.DurationMs, rules.Timing.Zones))
        {
            Rating = battle.Rating,
            ArmedAttack = state.Line?.ArmedAttack ?? false,
        };
    }

    /// <summary>
    /// The open session as the raid screen draws it: the same frozen inputs the judge uses (token multiplier, shield
    /// snapshot, base reward, armed bonus) plus what each timing zone would pay right now.
    /// </summary>
    private static AttackSessionView BuildSession(AttackSession open, GameConfig active, BattleRules rules, DateTimeOffset now)
    {
        int shieldFactor = BattleMath.ShieldFactor(open.TargetShieldSnapshot, rules.Shield);
        int effective = BattleMath.EffectiveMultiplier(open.Charge.Multiplier, shieldFactor);
        var zones = open.TimingMode == AttackTimingModes.Stoke
            ? new (string Zone, int Bonus)[]
            {
                (TimingZones.Perfect, 20_000),
                (TimingZones.Great, 15_000),
                (TimingZones.Good, 12_000),
                (TimingZones.Miss, BattleMath.OneX),
            }
            : rules.Timing.Zones
                .OrderByDescending(zone => zone.BonusBasisPoints)
                .Select(zone => (Zone: zone.Id, Bonus: zone.BonusBasisPoints))
                .Append((Zone: TimingZones.Miss, Bonus: BattleMath.OneX))
                .ToArray();
        return new AttackSessionView(open.SessionId, open.Charge.Multiplier, open.Target, open.TargetShieldSnapshot, open.Pattern, open.CreatedAt, open.ExpiresAt, now >= open.ExpiresAt)
        {
            ZoneId = open.ZoneId,
            TimingMode = open.TimingMode,
            StokeBarMs = open.TimingMode == AttackTimingModes.Stoke ? active.Stoke?.BarMilliseconds : null,
            StokeTargetMs = open.TimingMode == AttackTimingModes.Stoke && active.Stoke is { } stoke && open.StokeSeed is { } seed
                ? StokeMath.TargetMs(seed, stoke)
                : null,
            StokePerfectPercent = open.TimingMode == AttackTimingModes.Stoke ? active.Stoke?.PerfectPercent : null,
            StokeGreatPercent = open.TimingMode == AttackTimingModes.Stoke ? active.Stoke?.GreatPercent : null,
            StokeGoodPercent = open.TimingMode == AttackTimingModes.Stoke ? active.Stoke?.GoodPercent : null,
            BaseReward = open.BaseReward,
            EffectiveMultiplierBasisPoints = effective,
            ShieldFactorBasisPoints = shieldFactor,
            ArmedBonusBasisPoints = open.ArmedBonusBasisPoints,
            RewardPreview = zones
                .Select(zone => new AttackZoneRewardView(
                    zone.Zone,
                    zone.Bonus,
                    BattleMath.AttackReward(open.BaseReward, effective, zone.Bonus, rules.Attack.MaxRewardPerAttack)))
                .ToList(),
        };
    }
}

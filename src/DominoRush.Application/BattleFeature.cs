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
    TimingView Timing);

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
    bool Expired);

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
            ? new AttackSessionView(open.SessionId, open.Charge.Multiplier, open.Target, open.TargetShieldSnapshot, open.Pattern, open.CreatedAt, open.ExpiresAt, now >= open.ExpiresAt)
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
            new TimingView(rules.Timing.DurationMs, rules.Timing.Zones));
    }
}

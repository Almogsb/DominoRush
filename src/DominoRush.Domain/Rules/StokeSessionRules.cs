namespace DominoRush.Domain;

/// <summary>A server-owned Stoke tap: the seed and when the bar was shown. The client never chooses the seed.</summary>
public sealed record StokeSession(int Seed, DateTimeOffset StartedAt);

/// <summary>
/// The persisted Stoke wallet and run state (WP2.1). Sparks are the action currency, Heat the 0-5 payout ladder,
/// <see cref="BonusStones"/> the free placements won, and <see cref="MissSeal"/> records a missed bar.
/// </summary>
public sealed record StokeState(int Sparks, int Heat, long QualifyingTopples, int BonusStones, bool MissSeal)
{
    public StokeSession? Pending { get; init; }

    /// <summary>The Blueprint chosen for the current run; null until selected.</summary>
    public string? BlueprintChosen { get; init; }

    /// <summary>The last Blueprint completed by a TOPPLE, for the run record and the view.</summary>
    public string? BlueprintCompleted { get; init; }

    public static StokeState Initial(StokeRules rules) => new(rules.StartingSparks, 0, 0, 0, false);
}

public enum StokeStartStatus
{
    Ok,
    Locked,
    AlreadyOpen,
    Expired,
    NotEnoughSparks,
}

public sealed record StokeStart(StokeStartStatus Status, StokeState State, StokeSession? Session, int TargetMs);

public enum StokeResolveStatus
{
    Ok,
    NoSession,
    Expired,
}

public sealed record StokeResolve(StokeResolveStatus Status, StokeState State, StokeResult? Result);

/// <summary>
/// Pure state machine for a Stoke tap and the spark/heat wallet (WP2.1). It owns no clock: the caller passes the
/// server time, so a retry or a replay resolves identically and tests can drive expiry exactly.
/// </summary>
public static class StokeSessionRules
{
    public static StokeStart Start(StokeState state, StokeRules rules, int seed, DateTimeOffset now)
    {
        if (state.QualifyingTopples < rules.UnlockQualifyingTopples)
        {
            return new StokeStart(StokeStartStatus.Locked, state, null, 0);
        }

        if (state.Pending is not null)
        {
            double openMs = (now - state.Pending.StartedAt).TotalMilliseconds;
            if (openMs <= rules.SessionTimeoutMilliseconds)
            {
                return new StokeStart(StokeStartStatus.AlreadyOpen, state, state.Pending, StokeMath.TargetMs(state.Pending.Seed, rules));
            }

            return new StokeStart(StokeStartStatus.Expired, state with { Pending = null, MissSeal = true }, null, 0);
        }

        if (state.Sparks < rules.SparkCost)
        {
            return new StokeStart(StokeStartStatus.NotEnoughSparks, state, null, 0);
        }

        var session = new StokeSession(seed, now);
        var started = state with { Sparks = state.Sparks - rules.SparkCost, Pending = session };
        return new StokeStart(StokeStartStatus.Ok, started, session, StokeMath.TargetMs(seed, rules));
    }

    public static StokeResolve Resolve(StokeState state, StokeRules rules, int elapsedMs, DateTimeOffset now)
    {
        if (state.Pending is not { } pending)
        {
            return new StokeResolve(StokeResolveStatus.NoSession, state, null);
        }

        if ((now - pending.StartedAt).TotalMilliseconds > rules.SessionTimeoutMilliseconds)
        {
            var missed = StokeMath.Resolve(pending.Seed, rules.BarMilliseconds + 1, rules);
            return new StokeResolve(StokeResolveStatus.Expired, state with { Pending = null, MissSeal = true }, missed);
        }

        var result = StokeMath.Resolve(pending.Seed, elapsedMs, rules);
        var resolved = state with
        {
            Pending = null,
            Sparks = Math.Min(rules.MaxSparks, state.Sparks + result.SparkRefund),
            Heat = StokeMath.NextHeat(state.Heat, result.HeatDelta, rules),
            BonusStones = state.BonusStones + result.Stones,
            MissSeal = state.MissSeal || result.SealsRun,
        };
        return new StokeResolve(StokeResolveStatus.Ok, resolved, result);
    }

    public static StokeState AddQualifyingTopple(StokeState state, StokeRules rules)
    {
        long qualifying = state.QualifyingTopples + 1;
        int sparks = state.Sparks;
        if (qualifying % rules.SparkEarnEveryQualifyingTopples == 0)
        {
            sparks = Math.Min(rules.MaxSparks, sparks + 1);
        }

        return state with { QualifyingTopples = qualifying, Sparks = sparks };
    }

    public static bool TrySelect(BlueprintRules rules, IReadOnlyList<string> offerIds, string cardId, out BlueprintDefinition? card)
    {
        card = null;
        if (!offerIds.Contains(cardId, StringComparer.Ordinal))
        {
            return false;
        }

        card = rules.Cards.FirstOrDefault(definition => string.Equals(definition.Id, cardId, StringComparison.Ordinal));
        return card is not null;
    }
}

using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>The Stoke part of bootstrap and of the start/resolve answers (WP2.1); null when the config has no Stoke.</summary>
public static class StokeViews
{
    public static StokeView? Build(StokeState? state, StokeRules? rules, BlueprintRules? blueprints, string playerId, string sequenceId, DateTimeOffset now)
    {
        if (rules is null)
        {
            return null;
        }

        var stoke = state ?? StokeState.Initial(rules);
        StokePendingView? pending = stoke.Pending is { } session
            ? new StokePendingView(
                StokeMath.TargetMs(session.Seed, rules),
                session.StartedAt,
                session.StartedAt.AddMilliseconds(rules.SessionTimeoutMilliseconds),
                rules.BarMilliseconds)
            : null;
        var offers = blueprints is null
            ? []
            : BlueprintMath.OffersFor(playerId + ":" + sequenceId, blueprints, 0)
                .Select(card => new BlueprintOfferView(card.Id, card.Title, card.Trigger, card.Threshold, card.Weakness, card.CoinsBonusBasisPoints, card.Gems, card.Heat, card.Sparks, card.TowerDamage))
                .ToList();
        return new StokeView(stoke.Sparks, stoke.Heat, stoke.QualifyingTopples, stoke.BonusStones, stoke.MissSeal)
        {
            Pending = pending,
            UnlockQualifyingTopples = rules.UnlockQualifyingTopples,
            SparkCost = rules.SparkCost,
            MaxHeat = rules.MaxHeat,
            MaxSparks = rules.MaxSparks,
            BlueprintOffers = offers,
            BlueprintChosen = stoke.BlueprintChosen,
            BlueprintCompleted = stoke.BlueprintCompleted,
        };
    }
}

/// <summary>
/// Starts a Stoke tap: after the unlock, with a spark and no open tap, it spends the spark and draws the seed.
/// The seed is server-owned and stored on the session; the client only displays the target and sends when it tapped.
/// </summary>
public sealed class StartStoke(GameContext context)
{
    public Task<GameResult<StokeStartResponse>> ExecuteAsync(string playerId, StokeStartCommand command, CancellationToken cancellationToken)
    {
        const string operation = IdempotencyOperations.StokeStart;
        string fingerprint = MetaFingerprint.Of(operation, command.ExpectedRevision);
        return MetaMutation.ExecuteAsync(context, playerId, command.IdempotencyKey, command.ExpectedRevision, operation, fingerprint, Apply, cancellationToken);
    }

    private static GameResult<MetaChange<StokeStartResponse>> Apply(MetaInput input)
    {
        if (input.Active.Stoke is not { } rules)
        {
            return FeatureUnavailable("The Stoke bar");
        }

        var state = input.State;
        var stoke = state.Stoke ?? StokeState.Initial(rules);
        long seed = input.Random.Create("stoke", state.PlayerId + ":" + input.NextRevision).NextInt64(int.MaxValue);
        var start = StokeSessionRules.Start(stoke, rules, (int)seed, input.Now);
        var error = start.Status switch
        {
            StokeStartStatus.Ok => null,
            StokeStartStatus.Locked => GameErrors.Validation($"The Stoke bar unlocks after {rules.UnlockQualifyingTopples} qualifying TOPPLEs."),
            StokeStartStatus.AlreadyOpen => GameErrors.Validation("A Stoke tap is already open; resolve it first."),
            StokeStartStatus.NotEnoughSparks => GameErrors.Validation("Not enough Sparks."),
            _ => GameErrors.Validation("The Stoke tap could not start."),
        };
        if (error is not null)
        {
            return error;
        }

        var response = new StokeStartResponse(
            input.NextRevision,
            StokeViews.Build(start.State, rules, input.Active.Blueprints, state.PlayerId, state.ActiveSequence.SequenceId, input.Now)!);
        return GameResult<MetaChange<StokeStartResponse>>.Ok(new MetaChange<StokeStartResponse>(state with { Stoke = start.State }, response));
    }

    private static GameResult<MetaChange<StokeStartResponse>> FeatureUnavailable(string what) =>
        GameErrors.Validation($"{what} is not enabled by the active configuration.");
}

/// <summary>
/// Resolves the open Stoke tap with the client's elapsed milliseconds. The server judges the tap, applies heat,
/// refunds a perfect spark, adds free placements and seals on a miss or an expired tap.
/// </summary>
public sealed class ResolveStoke(GameContext context)
{
    public Task<GameResult<StokeResolveResponse>> ExecuteAsync(string playerId, StokeResolveCommand command, CancellationToken cancellationToken)
    {
        const string operation = IdempotencyOperations.StokeResolve;
        string fingerprint = MetaFingerprint.Of(operation, command.ExpectedRevision, command.ElapsedMs.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return MetaMutation.ExecuteAsync(context, playerId, command.IdempotencyKey, command.ExpectedRevision, operation, fingerprint, input => Apply(input, command.ElapsedMs), cancellationToken);
    }

    private static GameResult<MetaChange<StokeResolveResponse>> Apply(MetaInput input, int elapsedMs)
    {
        if (input.Active.Stoke is not { } rules)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "The Stoke bar is not enabled by the active configuration.");
        }

        if (elapsedMs < 0 || elapsedMs > rules.BarMilliseconds)
        {
            return GameErrors.Validation("elapsedMs must be inside the bar.");
        }

        var state = input.State;
        var stoke = state.Stoke ?? StokeState.Initial(rules);
        var resolved = StokeSessionRules.Resolve(stoke, rules, elapsedMs, input.Now);
        if (resolved.Status == StokeResolveStatus.NoSession)
        {
            return GameErrors.Validation("There is no open Stoke tap.");
        }

        var result = resolved.Result!;
        var response = new StokeResolveResponse(
            input.NextRevision,
            StokeViews.Build(resolved.State, rules, input.Active.Blueprints, state.PlayerId, state.ActiveSequence.SequenceId, input.Now)!,
            result.Zone.ToString(),
            result.Stones,
            result.HeatDelta,
            result.SparkRefund,
            result.SealsRun,
            resolved.Status == StokeResolveStatus.Expired);
        return GameResult<MetaChange<StokeResolveResponse>>.Ok(new MetaChange<StokeResolveResponse>(state with { Stoke = resolved.State }, response));
    }
}

/// <summary>
/// Selects one of the three run-start Blueprints (WP2.1). It is allowed only while the active sequence is empty, only
/// for an offered card, and the choice is cleared by the TOPPLE that ends the run.
/// </summary>
public sealed class SelectBlueprint(GameContext context)
{
    public Task<GameResult<BlueprintSelectResponse>> ExecuteAsync(string playerId, BlueprintSelectCommand command, CancellationToken cancellationToken)
    {
        const string operation = IdempotencyOperations.BlueprintSelect;
        string fingerprint = MetaFingerprint.Of(operation, command.ExpectedRevision, command.CardId);
        return MetaMutation.ExecuteAsync(context, playerId, command.IdempotencyKey, command.ExpectedRevision, operation, fingerprint, input => Apply(input, command.CardId), cancellationToken);
    }

    private static GameResult<MetaChange<BlueprintSelectResponse>> Apply(MetaInput input, string cardId)
    {
        if (input.Active.Stoke is not { } stokeRules || input.Active.Blueprints is not { } blueprints)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "Blueprints are not enabled by the active configuration.");
        }

        if (input.State.ActiveSequence.Stones.Count > 0)
        {
            return GameErrors.Validation("Choose a Blueprint before the first PLACE of the run.");
        }

        var offers = BlueprintMath.OffersFor(input.State.PlayerId + ":" + input.State.ActiveSequence.SequenceId, blueprints, 0);
        if (!offers.Any(card => string.Equals(card.Id, cardId, StringComparison.Ordinal)))
        {
            return GameErrors.Validation("That Blueprint is not one of the three offers for this run.");
        }

        var stoke = input.State.Stoke ?? StokeState.Initial(stokeRules);
        var response = new BlueprintSelectResponse(
            input.NextRevision,
            StokeViews.Build(stoke with { BlueprintChosen = cardId }, stokeRules, blueprints, input.State.PlayerId, input.State.ActiveSequence.SequenceId, input.Now)!);
        return GameResult<MetaChange<BlueprintSelectResponse>>.Ok(
            new MetaChange<BlueprintSelectResponse>(input.State with { Stoke = stoke with { BlueprintChosen = cardId } }, response));
    }
}

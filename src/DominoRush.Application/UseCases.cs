using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>Creates the single local player of the LocalPrototype host mode on first start.</summary>
public sealed class EnsureLocalPlayer(GameContext context)
{
    public async Task<string> ExecuteAsync(CancellationToken cancellationToken)
    {
        string? existing = await context.Repository.GetLocalPlayerIdAsync(cancellationToken);
        if (existing is not null && await context.Repository.LoadAsync(existing, cancellationToken) is not null)
        {
            return existing;
        }

        string playerId = context.Ids.NewId("player");
        var created = PlayerFactory.Create(playerId, context.Ids.NewId("seq"), context.Configs.Active, context.Clock.UtcNow);
        var state = PerfectTargets.Ensure(created, context.Configs.Active, context.Random);
        InvariantGuard.Ensure(state);

        await using (await context.Repository.LockPlayerAsync(playerId, cancellationToken))
        {
            await context.Repository.SaveAsync(new PlayerDocument(PlayerDocument.CurrentSchemaVersion, state, []), expectedRevision: null, cancellationToken);
        }

        await context.Repository.SetLocalPlayerIdAsync(playerId, cancellationToken);
        return playerId;
    }
}

/// <summary>Read-only: regeneration is computed for display and never persisted by a read.</summary>
public sealed class GetBootstrapState(GameContext context)
{
    public async Task<GameResult<BootstrapResponse>> ExecuteAsync(string playerId, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        var active = context.Configs.Active;
        var sequenceConfig = await SequenceConfigs.ForAsync(context, document.State.ActiveSequence, cancellationToken) ?? active;

        // A save from before Phase 4 has no Perfect target yet: show the one its next mutation will store (same random context).
        var shown = PerfectTargets.Ensure(document.State, active, context.Random);
        var now = context.Clock.UtcNow;

        // The meta tick (season rollover, notifications) is shown, not stored: the next meta intent commits it.
        var season = context.Seasons.Current(now);
        var meta = MetaViews.Build(MetaTick.Apply(shown, active, season, now), active, season, now);
        return GameResult<BootstrapResponse>.Ok(ViewMapper.ToBootstrap(shown, active, sequenceConfig, now, context.Options.DevTools) with { Meta = meta });
    }
}

public sealed class PlaceStone(GameContext context)
{
    public async Task<GameResult<PlaceResponse>> ExecuteAsync(string playerId, PlaceCommand command, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(command.IdempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (command.ExpectedRevision < PlayerFactory.InitialRevision)
        {
            return GameErrors.Validation("expectedRevision must be at least 1.");
        }

        return await CommitRetry.RunAsync(() => AttemptAsync(playerId, command, cancellationToken));
    }

    private async Task<GameResult<PlaceResponse>> AttemptAsync(string playerId, PlaceCommand command, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        // Idempotency is checked before the revision: a retry carries the old revision by design.
        string fingerprint = RequestFingerprint.ForPlace(command.ExpectedRevision);
        var previous = IdempotencyLog.Find(document, command.IdempotencyKey);
        if (previous is not null)
        {
            return previous is { Operation: IdempotencyOperations.Place, PlaceResponse: { } stored } && previous.RequestFingerprint == fingerprint
                ? GameResult<PlaceResponse>.Ok(stored)
                : GameErrors.IdempotencyConflict();
        }

        var state = document.State;
        if (state.Revision != command.ExpectedRevision)
        {
            return GameErrors.RevisionConflict(state.Revision);
        }

        var sequence = state.ActiveSequence;
        var config = await SequenceConfigs.ForAsync(context, sequence, cancellationToken);
        if (config is null)
        {
            return GameErrors.ConfigVersionUnavailable(sequence.ConfigVersion);
        }

        var now = context.Clock.UtcNow;
        var active = context.Configs.Active;
        var boosted = PerfectTargets.Ensure(state, active, context.Random);

        // A Stoke bonus placement is spent before a turn (WP2.1): the stone is drawn and persisted normally, only the
        // turn cost is waived for this one PLACE.
        bool freePlacement = active.Stoke is not null && boosted.Stoke is { BonusStones: > 0 };
        var placeConfig = freePlacement ? config with { Turns = config.Turns with { PlaceCost = 0 } } : config;
        var result = PlaceRules.Place(boosted, placeConfig, now, command.IdempotencyKey, context.Random);
        if (!result.IsSuccess)
        {
            // Rejections change nothing and store nothing.
            return result.Error;
        }

        var placed = result.Value.State;
        if (freePlacement && placed.Stoke is { } stoke)
        {
            placed = placed with { Stoke = stoke with { BonusStones = stoke.BonusStones - 1 } };
        }

        var newState = placed with { ActiveSequence = await SequenceConfigs.StampAsync(context, placed.ActiveSequence, config, cancellationToken) };
        var response = ViewMapper.ToPlaceResponse(newState, result.Value.Stone, config);
        var record = new IdempotencyRecord(command.IdempotencyKey, IdempotencyOperations.Place, fingerprint, newState.Revision, now, response, null);
        InvariantGuard.Ensure(newState);

        await context.Repository.SaveAsync(
            document with { State = newState, Idempotency = IdempotencyLog.Append(document.Idempotency, record, context.Options.IdempotencyRetention) },
            document.State.Revision,
            cancellationToken);
        return GameResult<PlaceResponse>.Ok(response);
    }
}

public sealed class ToppleSequence(GameContext context)
{
    public async Task<GameResult<ToppleResponse>> ExecuteAsync(string playerId, ToppleCommand command, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(command.IdempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (command.ExpectedRevision < PlayerFactory.InitialRevision)
        {
            return GameErrors.Validation("expectedRevision must be at least 1.");
        }

        if (!RequestValidation.IsValidEntityId(command.SequenceId))
        {
            return GameErrors.Validation("sequenceId has an invalid format.");
        }

        if (!AnimationModes.IsValid(command.AnimationMode))
        {
            return GameErrors.Validation("animationMode must be Normal, Fast or Skip.");
        }

        return await CommitRetry.RunAsync(() => AttemptAsync(playerId, command, cancellationToken));
    }

    private async Task<GameResult<ToppleResponse>> AttemptAsync(string playerId, ToppleCommand command, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        string fingerprint = RequestFingerprint.ForTopple(command.ExpectedRevision, command.SequenceId, command.AnimationMode);
        var previous = IdempotencyLog.Find(document, command.IdempotencyKey);
        if (previous is not null)
        {
            if (previous is not { Operation: IdempotencyOperations.Topple, RunId: { } committedRunId } || previous.RequestFingerprint != fingerprint)
            {
                return GameErrors.IdempotencyConflict();
            }

            var committed = await context.Repository.LoadRunAsync(playerId, committedRunId, cancellationToken)
                ?? throw new InvalidOperationException("A committed topple run file is missing.");
            return GameResult<ToppleResponse>.Ok(ViewMapper.ToToppleResponse(InvariantGuard.EnsureIntact(committed)));
        }

        var state = document.State;
        if (state.Revision != command.ExpectedRevision)
        {
            return GameErrors.RevisionConflict(state.Revision);
        }

        var sequence = state.ActiveSequence;
        if (!string.Equals(command.SequenceId, sequence.SequenceId, StringComparison.Ordinal))
        {
            return GameErrors.SequenceConflict(sequence.SequenceId);
        }

        if (sequence.Stones.Count == 0)
        {
            return GameErrors.SequenceEmpty();
        }

        var config = await SequenceConfigs.ForAsync(context, sequence, cancellationToken);
        if (config is null)
        {
            return GameErrors.ConfigVersionUnavailable(sequence.ConfigVersion);
        }

        // A sequence from before snapshots is frozen now, so its run records the config it was resolved with.
        sequence = await SequenceConfigs.StampAsync(context, sequence, config, cancellationToken);
        var now = context.Clock.UtcNow;
        string runId = context.Ids.NewId("run");
        string nextSequenceId = context.Ids.NewId("seq");

        // TOPPLE freezes the progression with the sequence (spec 2.1); the next Perfect target comes from the active config.
        var active = context.Configs.Active;
        state = PerfectTargets.Ensure(state, active, context.Random);
        var snapshot = new ToppleSnapshot(state.PlayerId, state.Revision, sequence) { Progress = ProgressSnapshot.Of(state, config), Battle = BattleSnapshot.Of(state, config), StokeHeat = state.Stoke?.Heat ?? 0, BlueprintId = state.Stoke?.BlueprintChosen };
        var outcome = ToppleResolver.Resolve(snapshot, config, runId, context.Random, active);
        var commit = ToppleCommit.Apply(state, outcome, nextSequenceId, now, command.AnimationMode, command.IdempotencyKey);

        // Quests and notifications learn from the committed run; they never change an audited balance.
        var season = context.Seasons.Current(now);
        var afterTopple = MetaEvents.AfterTopple(MetaTick.Apply(commit.State, active, season, now), commit.Run, active, season, now);
        if (active.Stoke is { } stokeRules && commit.Run.IsQualifying)
        {
            afterTopple = afterTopple with
            {
                Stoke = StokeSessionRules.AddQualifyingTopple(afterTopple.Stoke ?? StokeState.Initial(stokeRules), stokeRules),
            };
        }

        var record = new IdempotencyRecord(command.IdempotencyKey, IdempotencyOperations.Topple, fingerprint, afterTopple.Revision, now, null, runId);
        InvariantGuard.Ensure(afterTopple);
        InvariantGuard.Ensure(commit.Run);

        // The immutable run is written first; the atomic state replace below is the single commit point
        // that grants the ledger, consumes the sequence and records the idempotency key together.
        await context.Repository.SaveRunAsync(commit.Run, cancellationToken);
        await context.Repository.SaveAsync(
            document with { State = afterTopple, Idempotency = IdempotencyLog.Append(document.Idempotency, record, context.Options.IdempotencyRetention) },
            document.State.Revision,
            cancellationToken);
        return GameResult<ToppleResponse>.Ok(ViewMapper.ToToppleResponse(commit.Run));
    }
}

/// <summary>Serves a saved replay. No random stream is created and nothing is recomputed.</summary>
public sealed class GetToppleReplay(GameContext context)
{
    public async Task<GameResult<ToppleResponse>> ExecuteAsync(string playerId, string runId, CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidEntityId(runId))
        {
            return GameErrors.Validation("runId has an invalid format.");
        }

        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        // Only runs referenced by the committed state exist for clients; orphans are never served.
        var entry = document.State.ToppleHistory.FirstOrDefault(h => string.Equals(h.RunId, runId, StringComparison.Ordinal));
        if (entry is null)
        {
            return GameErrors.RunNotFound();
        }

        var run = await context.Repository.LoadRunAsync(playerId, runId, cancellationToken);
        if (run is null || !string.Equals(run.OutcomeHash, entry.OutcomeHash, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("A committed topple run is missing or does not match its history entry.");
        }

        return GameResult<ToppleResponse>.Ok(ViewMapper.ToToppleResponse(InvariantGuard.EnsureIntact(run)));
    }
}

public sealed class ValidateConfig(IConfigDocumentValidator validator)
{
    /// <summary>Validates a posted document, or every installed config file when no document is given.</summary>
    public IReadOnlyList<ConfigValidationReport> Execute(string? json) =>
        json is null ? validator.ValidateInstalled() : [validator.ValidateDocument(json, "request")];
}

/// <summary>
/// Spends Charge on one capacity upgrade (spec 2.2, 2.3) under the active config: idempotent, revision checked,
/// regeneration settled at the old capacity and the new room left empty.
/// </summary>
public sealed class UpgradeCapacity(GameContext context)
{
    public Task<GameResult<ProgressionResponse>> ExecuteAsync(string playerId, UpgradeCapacityCommand command, CancellationToken cancellationToken) =>
        ProgressionMutation.ExecuteAsync(
            context,
            playerId,
            command.IdempotencyKey,
            command.ExpectedRevision,
            IdempotencyOperations.CapacityUpgrade,
            RequestFingerprint.ForCapacityUpgrade(command.ExpectedRevision),
            (state, active, now) => CapacityUpgrades.Apply(state, active, now),
            cancellationToken);
}

/// <summary>PUT /legacy-loadout (spec 6.2, 10): changes the equipped items while the active sequence is empty.</summary>
public sealed class SetLegacyLoadout(GameContext context)
{
    public Task<GameResult<ProgressionResponse>> ExecuteAsync(string playerId, SetLegacyLoadoutCommand command, CancellationToken cancellationToken) =>
        ProgressionMutation.ExecuteAsync(
            context,
            playerId,
            command.IdempotencyKey,
            command.ExpectedRevision,
            IdempotencyOperations.LegacyLoadout,
            RequestFingerprint.ForLegacyLoadout(command.ExpectedRevision, command.Items),
            (state, active, _) => LegacyItems.SetLoadout(state, active, command.Items),
            cancellationToken);
}

/// <summary>The shared protocol of the progression intents: the same idempotency and revision order as PLACE.</summary>
internal static class ProgressionMutation
{
    public static async Task<GameResult<ProgressionResponse>> ExecuteAsync(
        GameContext context,
        string playerId,
        string idempotencyKey,
        long expectedRevision,
        string operation,
        string fingerprint,
        Func<PlayerState, GameConfig, DateTimeOffset, GameResult<PlayerState>> apply,
        CancellationToken cancellationToken)
    {
        if (!RequestValidation.IsValidIdempotencyKey(idempotencyKey))
        {
            return GameErrors.InvalidIdempotencyKey();
        }

        if (expectedRevision < PlayerFactory.InitialRevision)
        {
            return GameErrors.Validation("expectedRevision must be at least 1.");
        }

        return await CommitRetry.RunAsync(() => AttemptAsync(context, playerId, idempotencyKey, expectedRevision, operation, fingerprint, apply, cancellationToken));
    }

    private static async Task<GameResult<ProgressionResponse>> AttemptAsync(
        GameContext context,
        string playerId,
        string idempotencyKey,
        long expectedRevision,
        string operation,
        string fingerprint,
        Func<PlayerState, GameConfig, DateTimeOffset, GameResult<PlayerState>> apply,
        CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        // Idempotency first: a retry carries the old revision by design and gets the stored answer.
        var previous = IdempotencyLog.Find(document, idempotencyKey);
        if (previous is not null)
        {
            return previous.Operation == operation && previous.RequestFingerprint == fingerprint && previous.ProgressionResponse is { } stored
                ? GameResult<ProgressionResponse>.Ok(stored)
                : GameErrors.IdempotencyConflict();
        }

        if (document.State.Revision != expectedRevision)
        {
            return GameErrors.RevisionConflict(document.State.Revision);
        }

        var now = context.Clock.UtcNow;
        var active = context.Configs.Active;
        var result = apply(document.State, active, now);
        if (!result.IsSuccess)
        {
            // Rejections change nothing and store nothing.
            return result.Error;
        }

        var newState = PerfectTargets.Ensure(result.Value, active, context.Random);
        var response = ViewMapper.ToProgressionResponse(newState, active, now);
        var record = new IdempotencyRecord(idempotencyKey, operation, fingerprint, newState.Revision, now, null, null) { ProgressionResponse = response };
        InvariantGuard.Ensure(newState);
        await context.Repository.SaveAsync(
            document with { State = newState, Idempotency = IdempotencyLog.Append(document.Idempotency, record, context.Options.IdempotencyRetention) },
            document.State.Revision,
            cancellationToken);
        return GameResult<ProgressionResponse>.Ok(response);
    }
}

/// <summary>
/// Runs a mutation again from a fresh load when its save lost the compare-and-swap of
/// <see cref="IGameRepository.SaveAsync"/>, which only happens when several server instances share one store. Every
/// attempt repeats the idempotency and revision checks, so a retried intent gets its stored answer and a stale one the
/// usual 409. A run file written by a losing attempt is an orphan and is never served (ADR-0002).
/// </summary>
internal static class CommitRetry
{
    public const int MaxAttempts = 3;

    public static async Task<GameResult<T>> RunAsync<T>(Func<Task<GameResult<T>>> attempt)
    {
        for (int i = 1; ; i++)
        {
            try
            {
                return await attempt();
            }
            catch (PlayerConflictException conflict) when (i >= MaxAttempts)
            {
                return GameErrors.RevisionConflict(conflict.StoredRevision ?? conflict.ExpectedRevision ?? PlayerFactory.InitialRevision);
            }
            catch (PlayerConflictException)
            {
                // Another writer committed first: load again.
            }
        }
    }
}

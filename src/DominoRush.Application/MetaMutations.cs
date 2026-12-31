using System.Text.Json;
using System.Text.Json.Serialization;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>What a meta rule gets: the loaded state after the meta tick, the active config, the time and the season.</summary>
/// <param name="NextRevision">The revision the committed state will have; responses report it to the client.</param>
public sealed record MetaInput(
    PlayerState State,
    GameConfig Active,
    DateTimeOffset Now,
    SeasonDefinition? Season,
    string IdempotencyKey,
    long NextRevision,
    IRandomStreamFactory Random,
    IIdGenerator Ids);

/// <summary>A meta rule's result: the new state (the protocol sets its revision) and the answer for the client.</summary>
public sealed record MetaChange<TResponse>(PlayerState State, TResponse Response);

/// <summary>
/// The shared protocol of the continuation spec intents (attack, daily gift, Machine upgrade, Empire build, quest and
/// track claims, Gem packs): the same idempotency and revision order as PLACE, the meta tick applied first, and the state,
/// the stored answer and the idempotency record committed in one write. A rejection changes and stores nothing.
/// </summary>
public static class MetaMutation
{
    /// <summary>How answers are stored in <see cref="IdempotencyRecord.ResponseJson"/>; a retry gets them back unchanged.</summary>
    public static readonly JsonSerializerOptions StoredJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task<GameResult<TResponse>> ExecuteAsync<TResponse>(
        GameContext context,
        string playerId,
        string idempotencyKey,
        long expectedRevision,
        string operation,
        string fingerprint,
        Func<MetaInput, GameResult<MetaChange<TResponse>>> apply,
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

    /// <summary>The stored answer of <paramref name="idempotencyKey"/>, a conflict, or null when the key is new.</summary>
    public static GameResult<TResponse>? Replay<TResponse>(PlayerDocument document, string idempotencyKey, string operation, string fingerprint)
    {
        var previous = IdempotencyLog.Find(document, idempotencyKey);
        if (previous is null)
        {
            return null;
        }

        return previous.Operation == operation && previous.RequestFingerprint == fingerprint && previous.ResponseJson is { } json
            ? GameResult<TResponse>.Ok(JsonSerializer.Deserialize<TResponse>(json, StoredJson)!)
            : GameErrors.IdempotencyConflict();
    }

    /// <summary>The document to save: the new state, its revision set, and the answer stored under the key.</summary>
    public static PlayerDocument Commit<TResponse>(GameContext context, PlayerDocument document, PlayerState state, string idempotencyKey, string operation, string fingerprint, TResponse response, DateTimeOffset now)
    {
        var record = new IdempotencyRecord(idempotencyKey, operation, fingerprint, state.Revision, now, null, null)
        {
            ResponseJson = JsonSerializer.Serialize(response, StoredJson),
        };
        InvariantGuard.Ensure(state);
        return document with { State = state, Idempotency = IdempotencyLog.Append(document.Idempotency, record, context.Options.IdempotencyRetention) };
    }

    /// <summary>The state a meta intent starts from: loaded, then the meta tick (season rollover, notifications).</summary>
    public static PlayerState Ticked(GameContext context, PlayerState state, DateTimeOffset now) =>
        MetaTick.Apply(state, context.Configs.Active, context.Seasons.Current(now), now);

    private static async Task<GameResult<TResponse>> AttemptAsync<TResponse>(
        GameContext context,
        string playerId,
        string idempotencyKey,
        long expectedRevision,
        string operation,
        string fingerprint,
        Func<MetaInput, GameResult<MetaChange<TResponse>>> apply,
        CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        // Idempotency first: a retry carries the old revision by design and gets the stored answer.
        if (Replay<TResponse>(document, idempotencyKey, operation, fingerprint) is { } stored)
        {
            return stored;
        }

        if (document.State.Revision != expectedRevision)
        {
            return GameErrors.RevisionConflict(document.State.Revision);
        }

        var now = context.Clock.UtcNow;
        long nextRevision = document.State.Revision + 1;
        var input = new MetaInput(Ticked(context, document.State, now), context.Configs.Active, now, context.Seasons.Current(now), idempotencyKey, nextRevision, context.Random, context.Ids);
        var result = apply(input);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        var state = result.Value.State with { Revision = nextRevision };
        await context.Repository.SaveAsync(
            Commit(context, document, state, idempotencyKey, operation, fingerprint, result.Value.Response, now),
            document.State.Revision,
            cancellationToken);
        return GameResult<TResponse>.Ok(result.Value.Response);
    }
}

/// <summary>Read-only access for the meta screens: the tick is applied for display only and never persisted by a read.</summary>
public static class MetaRead
{
    public static async Task<GameResult<T>> ExecuteAsync<T>(GameContext context, string playerId, Func<MetaInput, T> read, CancellationToken cancellationToken)
    {
        await using var playerLock = await context.Repository.LockPlayerAsync(playerId, cancellationToken);
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        var now = context.Clock.UtcNow;
        var input = new MetaInput(MetaMutation.Ticked(context, document.State, now), context.Configs.Active, now, context.Seasons.Current(now), string.Empty, document.State.Revision, context.Random, context.Ids);
        return GameResult<T>.Ok(read(input));
    }
}

/// <summary>Request fingerprints of the meta intents: the operation and every payload value, in order.</summary>
public static class MetaFingerprint
{
    public static string Of(string operation, long expectedRevision, params string[] payload) =>
        RequestFingerprint.ForMeta(operation, expectedRevision, payload);
}

/// <summary>The continuation spec part of bootstrap: one view per feature, null when the active config switches it off.</summary>
public sealed record MetaView(
    EconomyView Economy,
    BattleView? Battle,
    DailyView? Daily,
    NotificationsView? Notifications,
    MachineView? Machine,
    EmpireView? Empire,
    SeasonView? Season,
    SideGamesView? SideGames,
    StokeView? Stoke,
    PrivacyView? Privacy);

public static class MetaViews
{
    public static MetaView Build(PlayerState state, GameConfig active, SeasonDefinition? season, DateTimeOffset now) =>
        new(
            EconomyViews.Build(state, active),
            BattleViews.Build(state, active, now),
            DailyViews.Build(state, active, now),
            NotificationViews.Build(state, active, now),
            MachineViews.Build(state, active),
            EmpireViews.Build(state, active),
            SeasonViews.Build(state, active, season, now),
            SideGameFeature.BuildView(state, active, now),
            StokeViews.Build(state.Stoke, active.Stoke, active.Blueprints, state.PlayerId, state.ActiveSequence.SequenceId, now),
            ConsentViews.Build(state.Consent));
}

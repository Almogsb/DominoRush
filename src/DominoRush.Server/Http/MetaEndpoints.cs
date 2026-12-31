using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>An intent request after the shared checks: the requesting player, its key, revision and strict JSON body.</summary>
public sealed record IntentRequest(string PlayerId, string IdempotencyKey, long ExpectedRevision, JsonElement Body, CancellationToken Cancellation)
{
    public bool TryString(string name, out string value) => StrictJson.TryGetString(Body, name, out value);

    public bool TryInt64(string name, out long value) => StrictJson.TryGetInt64(Body, name, out value);

    public bool TryBool(string name, out bool value) => StrictJson.TryGetBool(Body, name, out value);
}

/// <summary>
/// Shared mapping of the continuation spec endpoints. Every intent: the requesting player (never a player id from the
/// request), the Idempotency-Key header, a strict JSON body with only the allowed fields and an integer expectedRevision.
/// Every read: the requesting player only. Answers and errors use the same structured envelope as the core API.
/// </summary>
public static class MetaEndpoints
{
    public const int MaxIntentBytes = 1024;

    public static RouteHandlerBuilder MapIntent<T>(
        RouteGroupBuilder api,
        string path,
        PlayerResolver players,
        IReadOnlyCollection<string> fields,
        Func<IntentRequest, Task<GameResult<T>>> handler)
    {
        var allowed = new HashSet<string>(fields, StringComparer.Ordinal) { "expectedRevision" };
        return api.MapPost(path, async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var values = http.Request.Headers[GameEndpoints.IdempotencyHeader];
            string key = values.Count == 1 ? values[0] ?? string.Empty : string.Empty;
            if (!RequestValidation.IsValidIdempotencyKey(key))
            {
                return ApiResults.Error(GameErrors.InvalidIdempotencyKey(), http);
            }

            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, allowed, MaxIntentBytes, http.RequestAborted);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision is required and must be an integer."), http);
            }

            return ApiResults.From(await handler(new IntentRequest(player.PlayerId, key, expectedRevision, body, http.RequestAborted)), http);
        });
    }

    public static RouteHandlerBuilder MapRead<T>(
        RouteGroupBuilder api,
        string path,
        PlayerResolver players,
        Func<string, CancellationToken, Task<GameResult<T>>> handler) =>
        api.MapGet(path, async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            return player.Denied ?? ApiResults.From(await handler(player.PlayerId, http.RequestAborted), http);
        });

    /// <summary>Maps every feature's endpoints; each feature owns its own Map method.</summary>
    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        EconomyEndpoints.Map(api, host, players);
        BattleEndpoints.Map(api, host, players);
        DailyEndpoints.Map(api, host, players);
        MachineEmpireEndpoints.Map(api, host, players);
        SeasonEndpoints.Map(api, host, players);
        SideGameEndpoints.Map(api, host, players);
        LineEndpoints.Map(api, host, players);
        BuildEndpoints.Map(api, host, players);
        PrivacyEndpoints.Map(api, host, players);
    }
}

/// <summary>Gem packs (continuation spec 5).</summary>
public static class EconomyEndpoints
{
    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        MetaEndpoints.MapIntent(api, "/economy/gem-pack", players, ["packId"], request =>
            request.TryString("packId", out string packId)
                ? host.Economy.BuyGemPackAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, packId, request.Cancellation)
                : Task.FromResult<GameResult<GemPackResponse>>(GameErrors.Validation("packId (string) is required.")));
    }
}

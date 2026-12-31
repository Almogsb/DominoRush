using System.Text;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

public static class GameEndpoints
{
    public const string IdempotencyHeader = "Idempotency-Key";
    private const int MaxIntentBytes = 1024;
    private const int MaxConfigBytes = 256 * 1024;

    private static readonly HashSet<string> PlaceFields = new(StringComparer.Ordinal) { "expectedRevision" };
    private static readonly HashSet<string> ToppleFields = new(StringComparer.Ordinal) { "expectedRevision", "sequenceId", "animationMode" };
    private static readonly HashSet<string> UpgradeFields = new(StringComparer.Ordinal) { "expectedRevision" };
    private static readonly HashSet<string> LoadoutFields = new(StringComparer.Ordinal) { "expectedRevision", "items" };
    private static readonly HashSet<string> StokeStartFields = new(StringComparer.Ordinal) { "expectedRevision" };
    private static readonly HashSet<string> StokeResolveFields = new(StringComparer.Ordinal) { "expectedRevision", "elapsedMs" };
    private static readonly HashSet<string> BlueprintFields = new(StringComparer.Ordinal) { "expectedRevision", "cardId" };

    /// <summary>More items than any config may have slots is a malformed request, not a game rule.</summary>
    private const int MaxLoadoutItems = 16;

    public static void Map(WebApplication app, LocalGameHost host, PlayerResolver players, bool enableDevAdmin)
    {
        var api = app.MapGroup("/api/v1");

        // Every endpoint resolves its player from the request's identity (ADR-0013): the single local player, or the player
        // of the dev user or bearer token. A player id is never read from the request. Bootstrap creates the player on
        // first use. Explicit Task<IResult> return types keep these lambdas off the RequestDelegate overload, which would
        // silently discard the returned result.
        api.MapGet("/bootstrap", async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: true);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var result = await host.GetBootstrapState.ExecuteAsync(player.PlayerId, http.RequestAborted);
            return result.IsSuccess && player.Session is { } session
                ? Results.Json(result.Value with { Session = session }, ApiJson.Options)
                : ApiResults.From(result, http);
        });

        api.MapPost("/place", async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var keyError = ReadIdempotencyKey(http, out string key);
            if (keyError is not null)
            {
                return ApiResults.Error(keyError, http);
            }

            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, PlaceFields, MaxIntentBytes, http.RequestAborted);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision is required and must be an integer."), http);
            }

            return ApiResults.From(await host.PlaceStone.ExecuteAsync(player.PlayerId, new PlaceCommand(key, expectedRevision), http.RequestAborted), http);
        });

        api.MapPost("/topple", async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var keyError = ReadIdempotencyKey(http, out string key);
            if (keyError is not null)
            {
                return ApiResults.Error(keyError, http);
            }

            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, ToppleFields, MaxIntentBytes, http.RequestAborted);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision)
                || !StrictJson.TryGetString(body, "sequenceId", out string sequenceId)
                || !StrictJson.TryGetString(body, "animationMode", out string animationMode))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision (integer), sequenceId (string) and animationMode (string) are required."), http);
            }

            var command = new ToppleCommand(key, expectedRevision, sequenceId, animationMode);
            return ApiResults.From(await host.ToppleSequence.ExecuteAsync(player.PlayerId, command, http.RequestAborted), http);
        });

        // Only runs in the requesting player's own committed history are served; any other run id is 404.
        api.MapGet("/topples/{runId}", async Task<IResult> (string runId, HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            return player.Denied ?? ApiResults.From(await host.GetToppleReplay.ExecuteAsync(player.PlayerId, runId, http.RequestAborted), http);
        });

        // Domino Rush 2.0: a committed line knock, served from the player's own history.
        api.MapGet("/line/knocks/{knockId}", async Task<IResult> (string knockId, HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            return player.Denied ?? ApiResults.From(await host.Line.ReplayAsync(player.PlayerId, knockId, http.RequestAborted), http);
        });

        // Phase 4: spend Charge on turn capacity (idempotent, revision checked).
        api.MapPost("/upgrades/capacity", async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var keyError = ReadIdempotencyKey(http, out string key);
            if (keyError is not null)
            {
                return ApiResults.Error(keyError, http);
            }

            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, UpgradeFields, MaxIntentBytes, http.RequestAborted);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision is required and must be an integer."), http);
            }

            return ApiResults.From(await host.UpgradeCapacity.ExecuteAsync(player.PlayerId, new UpgradeCapacityCommand(key, expectedRevision), http.RequestAborted), http);
        });

        // Phase 4 (spec 10): the Legacy loadout, only while the active sequence is empty.
        api.MapPut("/legacy-loadout", async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var keyError = ReadIdempotencyKey(http, out string key);
            if (keyError is not null)
            {
                return ApiResults.Error(keyError, http);
            }

            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, LoadoutFields, MaxIntentBytes, http.RequestAborted);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision)
                || !StrictJson.TryGetStringArray(body, "items", MaxLoadoutItems, out var items))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision (integer) and items (array of item ids) are required."), http);
            }

            var command = new SetLegacyLoadoutCommand(key, expectedRevision, items);
            return ApiResults.From(await host.SetLegacyLoadout.ExecuteAsync(player.PlayerId, command, http.RequestAborted), http);
        });

        // Domino Rush 2.0 (WP2.1): the Stoke tap spends a spark, and the server judges the elapsed tap.
        api.MapPost("/run/stoke/start", async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var keyError = ReadIdempotencyKey(http, out string key);
            if (keyError is not null)
            {
                return ApiResults.Error(keyError, http);
            }

            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, StokeStartFields, MaxIntentBytes, http.RequestAborted);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision is required and must be an integer."), http);
            }

            return ApiResults.From(await host.StartStoke.ExecuteAsync(player.PlayerId, new StokeStartCommand(key, expectedRevision), http.RequestAborted), http);
        });

        api.MapPost("/run/stoke/resolve", async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var keyError = ReadIdempotencyKey(http, out string key);
            if (keyError is not null)
            {
                return ApiResults.Error(keyError, http);
            }

            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, StokeResolveFields, MaxIntentBytes, http.RequestAborted);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision)
                || !StrictJson.TryGetInt64(body, "elapsedMs", out long elapsedMs))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision and elapsedMs are required integers."), http);
            }

            if (elapsedMs < 0 || elapsedMs > 60_000)
            {
                return ApiResults.Error(GameErrors.Validation("elapsedMs must be between 0 and 60000."), http);
            }

            return ApiResults.From(await host.ResolveStoke.ExecuteAsync(player.PlayerId, new StokeResolveCommand(key, expectedRevision, (int)elapsedMs), http.RequestAborted), http);
        });

        api.MapPost("/run/blueprint/select", async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var keyError = ReadIdempotencyKey(http, out string key);
            if (keyError is not null)
            {
                return ApiResults.Error(keyError, http);
            }

            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, BlueprintFields, MaxIntentBytes, http.RequestAborted);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision)
                || !StrictJson.TryGetString(body, "cardId", out string cardId)
                || !RequestValidation.IsValidEntityId(cardId))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision (integer) and cardId (identifier) are required."), http);
            }

            return ApiResults.From(await host.SelectBlueprint.ExecuteAsync(player.PlayerId, new BlueprintSelectCommand(key, expectedRevision, cardId), http.RequestAborted), http);
        });

        // Continuation spec features (economy, battle, daily gift, notifications, Machine, Empire, seasons).
        MetaEndpoints.Map(api, host, players);

        if (enableDevAdmin)
        {
            api.MapPost("/admin/config/validate", async Task<IResult> (HttpContext http) =>
            {
                if (players.RequireIdentity(http) is { } denied)
                {
                    return denied;
                }

                string? json = null;
                if (http.Request.ContentLength > 0 || (http.Request.ContentLength is null && http.Request.Headers.TransferEncoding.Count > 0))
                {
                    var (bytes, error) = await StrictJson.ReadBodyAsync(http.Request, MaxConfigBytes, http.RequestAborted);
                    if (error is not null || bytes is null)
                    {
                        return ApiResults.Error(error ?? GameErrors.Validation("The request body is missing."), http);
                    }

                    json = Encoding.UTF8.GetString(bytes);
                }

                var reports = host.ValidateConfig.Execute(json);
                return Results.Json(new ConfigValidationResponse(reports.All(r => r.IsValid), reports), ApiJson.Options);
            });

            // Read-only check of the requesting player's audit ledger (spec 11.3); never repairs anything.
            api.MapGet("/admin/audit/verify", async Task<IResult> (HttpContext http) =>
            {
                var player = await players.ResolveAsync(http, create: false);
                return player.Denied ?? Results.Json(await host.AuditVerifier.VerifyAsync(player.PlayerId, http.RequestAborted), ApiJson.Options);
            });
        }

        // A known path with another method is 405 with an Allow header; anything else under /api is 404.
        api.MapFallback(IResult (HttpContext http) =>
            ApiMethods.AllowedFor(http) is { Count: > 0 } allowed
                ? ApiResults.MethodNotAllowed(http, allowed)
                : ApiResults.Error(new GameError(GameErrorCode.NotFound, "Unknown API endpoint."), http));
    }

    private static GameError? ReadIdempotencyKey(HttpContext http, out string key)
    {
        var values = http.Request.Headers[IdempotencyHeader];
        key = values.Count == 1 ? values[0] ?? string.Empty : string.Empty;
        return RequestValidation.IsValidIdempotencyKey(key) ? null : GameErrors.InvalidIdempotencyKey();
    }
}

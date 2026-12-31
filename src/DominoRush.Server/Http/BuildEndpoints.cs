using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>
/// The build/topple endpoints (ADR-0043): the world map and level schema, the server-owned build session, the one
/// idempotent commit and a hash-verified replay. The client sends intents only; the server owns the seed and outcome.
/// </summary>
public static class BuildEndpoints
{
    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        MetaEndpoints.MapRead(api, "/build/world", players, host.Build.WorldAsync);
        MetaEndpoints.MapRead(api, "/build/league", players, host.Build.LeagueAsync);

        api.MapGet("/build/levels/{levelId}", async Task<IResult> (string levelId, HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            if (!RequestValidation.IsValidEntityId(levelId))
            {
                return ApiResults.Error(GameErrors.Validation("levelId has an invalid format."), http);
            }

            var level = host.BuildLevels.Find(levelId);
            return level is null
                ? ApiResults.Error(new GameError(GameErrorCode.NotFound, "Build level not found."), http)
                : ApiResults.From(GameResult<BuildLevel>.Ok(level), http);
        });

        api.MapGet("/build/leaderboard/{levelId}", async Task<IResult> (string levelId, HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            return player.Denied ?? ApiResults.From(await host.Build.LeaderboardAsync(player.PlayerId, levelId, http.RequestAborted), http);
        });

        api.MapGet("/build/session/{levelId}", async Task<IResult> (string levelId, HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            return player.Denied ?? ApiResults.From(await host.Build.SessionAsync(player.PlayerId, levelId, http.RequestAborted), http);
        });

        MetaEndpoints.MapIntent(api, "/build/place", players, ["levelId", "slot", "stoneId", "orientation", "remove"], request =>
        {
            if (!request.TryString("levelId", out string levelId) || !request.TryInt64("slot", out long slot))
            {
                return Task.FromResult<GameResult<BuildSessionView>>(
                    GameErrors.Validation("levelId (string) and slot (integer) are required."));
            }

            if (slot is < 0 or > int.MaxValue)
            {
                return Task.FromResult<GameResult<BuildSessionView>>(GameErrors.Validation("slot must be a 32-bit non-negative integer."));
            }

            bool remove = request.TryBool("remove", out bool flagged) && flagged;
            request.TryString("stoneId", out string stoneId);
            request.TryString("orientation", out string orientation);
            var command = new BuildPlaceCommand(
                request.IdempotencyKey,
                request.ExpectedRevision,
                levelId,
                checked((int)slot),
                stoneId,
                string.IsNullOrEmpty(orientation) ? BuildPlacement.Forward : orientation,
                remove);
            return host.Build.PlaceAsync(request.PlayerId, command, request.Cancellation);
        });

        MetaEndpoints.MapIntent(api, "/build/topple", players, ["levelId"], request =>
            request.TryString("levelId", out string levelId)
                ? host.Build.ToppleAsync(request.PlayerId, new BuildToppleCommand(request.IdempotencyKey, request.ExpectedRevision, levelId), request.Cancellation)
                : Task.FromResult<GameResult<BuildToppleResponse>>(GameErrors.Validation("levelId (string) is required.")));

        MetaEndpoints.MapIntent(api, "/build/daily/claim", players, [], request =>
            host.Build.DailyClaimAsync(request.PlayerId, request.IdempotencyKey, request.Cancellation));

        MetaEndpoints.MapIntent(api, "/build/shop/buy", players, ["itemId"], request =>
            request.TryString("itemId", out string itemId)
                ? host.Build.ShopBuyAsync(request.PlayerId, new BuildShopBuyCommand(request.IdempotencyKey, request.ExpectedRevision, itemId), request.Cancellation)
                : Task.FromResult<GameResult<BuildShopBuyResponse>>(GameErrors.Validation("itemId (string) is required.")));

        MetaEndpoints.MapIntent(api, "/build/goals/claim", players, ["goalId"], request =>
            request.TryString("goalId", out string goalId)
                ? host.Build.WeeklyClaimAsync(request.PlayerId, new BuildWeeklyClaimCommand(request.IdempotencyKey, request.ExpectedRevision, goalId), request.Cancellation)
                : Task.FromResult<GameResult<BuildWeeklyClaimResponse>>(GameErrors.Validation("goalId (string) is required.")));

        MetaEndpoints.MapIntent(api, "/build/pass/claim", players, ["tier"], request =>
        {
            if (!request.TryInt64("tier", out long tier) || tier < 1 || tier > int.MaxValue)
            {
                return Task.FromResult<GameResult<BuildPassClaimResponse>>(GameErrors.Validation("tier must be a positive 32-bit integer."));
            }

            return host.Build.PassClaimAsync(request.PlayerId, new BuildPassClaimCommand(request.IdempotencyKey, request.ExpectedRevision, checked((int)tier)), request.Cancellation);
        });

        MetaEndpoints.MapIntent(api, "/build/ads/claim", players, ["optIn"], request =>
        {
            request.TryBool("optIn", out bool optIn);
            return host.Build.AdClaimAsync(request.PlayerId, new BuildAdClaimCommand(request.IdempotencyKey, request.ExpectedRevision, optIn), request.Cancellation);
        });

        api.MapGet("/build/replay/{runId}", async Task<IResult> (string runId, HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            return player.Denied ?? ApiResults.From(await host.Build.ReplayAsync(player.PlayerId, runId, http.RequestAborted), http);
        });
    }
}

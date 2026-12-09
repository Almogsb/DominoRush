using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>
/// The season endpoints (continuation spec 7, 11): GET /season/current and the four claims. Every claim is an idempotent,
/// revision-checked intent of the requesting player; the server decides what it pays.
/// </summary>
public static class SeasonEndpoints
{
    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        // Practice rivals only where nobody else can play: the single-player local mode.
        MetaEndpoints.MapRead(api, "/season/current", players, (playerId, cancellation) =>
            host.Seasons.CurrentAsync(playerId, players.Mode == AuthMode.Local, cancellation));

        MetaEndpoints.MapIntent(api, "/season/quest/claim", players, ["questId"], request =>
            request.TryString("questId", out string questId)
                ? host.Seasons.ClaimQuestAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, questId, request.Cancellation)
                : Task.FromResult<GameResult<SeasonClaimResponse>>(GameErrors.Validation("questId (string) is required.")));

        MetaEndpoints.MapIntent(api, "/season/track/claim", players, ["tier"], request =>
            request.TryInt64("tier", out long tier)
                ? host.Seasons.ClaimTierAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, tier, request.Cancellation)
                : Task.FromResult<GameResult<SeasonClaimResponse>>(GameErrors.Validation("tier (integer) is required.")));

        MetaEndpoints.MapIntent(api, "/season/collection/claim", players, [], request =>
            host.Seasons.ClaimCollectionAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, request.Cancellation));

        MetaEndpoints.MapIntent(api, "/season/complete/claim", players, [], request =>
            host.Seasons.ClaimCompletionAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, request.Cancellation));
    }
}

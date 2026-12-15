using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>Temporary side games (ADR-0038): the active event view, turn exchange and merge actions.</summary>
public static class SideGameEndpoints
{
    public const int MaxEventIdLength = 64;

    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        MetaEndpoints.MapRead(api, "/side-games", players, host.SideGames.GetAsync);

        MetaEndpoints.MapIntent(api, "/side-games/exchange", players, ["eventId", "dominoTurns"], request =>
        {
            if (!request.TryString("eventId", out string eventId) || eventId.Length is 0 or > MaxEventIdLength)
            {
                return Task.FromResult<GameResult<SideGameActionResponse>>(GameErrors.Validation("eventId is required."));
            }

            return request.TryInt64("dominoTurns", out long turns) && turns is > 0 and <= SideGameFeature.MaxExchange
                ? host.SideGames.ExchangeAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, eventId, (int)turns, request.Cancellation)
                : Task.FromResult<GameResult<SideGameActionResponse>>(GameErrors.Validation($"dominoTurns must be between 1 and {SideGameFeature.MaxExchange}."));
        });

        MetaEndpoints.MapIntent(api, "/side-games/spawn", players, ["eventId"], request =>
        {
            if (!request.TryString("eventId", out string eventId) || eventId.Length is 0 or > MaxEventIdLength)
            {
                return Task.FromResult<GameResult<SideGameActionResponse>>(GameErrors.Validation("eventId is required."));
            }

            return host.SideGames.SpawnAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, eventId, request.Cancellation);
        });

        MetaEndpoints.MapIntent(api, "/side-games/merge", players, ["eventId", "fromCell", "toCell"], request =>
        {
            if (!request.TryString("eventId", out string eventId) || eventId.Length is 0 or > MaxEventIdLength)
            {
                return Task.FromResult<GameResult<SideGameActionResponse>>(GameErrors.Validation("eventId is required."));
            }

            if (!request.TryInt64("fromCell", out long fromCell) || !request.TryInt64("toCell", out long toCell))
            {
                return Task.FromResult<GameResult<SideGameActionResponse>>(GameErrors.Validation("fromCell and toCell are required."));
            }

            if (fromCell is < 0 or > 100 || toCell is < 0 or > 100)
            {
                return Task.FromResult<GameResult<SideGameActionResponse>>(GameErrors.Validation("fromCell and toCell must be board cells."));
            }

            return host.SideGames.MergeAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, eventId, (int)fromCell, (int)toCell, request.Cancellation);
        });
    }
}

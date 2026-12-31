using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>
/// Domino Rush 2.0 endpoints: the endless line (one STRIKE per turn), its replay and the owner's tower. The client sends
/// only an intent; the server draws, reveals and judges.
/// </summary>
public static class LineEndpoints
{
    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        MetaEndpoints.MapIntent(api, "/line/knock", players, ["bet"], request =>
        {
            int bet = 1;
            if (request.Body.TryGetProperty("bet", out _))
            {
                if (!request.TryInt64("bet", out long value) || value < 1 || value > int.MaxValue)
                {
                    return Task.FromResult<GameResult<LineKnockResponse>>(GameErrors.Validation("bet must be a positive integer."));
                }

                bet = (int)value;
            }

            return host.Line.KnockAsync(request.PlayerId, new LineKnockCommand(request.IdempotencyKey, request.ExpectedRevision, bet), request.Cancellation);
        });

        MetaEndpoints.MapRead(api, "/line", players, host.Line.StateAsync);

        MetaEndpoints.MapRead(api, "/tower", players, host.Tower.ReadAsync);

        MetaEndpoints.MapIntent(api, "/tower/upgrade", players, ["zoneId"], request =>
            request.TryString("zoneId", out string zoneId)
                ? host.Tower.UpgradeAsync(request.PlayerId, new TowerCommand(request.IdempotencyKey, request.ExpectedRevision, zoneId), request.Cancellation)
                : Task.FromResult<GameResult<TowerResponse>>(GameErrors.Validation("zoneId (string) is required.")));

        MetaEndpoints.MapIntent(api, "/tower/repair", players, ["zoneId"], request =>
            request.TryString("zoneId", out string zoneId)
                ? host.Tower.RepairAsync(request.PlayerId, new TowerCommand(request.IdempotencyKey, request.ExpectedRevision, zoneId), request.Cancellation)
                : Task.FromResult<GameResult<TowerResponse>>(GameErrors.Validation("zoneId (string) is required.")));

        MetaEndpoints.MapIntent(api, "/tower/collect", players, [], request =>
            host.Tower.CollectAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, request.Cancellation));
    }
}

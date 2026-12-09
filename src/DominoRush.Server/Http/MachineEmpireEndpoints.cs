using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>Domino Machine upgrades and Empire builds (continuation spec 8, 11): intents and the two screen reads.</summary>
public static class MachineEmpireEndpoints
{
    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        MetaEndpoints.MapIntent(api, "/machine/upgrade", players, ["trackId"], request =>
            request.TryString("trackId", out string trackId)
                ? host.MachineEmpire.UpgradeAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, trackId, request.Cancellation)
                : Task.FromResult<GameResult<MachineUpgradeResponse>>(GameErrors.Validation("trackId (string) is required.")));

        MetaEndpoints.MapIntent(api, "/empire/build", players, ["buildingId"], request =>
            request.TryString("buildingId", out string buildingId)
                ? host.MachineEmpire.BuildAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, buildingId, request.Cancellation)
                : Task.FromResult<GameResult<EmpireBuildResponse>>(GameErrors.Validation("buildingId (string) is required.")));

        MetaEndpoints.MapRead(api, "/machine", players, host.MachineEmpire.MachineAsync);
        MetaEndpoints.MapRead(api, "/empire", players, host.MachineEmpire.EmpireAsync);
    }
}

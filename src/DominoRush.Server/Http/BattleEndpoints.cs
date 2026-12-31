using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>Attack start, submit and log (continuation spec 3, 4, 11). The client sends intents and a tap time only.</summary>
public static class BattleEndpoints
{
    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        MetaEndpoints.MapIntent(api, "/attack/start", players, ["revengeOf", "zoneId", "targetId"], request =>
        {
            string? revengeOf = null;
            if (request.Body.TryGetProperty("revengeOf", out _))
            {
                if (!request.TryString("revengeOf", out string value))
                {
                    return Task.FromResult<GameResult<AttackStartResponse>>(GameErrors.Validation("revengeOf must be a string."));
                }

                revengeOf = value;
            }

            string? zoneId = null;
            if (request.Body.TryGetProperty("zoneId", out _))
            {
                if (!request.TryString("zoneId", out string value))
                {
                    return Task.FromResult<GameResult<AttackStartResponse>>(GameErrors.Validation("zoneId must be a string."));
                }

                zoneId = value;
            }

            string? targetId = null;
            if (request.Body.TryGetProperty("targetId", out _))
            {
                if (!request.TryString("targetId", out string value))
                {
                    return Task.FromResult<GameResult<AttackStartResponse>>(GameErrors.Validation("targetId must be a string."));
                }

                targetId = value;
            }

            return host.Battle.StartAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, revengeOf, zoneId, targetId, request.Cancellation);
        });

        MetaEndpoints.MapIntent(api, "/attack/submit", players, ["sessionId", "tapMs"], request =>
        {
            if (!request.TryString("sessionId", out string sessionId))
            {
                return Task.FromResult<GameResult<AttackSubmitResponse>>(GameErrors.Validation("sessionId (string) is required."));
            }

            // No tapMs (or null) means the player did not tap: the attack resolves as MISS.
            long? tapMs = null;
            if (request.Body.TryGetProperty("tapMs", out var tap) && tap.ValueKind != JsonValueKind.Null)
            {
                if (!request.TryInt64("tapMs", out long value))
                {
                    return Task.FromResult<GameResult<AttackSubmitResponse>>(GameErrors.Validation("tapMs must be an integer number of milliseconds."));
                }

                tapMs = value;
            }

            return host.Battle.SubmitAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, sessionId, tapMs, request.Cancellation);
        });

        MetaEndpoints.MapRead(api, "/attack/log", players, host.Battle.LogAsync);

        MetaEndpoints.MapRead(api, "/attack/rivals", players, host.Battle.RivalsAsync);
    }
}

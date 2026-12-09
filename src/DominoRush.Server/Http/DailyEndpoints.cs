using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>The daily gift and the in-app notifications (continuation spec 6, 10, 11).</summary>
public static class DailyEndpoints
{
    public const int MaxNotificationIdLength = 64;

    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        MetaEndpoints.MapIntent(api, "/daily/claim", players, [], request =>
            host.Daily.ClaimAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, request.Cancellation));

        // notificationId omitted (or null) marks every message as read.
        MetaEndpoints.MapIntent(api, "/notifications/read", players, ["notificationId"], request =>
        {
            string? notificationId = null;
            if (request.Body.TryGetProperty("notificationId", out var value) && value.ValueKind != JsonValueKind.Null)
            {
                if (!request.TryString("notificationId", out string id) || id.Length is 0 or > MaxNotificationIdLength)
                {
                    return Task.FromResult<GameResult<NotificationsReadResponse>>(GameErrors.Validation("notificationId must be a notification id string."));
                }

                notificationId = id;
            }

            return host.Daily.ReadNotificationsAsync(request.PlayerId, request.IdempotencyKey, request.ExpectedRevision, notificationId, request.Cancellation);
        });

        MetaEndpoints.MapRead(api, "/daily", players, host.Daily.GetDailyAsync);
        MetaEndpoints.MapRead(api, "/notifications", players, host.Daily.GetNotificationsAsync);
    }
}

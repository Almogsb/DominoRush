using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

/// <summary>
/// Privacy and product analytics (WP5.2): the player's consent panel and a bounded, numeric-only event intake.
/// Both choices default to off, and an event batch is refused until analytics consent is recorded.
/// </summary>
public static class PrivacyEndpoints
{
    private static readonly HashSet<string> ConsentFields = new(StringComparer.Ordinal) { "expectedRevision", "analytics", "personalization" };

    private static readonly HashSet<string> EventFields = new(StringComparer.Ordinal) { "events" };

    private static readonly HashSet<string> ClientErrorFields = new(StringComparer.Ordinal) { "kind", "route" };

    public static void Map(RouteGroupBuilder api, LocalGameHost host, PlayerResolver players)
    {
        MetaEndpoints.MapRead(api, "/privacy", players, host.GetPrivacy.ExecuteAsync);

        MetaEndpoints.MapIntent(api, "/privacy/consent", players, ["analytics", "personalization"], request =>
            request.TryBool("analytics", out bool analytics) && request.TryBool("personalization", out bool personalization)
                ? host.SetConsent.ExecuteAsync(request.PlayerId, new SetConsentCommand(request.IdempotencyKey, request.ExpectedRevision, analytics, personalization), request.Cancellation)
                : Task.FromResult<GameResult<PrivacyResponse>>(GameErrors.Validation("analytics and personalization must be booleans.")));

        api.MapPost("/events", async Task<IResult> (HttpContext http) =>
        {
            var player = await players.ResolveAsync(http, create: false);
            if (player.Denied is { } denied)
            {
                return denied;
            }

            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, EventFields, 16 * 1024, http.RequestAborted, maxDepth: 6);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!body.TryGetProperty("events", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
            {
                return ApiResults.Error(GameErrors.Validation("events must be an array."), http);
            }

            var events = new List<AnalyticsEvent>();
            foreach (JsonElement element in array.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object
                    || !StrictJson.TryGetString(element, "name", out string name)
                    || !StrictJson.TryGetInt64(element, "clientTimestampMs", out long clientTimestampMs))
                {
                    return ApiResults.Error(GameErrors.Validation("each event needs a name and a clientTimestampMs."), http);
                }

                var properties = new List<AnalyticsProperty>();
                if (element.TryGetProperty("props", out JsonElement props) && props.ValueKind != JsonValueKind.Null)
                {
                    if (props.ValueKind != JsonValueKind.Array)
                    {
                        return ApiResults.Error(GameErrors.Validation("props must be an array of {key,value}."), http);
                    }

                    foreach (JsonElement property in props.EnumerateArray())
                    {
                        if (property.ValueKind != JsonValueKind.Object
                            || !StrictJson.TryGetString(property, "key", out string key)
                            || !StrictJson.TryGetInt64(property, "value", out long value))
                        {
                            return ApiResults.Error(GameErrors.Validation("each prop needs a key and a numeric value."), http);
                        }

                        properties.Add(new AnalyticsProperty(key, value));
                    }
                }

                events.Add(new AnalyticsEvent(name, clientTimestampMs, properties));
            }

            return ApiResults.From(await host.IngestEvents.ExecuteAsync(player.PlayerId, events, http.RequestAborted), http);
        });

        // Client error telemetry (R0-09): an allow-listed kind and page label only, never a message, stack or id.
        api.MapPost("/telemetry/client-error", async Task<IResult> (HttpContext http) =>
        {
            var (body, bodyError) = await StrictJson.ReadObjectAsync(http.Request, ClientErrorFields, 512, http.RequestAborted);
            if (bodyError is not null)
            {
                return ApiResults.Error(bodyError, http);
            }

            if (!StrictJson.TryGetString(body, "kind", out string kind)
                || !StrictJson.TryGetString(body, "route", out string route))
            {
                return ApiResults.Error(GameErrors.Validation("kind and route (strings) are required."), http);
            }

            if (!BuildDiagnostics.ClientErrorKinds.Contains(kind, StringComparer.Ordinal)
                || !BuildDiagnostics.ClientErrorRoutes.Contains(route, StringComparer.Ordinal))
            {
                return ApiResults.Error(GameErrors.Validation("kind or route is not an allowed telemetry label."), http);
            }

            host.Context.Diagnostics.RecordClientError(kind, route);
            return ApiResults.From(GameResult<ClientErrorReceipt>.Ok(new ClientErrorReceipt(kind, route, true)), http);
        });
    }
}

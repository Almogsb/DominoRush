using System.Text.RegularExpressions;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>The privacy panel (WP5.2): both choices default off and the taxonomy version is disclosed.</summary>
public sealed record PrivacyView(bool Analytics, bool Personalization, DateTimeOffset? UpdatedAt, string TaxonomyVersion, int RetentionDays);

public sealed record PrivacyResponse(long Revision, PrivacyView Privacy);

public sealed record SetConsentCommand(string IdempotencyKey, long ExpectedRevision, bool Analytics, bool Personalization);

public sealed record EventsResponse(int Accepted, string TaxonomyVersion);

public static class ConsentViews
{
    public static PrivacyView Build(ConsentState? consent) =>
        new(consent?.Analytics ?? false, consent?.Personalization ?? false, consent?.UpdatedAt, AnalyticsTaxonomy.Version, AnalyticsTaxonomy.RetentionDays);
}

public sealed class GetPrivacy(GameContext context)
{
    public async Task<GameResult<PrivacyResponse>> ExecuteAsync(string playerId, CancellationToken cancellationToken)
    {
        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        return document is null
            ? GameErrors.PlayerNotFound()
            : GameResult<PrivacyResponse>.Ok(new PrivacyResponse(document.State.Revision, ConsentViews.Build(document.State.Consent)));
    }
}

/// <summary>Records the player's analytics/personalization choice; both are off until recorded.</summary>
public sealed class SetConsent(GameContext context)
{
    public Task<GameResult<PrivacyResponse>> ExecuteAsync(string playerId, SetConsentCommand command, CancellationToken cancellationToken)
    {
        const string operation = IdempotencyOperations.PrivacyConsent;
        string fingerprint = MetaFingerprint.Of(operation, command.ExpectedRevision, command.Analytics ? "1" : "0", command.Personalization ? "1" : "0");
        return MetaMutation.ExecuteAsync(context, playerId, command.IdempotencyKey, command.ExpectedRevision, operation, fingerprint, input =>
        {
            var consent = new ConsentState(command.Analytics, command.Personalization, input.Now);
            var response = new PrivacyResponse(input.NextRevision, ConsentViews.Build(consent));
            return GameResult<MetaChange<PrivacyResponse>>.Ok(new MetaChange<PrivacyResponse>(input.State with { Consent = consent }, response));
        }, cancellationToken);
    }
}

/// <summary>
/// Accepts a bounded, numeric-only product-analytics batch after explicit consent. It never stores free text,
/// so no email, token, player id or query value can pass; the file sink pseudonymizes the player reference.
/// </summary>
public sealed class IngestEvents(GameContext context)
{
    private static readonly Regex PropertyKey = new("^[a-z][a-z0-9_]{0,31}$", RegexOptions.CultureInvariant);

    public async Task<GameResult<EventsResponse>> ExecuteAsync(string playerId, IReadOnlyList<AnalyticsEvent> events, CancellationToken cancellationToken)
    {
        if (events.Count is < 1 or > AnalyticsTaxonomy.MaxBatch)
        {
            return GameErrors.Validation($"events must hold between 1 and {AnalyticsTaxonomy.MaxBatch} entries.");
        }

        long nowMs = context.Clock.UtcNow.ToUnixTimeMilliseconds();
        foreach (var item in events)
        {
            if (!AnalyticsTaxonomy.IsKnownEvent(item.Name))
            {
                return GameErrors.Validation($"Unknown event name '{item.Name}'.");
            }

            if (item.ClientTimestampMs < 0 || item.ClientTimestampMs > nowMs + 60_000)
            {
                return GameErrors.Validation("clientTimestampMs must be a Unix millisecond time that is not in the future.");
            }

            if (item.Properties.Count > AnalyticsTaxonomy.MaxProperties)
            {
                return GameErrors.Validation($"At most {AnalyticsTaxonomy.MaxProperties} properties per event.");
            }

            foreach (var property in item.Properties)
            {
                if (!PropertyKey.IsMatch(property.Key))
                {
                    return GameErrors.Validation($"Property key '{property.Key}' is not a snake_case identifier.");
                }

                if (property.Value is < -AnalyticsTaxonomy.MaxPropertyValue or > AnalyticsTaxonomy.MaxPropertyValue)
                {
                    return GameErrors.Validation($"Property '{property.Key}' is out of the numeric range.");
                }
            }
        }

        var document = await context.Repository.LoadAsync(playerId, cancellationToken);
        if (document is null)
        {
            return GameErrors.PlayerNotFound();
        }

        if (document.State.Consent is not { Analytics: true })
        {
            return new GameError(GameErrorCode.ConsentRequired, "Product analytics requires the player's consent.");
        }

        await context.Analytics.AppendAsync(playerId, events, context.Clock.UtcNow, cancellationToken);
        return GameResult<EventsResponse>.Ok(new EventsResponse(events.Count, AnalyticsTaxonomy.Version));
    }
}

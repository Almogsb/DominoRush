namespace DominoRush.Domain;

/// <summary>
/// The versioned product-analytics taxonomy (WP5.2). Events are numeric only: a name from the allow-list and
/// up to eight bounded integer properties. There is no free text, so a client cannot send an email, a token,
/// a player id or a query value through this surface. Vendors stay behind a same-origin proxy at G3 (DEC-08).
/// </summary>
public static class AnalyticsTaxonomy
{
    public const string Version = "2026-12-23.1";

    public const int MaxBatch = 20;

    public const int MaxProperties = 8;

    public const int MaxPropertyValue = 1_000_000;

    public const int RetentionDays = 30;

    public static readonly IReadOnlyList<string> Events =
    [
        "session_start",
        "session_end",
        "run_start",
        "knock",
        "topple",
        "stoke_start",
        "stoke_resolve",
        "blueprint_select",
        "purchase_intent",
        "error",
        "ftue_step",
        "ftue_skip",
        "ftue_complete",
        "first_topple",
    ];

    public static bool IsKnownEvent(string name) => Events.Contains(name, StringComparer.Ordinal);
}

/// <param name="ClientTimestampMs">The client's Unix time in milliseconds; the server also stamps its own time.</param>
/// <param name="Properties">Numeric properties only; the key is a short snake_case identifier.</param>
public sealed record AnalyticsEvent(string Name, long ClientTimestampMs, IReadOnlyList<AnalyticsProperty> Properties);

public sealed record AnalyticsProperty(string Key, long Value);

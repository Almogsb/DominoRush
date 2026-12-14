namespace DominoRush.Domain;

/// <summary>A live event window. Times are UTC; the window is half-open [StartsAt, EndsAt).</summary>
public sealed record GameEventDefinition(string Id, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Theme = null);

public static class EventRules
{
    /// <summary>The single running event at <paramref name="now"/>, or null. Validation refuses overlaps.</summary>
    public static GameEventDefinition? ActiveAt(IReadOnlyList<GameEventDefinition>? events, DateTimeOffset now) =>
        events?.Where(e => e.StartsAt <= now && now < e.EndsAt).OrderBy(e => e.StartsAt).FirstOrDefault();
}

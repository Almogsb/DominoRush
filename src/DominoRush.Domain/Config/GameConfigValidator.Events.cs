namespace DominoRush.Domain;

public static partial class GameConfigValidator
{
    static partial void ValidateEvents(GameConfig config, Action<string, string> add)
    {
        if (config.Events is null) { return; }
        UniqueIds(config.Events.Select(e => e.Id), "events", add);
        var ordered = config.Events.OrderBy(e => e.StartsAt).ToList();
        foreach (var item in ordered)
        {
            if (string.IsNullOrWhiteSpace(item.Title) || item.Title.Length > 80)
            {
                add($"events[{item.Id}].title", "must be 1..80 characters.");
            }

            if (item.Theme is { Length: > 40 })
            {
                add($"events[{item.Id}].theme", "must be at most 40 characters.");
            }

            if (item.StartsAt >= item.EndsAt)
            {
                add($"events[{item.Id}].endsAt", "must be after startsAt.");
            }
        }

        for (int i = 1; i < ordered.Count; i++)
        {
            if (ordered[i - 1].EndsAt > ordered[i].StartsAt)
            {
                add($"events[{ordered[i].Id}].startsAt", $"overlaps event '{ordered[i - 1].Id}'.");
            }
        }
    }
}

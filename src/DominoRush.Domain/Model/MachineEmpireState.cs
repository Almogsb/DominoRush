namespace DominoRush.Domain;

/// <summary>Domino Machine upgrade levels (continuation spec 8.1); permanent and only raised by paid upgrades.</summary>
public sealed record MachineState
{
    /// <summary>Tracks with a level above 0, in the order they were first upgraded.</summary>
    public IReadOnlyList<TrackLevel> Tracks { get; init; } = [];

    public int LevelOf(string trackId) =>
        Tracks.FirstOrDefault(t => string.Equals(t.TrackId, trackId, StringComparison.Ordinal))?.Level ?? 0;

    public MachineState WithLevel(string trackId, int level) => this with { Tracks = LevelList.Set(Tracks, trackId, level, (id, l) => new TrackLevel(id, l), t => t.TrackId) };
}

public sealed record TrackLevel(string TrackId, int Level);

/// <summary>
/// Domino Empire buildings and prestige (continuation spec 8.2). Levels are never reset: a new tier only raises the cap.
/// </summary>
public sealed record EmpireState
{
    public IReadOnlyList<BuildingLevel> Buildings { get; init; } = [];

    /// <summary>0-based prestige tier (0 = Empire I).</summary>
    public int PrestigeTier { get; init; }

    /// <summary>The world the current tier is built in; it moves with the tier.</summary>
    public int WorldIndex { get; init; }

    /// <summary>The player's level when the current world started; it fixes the world's generated costs.</summary>
    public int WorldPlayerLevel { get; init; }

    public int LevelOf(string buildingId) =>
        Buildings.FirstOrDefault(b => string.Equals(b.BuildingId, buildingId, StringComparison.Ordinal))?.Level ?? 0;

    public EmpireState WithLevel(string buildingId, int level) => this with { Buildings = LevelList.Set(Buildings, buildingId, level, (id, l) => new BuildingLevel(id, l), b => b.BuildingId) };
}

public sealed record BuildingLevel(string BuildingId, int Level);

internal static class LevelList
{
    public static IReadOnlyList<T> Set<T>(IReadOnlyList<T> items, string id, int level, Func<string, int, T> create, Func<T, string> idOf)
    {
        var list = items.ToList();
        int index = list.FindIndex(i => string.Equals(idOf(i), id, StringComparison.Ordinal));
        if (index >= 0)
        {
            list[index] = create(id, level);
        }
        else
        {
            list.Add(create(id, level));
        }

        return list;
    }
}

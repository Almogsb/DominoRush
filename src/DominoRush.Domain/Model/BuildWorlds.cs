namespace DominoRush.Domain;

/// <summary>One launch world (master roadmap D17): theme, Rocco outfit and gameplay signature.</summary>
public sealed record BuildWorldDefinition(
    string Id,
    int Order,
    string DisplayName,
    string Theme,
    string RoccoOutfit,
    string Signature);

/// <summary>
/// The six approved launch worlds in play order. The world id is stored on each level; this table fixes the order
/// (so Sunny Valley is always first, never sorted alphabetically) and the content the codex/map present.
/// </summary>
public static class BuildWorlds
{
    public static readonly IReadOnlyList<BuildWorldDefinition> All =
    [
        new("sunny-valley", 1, "Sunny Valley", "bright grass, windmills, tutorial", "Explorer", "First steps, Gold/Gem"),
        new("candy-harbor", 2, "Candy Harbor", "candy docks, boats, fireworks", "Pirate", "Fire/Chain spectacle"),
        new("crystal-cavern", 3, "Crystal Cavern", "glowing crystals, echoes", "Miner", "Key/Wild paths"),
        new("sky-garden", 4, "Sky Garden", "floating gardens, waterfalls", "Explorer (flower kit)", "Bouncer branches"),
        new("toy-factory", 5, "Toy Factory", "gears, conveyors, toy blocks", "Mechanic", "Heavy/Shield"),
        new("moon-festival", 6, "Moon Festival", "lanterns, night market, stars", "Astronaut", "Mystery finale"),
    ];

    public const int LevelsPerWorld = 10;

    public const int ChaptersPerWorld = 2;

    public static BuildWorldDefinition? Find(string worldId) =>
        All.FirstOrDefault(w => string.Equals(w.Id, worldId, StringComparison.Ordinal));

    public static int OrderOf(string worldId) =>
        Find(worldId)?.Order ?? int.MaxValue;

    public static bool IsKnown(string worldId) => Find(worldId) is not null;
}

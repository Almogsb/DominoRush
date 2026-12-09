using System.Globalization;

namespace DominoRush.Domain;

/// <summary>
/// The procedural progression engine (continuation spec 9). It turns <c>(playerLevel, worldIndex, seed)</c> into a world
/// built only from configured ids: a theme and palette variant from the pools, one building variant per building, a name
/// from two configured parts, the level cap every building must reach (the next targets) and the world's cost multiplier.
/// Pure and deterministic: its own integer hash, no random stream, no clock.
/// </summary>
public static class ProgressionGenerator
{
    /// <summary>Highest cost multiplier of a generated world (x100,000), so costs stay far below overflow.</summary>
    public const int MaxCostMultiplierBasisPoints = 1_000_000_000;

    public const int MaxLevelCap = 1_000_000;

    private const ulong SaltTheme = 0x7468656D65UL;
    private const ulong SaltPalette = 0x70616C65UL;
    private const ulong SaltPrefix = 0x707265UL;
    private const ulong SaltSuffix = 0x737566UL;

    public static EmpireWorld Generate(GeneratorRules rules, IReadOnlyList<string> buildingIds, int playerLevel, int worldIndex, long seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(worldIndex);
        if (rules.Themes.Count == 0 || rules.PaletteVariants.Count == 0 || rules.BuildingVariants.Count == 0)
        {
            throw new ArgumentException("The generator needs non-empty theme, palette and building variant pools.", nameof(rules));
        }

        string theme = Pick(rules.Themes, seed, worldIndex, SaltTheme);
        string palette = Pick(rules.PaletteVariants, seed, worldIndex, SaltPalette);
        string name = rules.NamePrefixes.Count > 0 && rules.NameSuffixes.Count > 0
            ? Pick(rules.NamePrefixes, seed, worldIndex, SaltPrefix) + " " + Pick(rules.NameSuffixes, seed, worldIndex, SaltSuffix)
            : string.Create(CultureInfo.InvariantCulture, $"World {worldIndex + 1}");
        int levelCap = LevelCap(rules, worldIndex);
        var buildings = buildingIds
            .Select(id => new WorldBuilding(id, Pick(rules.BuildingVariants, seed, worldIndex, Hash(id)), levelCap))
            .ToList();
        return new EmpireWorld(
            worldIndex,
            string.Create(CultureInfo.InvariantCulture, $"world-{worldIndex + 1}"),
            name,
            theme,
            palette,
            true,
            levelCap,
            CostMultiplier(rules, playerLevel, worldIndex),
            buildings);
    }

    /// <summary><c>FirstLevelCap + LevelsPerWorld x worldIndex</c>, bounded.</summary>
    public static int LevelCap(GeneratorRules rules, int worldIndex) =>
        (int)Math.Min(MaxLevelCap, rules.FirstLevelCap + ((long)rules.LevelsPerWorld * Math.Max(0, worldIndex)));

    /// <summary>
    /// <c>round(base x growth^worldIndex x (1 + min(maxLevelCost, levelCost x (playerLevel - 1))))</c> in basis points,
    /// non-decreasing in <paramref name="worldIndex"/> (growth is at least x1) and bounded.
    /// </summary>
    public static int CostMultiplier(GeneratorRules rules, int playerLevel, int worldIndex)
    {
        decimal growth = rules.WorldCostGrowthBasisPoints / (decimal)MachineMath.OneX;
        decimal multiplier = rules.BaseCostMultiplierBasisPoints;
        for (int i = 0; i < worldIndex && multiplier < MaxCostMultiplierBasisPoints; i++)
        {
            multiplier *= growth;
        }

        long levelBonus = Math.Min((long)rules.MaxLevelCostBasisPoints, (long)rules.LevelCostBasisPoints * Math.Max(0, playerLevel - 1));
        multiplier = multiplier * (MachineMath.OneX + levelBonus) / MachineMath.OneX;
        return (int)Math.Min(MaxCostMultiplierBasisPoints, Math.Round(multiplier, MidpointRounding.AwayFromZero));
    }

    /// <summary>64-bit FNV-1a over the UTF-16 code units: a stable hash that never depends on the runtime.</summary>
    public static ulong Hash(string text)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in text)
        {
            hash = (hash ^ c) * 1099511628211UL;
        }

        return hash;
    }

    /// <summary>SplitMix64 finaliser: spreads every input bit over the whole result.</summary>
    public static ulong Mix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    private static string Pick(IReadOnlyList<string> pool, long seed, int worldIndex, ulong salt) =>
        pool[(int)(Mix(Mix((ulong)seed ^ Mix((ulong)worldIndex)) ^ salt) % (ulong)pool.Count)];
}

namespace DominoRush.Domain;

/// <summary>One of the five tower zones. Shields are the zone's share of the player's live shield count.</summary>
public sealed record TowerZoneState(string ZoneId, int Level, long Tribute, int Shields, int MaxShields);

/// <summary>
/// The player's tower (Domino Rush 2.0). Five zones, each upgradeable; tribute fills from attack wins and a small daily
/// grant and is looted by attackers, never taken from the main wallet.
/// </summary>
public sealed record TowerState(
    IReadOnlyList<TowerZoneState> Zones,
    string Skin,
    long Upgrades,
    DateTimeOffset UpdatedAt)
{
    /// <summary>UTC day (yyyy-MM-dd) of the last daily tribute grant; null before the first one.</summary>
    public string? LastGrantDay { get; init; }

    public int MaxShields => Zones.Sum(z => z.MaxShields);

    public TowerZoneState? Zone(string zoneId) =>
        Zones.FirstOrDefault(z => string.Equals(z.ZoneId, zoneId, StringComparison.Ordinal));

    public TowerZoneState? AttackableZone(string? zoneId, TowerRules rules)
    {
        var visible = Zones.Where(z => rules.Zones.FirstOrDefault(d => d.Id == z.ZoneId)?.AttackerVisible == true).ToList();
        if (zoneId is not null && visible.FirstOrDefault(z => z.ZoneId == zoneId) is { } chosen)
        {
            return chosen;
        }

        return visible.FirstOrDefault();
    }

    public TowerState WithZone(TowerZoneState zone) =>
        this with { Zones = Zones.Select(z => z.ZoneId == zone.ZoneId ? zone : z).ToList() };

    public static TowerState Initial(TowerRules rules, DateTimeOffset now) =>
        new(
            rules.Zones.Select(zone => new TowerZoneState(zone.Id, 1, 0, rules.ShieldSlotsAt(1), rules.ShieldSlotsAt(1))).ToList(),
            "default",
            0,
            now);
}

/// <summary>The attack side game's rating, kept on the battle state so the v14 core is untouched.</summary>
public static class RatingMath
{
    public const int OneX = 10_000;

    /// <summary>Elo update for one result in [0, 1]; higher K moves the rating faster.</summary>
    public static int Delta(int rating, int opponentRating, double score, int k)
    {
        double expected = 1.0 / (1.0 + Math.Pow(10, (opponentRating - rating) / 400.0));
        return (int)Math.Round(k * (score - expected), MidpointRounding.AwayFromZero);
    }

    /// <summary>Damage over the maximum possible damage, clamped to [0, 1] (the plan's Elo result).</summary>
    public static double Score(long damage, long maxDamage) =>
        maxDamage <= 0 ? 0.5 : Math.Clamp((double)damage / maxDamage, 0.0, 1.0);
}

namespace DominoRush.Domain;

/// <summary>Timing zones of the Stoke bar, best first. A miss seals the run (WP2.1).</summary>
public enum StokeZone
{
    Perfect,
    Great,
    Good,
    Miss,
}

/// <param name="TargetMs">The target the server drew from the seed; the client shows it, never chooses it.</param>
/// <param name="SparkRefund">Sparks returned by a perfect tap; the cost is paid when the Stoke starts.</param>
/// <param name="SealsRun">A miss seals the run at this revision, as a deliberate risk.</param>
public sealed record StokeResult(
    StokeZone Zone,
    int TargetMs,
    int ElapsedMs,
    int Stones,
    int HeatDelta,
    int SparkRefund,
    bool SealsRun);

/// <summary>
/// Pure Stoke and Blueprint rules (WP2.1). No clock, no I/O and no randomness beyond the caller's server seed, so
/// every replay and both clients (web and the 2.0 Unity client) can resolve the same seed and tap identically.
/// </summary>
public static class StokeMath
{
    public const int BasisPoints = 10_000;

    /// <summary>The target in [0, bar), a pure function of the server seed.</summary>
    public static int TargetMs(int seed, StokeRules rules)
    {
        if (rules.BarMilliseconds <= 0)
        {
            return 0;
        }

        return (int)((uint)seed % (uint)rules.BarMilliseconds);
    }

    /// <summary>
    /// Zones are measured from the target: perfect is the central width, then great and good each add their width to
    /// both sides. A tap outside the bar, or beyond the three zones, is a miss.
    /// </summary>
    public static StokeZone ZoneFor(int seed, int elapsedMs, StokeRules rules)
    {
        if (elapsedMs < 0 || elapsedMs > rules.BarMilliseconds)
        {
            return StokeZone.Miss;
        }

        int distanceTimesTwo = Math.Abs(elapsedMs - TargetMs(seed, rules)) * 2;
        int bar = rules.BarMilliseconds;
        if (distanceTimesTwo <= bar * rules.PerfectPercent / 100)
        {
            return StokeZone.Perfect;
        }

        if (distanceTimesTwo <= bar * (rules.PerfectPercent + rules.GreatPercent) / 100)
        {
            return StokeZone.Great;
        }

        if (distanceTimesTwo <= bar * (rules.PerfectPercent + rules.GreatPercent + rules.GoodPercent) / 100)
        {
            return StokeZone.Good;
        }

        return StokeZone.Miss;
    }

    public static StokeResult Resolve(int seed, int elapsedMs, StokeRules rules)
    {
        var zone = ZoneFor(seed, elapsedMs, rules);
        var grants = rules.Grants;
        int stones = zone switch
        {
            StokeZone.Perfect => grants.PerfectStones,
            StokeZone.Great => grants.GreatStones,
            StokeZone.Good => grants.GoodStones,
            _ => 0,
        };
        int heat = zone switch
        {
            StokeZone.Perfect => grants.PerfectHeat,
            StokeZone.Great => grants.GreatHeat,
            _ => 0,
        };
        int refund = zone == StokeZone.Perfect ? grants.PerfectSparkRefund : 0;
        bool seals = zone == StokeZone.Miss && grants.MissSealsRun;
        return new StokeResult(zone, TargetMs(seed, rules), elapsedMs, stones, heat, refund, seals);
    }

    /// <summary>Payout basis points for the current heat, clamped to the configured table.</summary>
    public static int PayoutBasisPoints(int heat, StokeRules rules)
    {
        int index = Math.Clamp(heat, 0, rules.MaxHeat);
        return rules.HeatPayoutBasisPoints[index];
    }

    public static int NextHeat(int heat, int delta, StokeRules rules) =>
        Math.Clamp(heat + delta, 0, rules.MaxHeat);

    /// <summary>
    /// The run-start offers: a deterministic window over the cards, with the tower's weakness card always present.
    /// The weakness is a tower property, so a card that matches it is the first pick when it falls outside the window.
    /// </summary>
    public static IReadOnlyList<BlueprintDefinition> Offers(int seed, BlueprintRules rules, string weakness)
    {
        var cards = rules.Cards;
        if (cards.Count == 0)
        {
            return [];
        }

        int count = Math.Clamp(rules.OfferCount, 1, cards.Count);
        int start = (int)((uint)seed % (uint)cards.Count);
        var offers = new List<BlueprintDefinition>(count);
        for (int i = 0; i < cards.Count && offers.Count < count; i++)
        {
            offers.Add(cards[(start + i) % cards.Count]);
        }

        var weaknessCard = cards.FirstOrDefault(card => string.Equals(card.Weakness, weakness, StringComparison.Ordinal));
        if (weaknessCard is not null && !offers.Contains(weaknessCard))
        {
            offers[^1] = weaknessCard;
        }

        return offers;
    }
}

/// <summary>Blueprints: deterministic offers, an interim weakness and the run trigger check (WP2.1).</summary>
public static class BlueprintMath
{
    /// <summary>A stable 32-bit seed from a context string (FNV-1a), for offers that never need persistence.</summary>
    public static int Seed(string context)
    {
        uint hash = 2166136261;
        foreach (char c in context)
        {
            hash ^= c;
            hash *= 16777619;
        }

        return (int)(hash & 0x7FFFFFFF);
    }

    /// <summary>
    /// The tower weakness is not implemented yet (Wave 4); until it is, the weakness is chosen deterministically from
    /// the player's seed so exactly one offered card matches it and replays stay identical.
    /// </summary>
    public static string WeaknessFor(int seed, BlueprintRules rules)
    {
        var weaknesses = rules.Cards.Select(card => card.Weakness).Distinct(StringComparer.Ordinal).OrderBy(w => w, StringComparer.Ordinal).ToList();
        return weaknesses.Count == 0 ? string.Empty : weaknesses[seed % weaknesses.Count];
    }

    public static IReadOnlyList<BlueprintDefinition> OffersFor(string context, BlueprintRules rules, int seed)
    {
        int derived = Seed(context);
        return StokeMath.Offers(derived, rules, WeaknessFor(derived, rules));
    }

    /// <summary>Whether the run satisfies the chosen card's trigger; unknown triggers never complete.</summary>
    public static bool IsMet(BlueprintDefinition card, IReadOnlyList<PlacedStone> stones, IReadOnlyList<ReactionBurst> reactions) =>
        card.Trigger switch
        {
            "GoldStonesAtLeast" => Count(stones, "Coins") >= card.Threshold,
            "GemStonesAtLeast" => Count(stones, "Gems") >= card.Threshold,
            "FireStonesAtLeast" => stones.Count(stone => string.Equals(stone.VisibleAttributes.AbilityId, KnownAbilities.FireBurst, StringComparison.Ordinal)) >= card.Threshold,
            "ChainReactionsAtLeast" => reactions.Count >= card.Threshold,
            _ => false,
        };

    private static int Count(IReadOnlyList<PlacedStone> stones, string rewardType) =>
        stones.Count(stone => stone.VisibleAttributes.BaseRewards.Any(reward => string.Equals(reward.RewardType, rewardType, StringComparison.Ordinal) && reward.Amount > 0));
}
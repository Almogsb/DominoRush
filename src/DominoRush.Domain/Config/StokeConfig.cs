namespace DominoRush.Domain;

/// <summary>
/// The Stoke timing bar (Domino Rush 2.0 pillar 1, WP2.1): a 2 s bar, a target drawn from the server seed, and four
/// outcome zones. The server owns the seed and the elapsed time; the client only shows the bar and sends when it tapped.
/// </summary>
/// <param name="BarMilliseconds">Visible bar length; a tap outside it is a miss.</param>
/// <param name="PerfectPercent">Full width of the perfect zone, as a percentage of the bar.</param>
/// <param name="GreatPercent">Additional width that makes a tap great.</param>
/// <param name="GoodPercent">Additional width that makes a tap good; beyond it the tap misses.</param>
public sealed record StokeRules(
    int BarMilliseconds,
    int PerfectPercent,
    int GreatPercent,
    int GoodPercent,
    int SparkCost,
    int MaxHeat,
    IReadOnlyList<int> HeatPayoutBasisPoints,
    StokeGrantRules Grants,
    int UnlockQualifyingTopples,
    int SparkEarnEveryQualifyingTopples,
    int StartingSparks = 3,
    int MaxSparks = 5,
    int SessionTimeoutMilliseconds = 5000);

/// <summary>What one Stoke outcome grants. Sparks are spent by the start and refunded only on a perfect tap.</summary>
public sealed record StokeGrantRules(
    int PerfectStones,
    int GreatStones,
    int GoodStones,
    int PerfectHeat,
    int GreatHeat,
    int PerfectSparkRefund,
    bool MissSealsRun);

/// <summary>
/// Blueprint offers at run start (WP2.1): three cards, one of them matched to the tower's current weakness. A card
/// completes when its trigger threshold is met during the run; the resolver applies it at the next TOPPLE.
/// </summary>
public sealed record BlueprintRules(int OfferCount, IReadOnlyList<BlueprintDefinition> Cards);

/// <param name="Trigger">A config-defined trigger name such as GoldAtLeast; the resolver maps known names only.</param>
/// <param name="Threshold">Stones of the trigger required in one run.</param>
/// <param name="Weakness">Tower weakness this card exploits; exactly one offered card matches the tower.</param>
/// <param name="CoinsBonusBasisPoints">Coins added to the TOPPLE payout as basis points of the sequence's own Coins.</param>
public sealed record BlueprintDefinition(
    string Id,
    string Title,
    string Trigger,
    int Threshold,
    string Weakness,
    int CoinsBonusBasisPoints,
    int Gems,
    int Heat,
    int Sparks,
    int TowerDamage);

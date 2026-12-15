namespace DominoRush.Domain;

/// <summary>
/// Temporary side-game events (ADR-0038). The envelope is shared by every game kind; a kind supplies only its
/// deterministic action rules.
/// </summary>
public sealed record SideGamesRules(
    IReadOnlyList<SideGameDefinition> Games,
    IReadOnlyList<SideGameEventDefinition> Events);

/// <param name="StartingSideTurns">Side turns a new event run starts with.</param>
/// <param name="Earn">How Domino play feeds the side wallet.</param>
public sealed record SideGameDefinition(
    string Id,
    string Title,
    string Kind,
    int StartingSideTurns,
    int SideTurnsPerDominoTurn,
    SideGameEarnRules Earn,
    MergeGameRules? Merge);

/// <param name="SideTurnsPerQualifyingTopple">Side turns granted by one qualifying TOPPLE.</param>
/// <param name="MaxSideTurnsPerEvent">Hard cap on side turns granted to one event run by Domino play.</param>
public sealed record SideGameEarnRules(int SideTurnsPerQualifyingTopple, int MaxSideTurnsPerEvent);

public sealed record SideGameEventDefinition(
    string Id,
    string GameId,
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Theme = null);

/// <param name="DominoTurnsByTier">Index is the new tier; index 0 and 1 are unused. Domino turns paid by a merge.</param>
/// <param name="TopTierBonus">Extra Domino turns paid once when the top tier is first reached.</param>
public sealed record MergeGameRules(
    int Columns,
    int Rows,
    int MaxTier,
    int SpawnPerAction,
    int TurnsPerAction,
    int TopTierBonus,
    IReadOnlyList<int> DominoTurnsByTier,
    int MergeTurnsPerAction = 0)
{
    public int Cells => checked(Columns * Rows);
}

public static class SideGameKinds
{
    public const string Merge = "Merge";
}

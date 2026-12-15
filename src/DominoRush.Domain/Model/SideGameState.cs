namespace DominoRush.Domain;

/// <summary>One player's progress in one temporary side-game event (ADR-0038).</summary>
/// <param name="Cells">Merge board, row-major; 0 is empty, otherwise the piece tier.</param>
/// <param name="SideTurns">Turns left for this event; Domino play and milestones add, actions spend.</param>
public sealed record SideGameRun(
    string EventId,
    string GameId,
    DateTimeOffset StartedAt,
    int SideTurns,
    IReadOnlyList<int> Cells,
    int HighestTier,
    int Merges,
    int DominoTurnsEarned,
    int SideTurnsEarned)
{
    public DateTimeOffset? CompletedAt { get; init; }

    public bool Completed => CompletedAt is not null;
}

/// <summary>All side-game runs of a player, one per event id; older runs stay for history.</summary>
public sealed record SideGamesState
{
    public IReadOnlyList<SideGameRun> Runs { get; init; } = [];

    public SideGameRun? Find(string eventId) =>
        Runs.FirstOrDefault(r => string.Equals(r.EventId, eventId, StringComparison.Ordinal));
}

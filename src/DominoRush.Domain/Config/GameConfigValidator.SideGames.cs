namespace DominoRush.Domain;

public static partial class GameConfigValidator
{
    private const int MaxSideGameAmount = 1_000_000;
    private const long MaxSideGameEventDominoReward = 10_000_000;

    static partial void ValidateSideGames(GameConfig config, Action<string, string> add)
    {
        if (config.SideGames is not { } sideGames)
        {
            return;
        }

        UniqueIds(sideGames.Games.Select(g => g.Id), "sideGames.games", add);
        UniqueIds(sideGames.Events.Select(e => e.Id), "sideGames.events", add);

        foreach (var game in sideGames.Games)
        {
            string path = F($"sideGames.games[{game.Id}]");
            if (string.IsNullOrWhiteSpace(game.Title) || game.Title.Length > 80)
            {
                add(path + ".title", "must be 1..80 characters.");
            }

            if (!string.Equals(game.Kind, SideGameKinds.Merge, StringComparison.Ordinal))
            {
                add(path + ".kind", $"must be '{SideGameKinds.Merge}' in this version.");
                continue;
            }

            RequireRange(game.StartingSideTurns, 0, MaxSideGameAmount, path + ".startingSideTurns", add);
            RequireRange(game.SideTurnsPerDominoTurn, 1, 1000, path + ".sideTurnsPerDominoTurn", add);
            RequireRange(game.Earn.SideTurnsPerQualifyingTopple, 0, 1000, path + ".earn.sideTurnsPerQualifyingTopple", add);
            RequireRange(game.Earn.MaxSideTurnsPerEvent, 0, MaxSideGameAmount, path + ".earn.maxSideTurnsPerEvent", add);

            if (game.Merge is not { } merge)
            {
                add(path + ".merge", "is required for the Merge kind.");
                continue;
            }

            RequireRange(merge.Columns, 1, 10, path + ".merge.columns", add);
            RequireRange(merge.Rows, 1, 10, path + ".merge.rows", add);
            RequireRange(merge.MaxTier, 2, 30, path + ".merge.maxTier", add);
            RequireRange(merge.SpawnPerAction, 1, Math.Max(1, merge.Columns * merge.Rows), path + ".merge.spawnPerAction", add);
            RequireRange(merge.TurnsPerAction, 1, 100, path + ".merge.turnsPerAction", add);
            RequireRange(merge.MergeTurnsPerAction, 0, 100, path + ".merge.mergeTurnsPerAction", add);
            RequireRange(merge.TopTierBonus, 0, MaxSideGameAmount, path + ".merge.topTierBonus", add);

            if (merge.DominoTurnsByTier.Count != merge.MaxTier + 1)
            {
                add(path + ".merge.dominoTurnsByTier", $"needs {merge.MaxTier + 1} values (index 0..{merge.MaxTier}).");
            }

            for (int i = 0; i < merge.DominoTurnsByTier.Count; i++)
            {
                int value = merge.DominoTurnsByTier[i];
                if (value < 0 || value > MaxSideGameAmount)
                {
                    add(path + $".merge.dominoTurnsByTier[{i}]", $"must be between 0 and {MaxSideGameAmount}.");
                }
            }

            // A run can perform at most (starting + earned) spawn actions, each adding SpawnPerAction pieces.
            // Merges may be free, so the pieces (not the turns) cap how many merge rewards one event can pay.
            long maxReward = merge.DominoTurnsByTier.Count == 0 ? 0 : merge.DominoTurnsByTier.Max();
            long spawnActions = (long)game.StartingSideTurns + game.Earn.MaxSideTurnsPerEvent;
            long maxPieces = spawnActions * merge.SpawnPerAction;
            long possible = maxPieces * maxReward + merge.TopTierBonus;
            if (possible > MaxSideGameEventDominoReward)
            {
                add(path + ".merge.dominoTurnsByTier", $"can pay up to {possible} Domino turns per event; the limit is {MaxSideGameEventDominoReward}.");
            }
        }

        var gameIds = new HashSet<string>(sideGames.Games.Select(g => g.Id), StringComparer.Ordinal);
        foreach (var item in sideGames.Events)
        {
            string path = F($"sideGames.events[{item.Id}]");
            if (!gameIds.Contains(item.GameId))
            {
                add(path + ".gameId", $"refers to unknown side game '{item.GameId}'.");
            }

            if (string.IsNullOrWhiteSpace(item.Title) || item.Title.Length > 80)
            {
                add(path + ".title", "must be 1..80 characters.");
            }

            if (item.Theme is { Length: > 40 })
            {
                add(path + ".theme", "must be at most 40 characters.");
            }

            if (item.StartsAt >= item.EndsAt)
            {
                add(path + ".endsAt", "must be after startsAt.");
            }
        }

        foreach (var group in sideGames.Events.GroupBy(e => e.GameId, StringComparer.Ordinal))
        {
            var ordered = group.OrderBy(e => e.StartsAt).ToList();
            for (int i = 1; i < ordered.Count; i++)
            {
                if (ordered[i - 1].EndsAt > ordered[i].StartsAt)
                {
                    add(F($"sideGames.events[{ordered[i].Id}].startsAt"), $"overlaps event '{ordered[i - 1].Id}' of the same side game.");
                }
            }
        }
    }
}

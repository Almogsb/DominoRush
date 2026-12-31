namespace DominoRush.Domain;

/// <param name="Run">The committed run after the action.</param>
/// <param name="DominoTurnsWon">Domino turns the action paid (0 for a failed or spawn action).</param>
/// <param name="Spawned">Pieces added by a spawn action.</param>
/// <param name="TopTierReached">True when this action first reached the top tier.</param>
public sealed record SideGameActionResult(SideGameRun Run, int DominoTurnsWon, int Spawned, bool TopTierReached);

/// <summary>
/// Pure side-game envelope and merge rules (ADR-0038). The application layer owns the turn wallet, persistence,
/// idempotency and audit; everything here is a deterministic function of the run and the config.
/// </summary>
public static class SideGames
{
    /// <summary>The event whose half-open window contains <paramref name="now"/>; validation refuses overlaps.</summary>
    public static IReadOnlyList<SideGameEventDefinition> ActiveEvents(SideGamesRules? rules, DateTimeOffset now) =>
        rules?.Events.Where(e => e.StartsAt <= now && now < e.EndsAt).OrderBy(e => e.StartsAt).ToList() ?? [];

    public static SideGameEventDefinition? ActiveEvent(SideGamesRules? rules, string gameId, DateTimeOffset now) =>
        ActiveEvents(rules, now).FirstOrDefault(e => string.Equals(e.GameId, gameId, StringComparison.Ordinal));

    public static SideGameDefinition? FindGame(SideGamesRules? rules, string gameId) =>
        rules?.Games.FirstOrDefault(g => string.Equals(g.Id, gameId, StringComparison.Ordinal));

    public static SideGameRun StartRun(SideGameDefinition game, SideGameEventDefinition active, DateTimeOffset now) =>
        new(active.Id, game.Id, now, game.StartingSideTurns, NewBoard(game), 0, 0, 0, 0);

    public static IReadOnlyList<int> NewBoard(SideGameDefinition game) =>
        new int[game.Merge?.Cells ?? 0];

    /// <summary>Adds side turns from a qualifying TOPPLE to every active event, capped per event.</summary>
    public static PlayerState AfterTopple(PlayerState state, ToppleRun run, GameConfig active, DateTimeOffset now)
    {
        if (active.SideGames is not { } rules)
        {
            return state;
        }

        var sideGames = state.SideGames;
        foreach (var item in ActiveEvents(rules, now))
        {
            if (FindGame(rules, item.GameId) is not { } game)
            {
                continue;
            }

            var current = sideGames.Find(item.Id);
            if (current is null)
            {
                if (!run.IsQualifying)
                {
                    continue;
                }

                current = StartRun(game, item, now);
            }

            var earned = EarnFromTopple(current, game, run.IsQualifying);
            if (!ReferenceEquals(earned, current))
            {
                sideGames = Upsert(sideGames, earned);
            }
        }

        return ReferenceEquals(sideGames, state.SideGames) ? state : state with { SideGames = sideGames };
    }

    public static SideGamesState Upsert(SideGamesState state, SideGameRun run) =>
        new()
        {
            Runs = state.Runs.Where(r => !string.Equals(r.EventId, run.EventId, StringComparison.Ordinal)).Append(run).ToList(),
        };

    /// <summary>Adds side turns from a qualifying TOPPLE, up to the per-event cap.</summary>
    public static SideGameRun EarnFromTopple(SideGameRun run, SideGameDefinition game, bool qualifying)
    {
        if (!qualifying || game.Earn.SideTurnsPerQualifyingTopple <= 0 || run.Completed)
        {
            return run;
        }

        int room = Math.Max(0, game.Earn.MaxSideTurnsPerEvent - run.SideTurnsEarned);
        int granted = Math.Min(game.Earn.SideTurnsPerQualifyingTopple, room);
        return granted <= 0
            ? run
            : run with { SideTurns = Add(run.SideTurns, granted), SideTurnsEarned = run.SideTurnsEarned + granted };
    }

    /// <summary>Adds up to <see cref="MergeGameRules.SpawnPerAction"/> tier-1 pieces to the first empty cells.</summary>
    public static GameResult<SideGameActionResult> Spawn(SideGameRun run, SideGameDefinition game)
    {
        if (game.Merge is not { } merge || !string.Equals(game.Kind, SideGameKinds.Merge, StringComparison.Ordinal))
        {
            return Unavailable();
        }

        if (run.Completed)
        {
            return new GameError(GameErrorCode.SessionClosed, "This side-game event is already complete.");
        }

        if (run.SideTurns < merge.TurnsPerAction)
        {
            return new GameError(GameErrorCode.NoTurnsAvailable, "No side-game turns are available.");
        }

        var cells = run.Cells.ToArray();
        if (cells.Length != merge.Cells)
        {
            return new GameError(GameErrorCode.ValidationFailed, "The side-game board does not match the configured size.");
        }

        int spawned = 0;
        for (int i = 0; i < cells.Length && spawned < merge.SpawnPerAction; i++)
        {
            if (cells[i] == 0)
            {
                cells[i] = 1;
                spawned++;
            }
        }

        if (spawned == 0)
        {
            return new GameError(GameErrorCode.LimitReached, "The board is full; merge two equal pieces first.");
        }

        var next = run with
        {
            SideTurns = run.SideTurns - merge.TurnsPerAction,
            Cells = cells,
            HighestTier = Math.Max(run.HighestTier, 1),
        };
        return GameResult<SideGameActionResult>.Ok(new SideGameActionResult(next, 0, spawned, false));
    }

    /// <summary>Combines two equal pieces into the next tier and pays the configured Domino turns.</summary>
    public static GameResult<SideGameActionResult> Merge(SideGameRun run, SideGameDefinition game, int fromCell, int toCell, DateTimeOffset now)
    {
        if (game.Merge is not { } merge || !string.Equals(game.Kind, SideGameKinds.Merge, StringComparison.Ordinal))
        {
            return Unavailable();
        }

        if (run.Completed)
        {
            return new GameError(GameErrorCode.SessionClosed, "This side-game event is already complete.");
        }

        if (fromCell == toCell || fromCell < 0 || toCell < 0 || fromCell >= merge.Cells || toCell >= merge.Cells)
        {
            return new GameError(GameErrorCode.ValidationFailed, "Merge needs two different board cells.");
        }

        if (run.Cells.Count != merge.Cells)
        {
            return new GameError(GameErrorCode.ValidationFailed, "The side-game board does not match the configured size.");
        }

        if (run.SideTurns < merge.MergeTurnsPerAction)
        {
            return new GameError(GameErrorCode.NoTurnsAvailable, "No side-game turns are available.");
        }

        int tier = run.Cells[fromCell];
        if (tier < 1 || tier != run.Cells[toCell])
        {
            return new GameError(GameErrorCode.ValidationFailed, "Merge needs two pieces of the same tier.");
        }

        if (tier >= merge.MaxTier)
        {
            return new GameError(GameErrorCode.LimitReached, "The top tier cannot be merged.");
        }

        int nextTier = tier + 1;
        var cells = run.Cells.ToArray();
        cells[toCell] = nextTier;
        cells[fromCell] = 0;

        bool top = nextTier == merge.MaxTier && run.HighestTier < merge.MaxTier;
        int reward = Reward(merge, nextTier) + (top ? merge.TopTierBonus : 0);
        var next = run with
        {
            SideTurns = run.SideTurns - merge.MergeTurnsPerAction,
            Cells = cells,
            HighestTier = Math.Max(run.HighestTier, nextTier),
            Merges = run.Merges + 1,
            DominoTurnsEarned = checked(run.DominoTurnsEarned + reward),
            CompletedAt = top ? run.CompletedAt ?? now : run.CompletedAt,
        };
        return GameResult<SideGameActionResult>.Ok(new SideGameActionResult(next, reward, 0, top));
    }

    /// <summary>True when at least one equal pair below the top tier exists.</summary>
    public static bool HasMove(SideGameRun run, SideGameDefinition game)
    {
        if (game.Merge is not { } merge || run.Cells.Count != merge.Cells)
        {
            return false;
        }

        var counts = new int[merge.MaxTier + 1];
        foreach (int tier in run.Cells)
        {
            if (tier is >= 1 && tier < merge.MaxTier)
            {
                counts[tier]++;
                if (counts[tier] >= 2)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static int Reward(MergeGameRules merge, int tier) =>
        tier >= 0 && tier < merge.DominoTurnsByTier.Count ? merge.DominoTurnsByTier[tier] : 0;

    private static int Add(int current, int amount) =>
        (int)Math.Min(int.MaxValue, (long)current + amount);

    private static GameError Unavailable() =>
        new(GameErrorCode.FeatureUnavailable, "This side game is not part of the active configuration.");
}

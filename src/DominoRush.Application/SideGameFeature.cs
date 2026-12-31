using System.Globalization;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>One active side-game event and the player's run in it (ADR-0038).</summary>
public sealed record SideGameView(
    string EventId,
    string GameId,
    string Title,
    string Kind,
    string? Theme,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int SideTurns,
    int StartingSideTurns,
    int SideTurnsPerDominoTurn,
    int Columns,
    int Rows,
    int SpawnPerAction,
    IReadOnlyList<int> Cells,
    int MaxTier,
    int HighestTier,
    int Merges,
    bool Completed,
    bool HasMove,
    int DominoTurnsEarned,
    int TopTierBonus,
    IReadOnlyList<int> DominoTurnsByTier);

/// <summary>Bootstrap section: every active side-game event; null when the config has no side games.</summary>
public sealed record SideGamesView(IReadOnlyList<SideGameView> Active);

/// <param name="SideTurnsGained">Turns the exchange added; zero for a board action.</param>
/// <param name="DominoTurnsWon">Domino turns the board action paid; zero for an exchange.</param>
public sealed record SideGameActionResponse(SideGameView SideGame, int SideTurnsGained, int DominoTurnsWon, int Spawned = 0);

/// <summary>Exchanges Domino turns for side turns and runs the deterministic merge rules.</summary>
public sealed class SideGameFeature(GameContext context)
{
    public const int MaxExchange = 10_000;

    public async Task<GameResult<SideGamesView?>> GetAsync(string playerId, CancellationToken cancellationToken) =>
        await MetaRead.ExecuteAsync(context, playerId, input => BuildView(input.State, input.Active, input.Now), cancellationToken);

    public Task<GameResult<SideGameActionResponse>> ExchangeAsync(
        string playerId,
        string idempotencyKey,
        long expectedRevision,
        string eventId,
        int dominoTurns,
        CancellationToken cancellationToken) =>
        MetaMutation.ExecuteAsync(
            context,
            playerId,
            idempotencyKey,
            expectedRevision,
            "sidegame.exchange",
            MetaFingerprint.Of("sidegame.exchange", expectedRevision, eventId, dominoTurns.ToString(CultureInfo.InvariantCulture)),
            input => Exchange(input, eventId, dominoTurns),
            cancellationToken);

    public Task<GameResult<SideGameActionResponse>> SpawnAsync(
        string playerId,
        string idempotencyKey,
        long expectedRevision,
        string eventId,
        CancellationToken cancellationToken) =>
        MetaMutation.ExecuteAsync(
            context,
            playerId,
            idempotencyKey,
            expectedRevision,
            "sidegame.spawn",
            MetaFingerprint.Of("sidegame.spawn", expectedRevision, eventId),
            input => Play(input, eventId, run => SideGames.Spawn(run, GameFor(input, eventId)!)),
            cancellationToken);

    public Task<GameResult<SideGameActionResponse>> MergeAsync(
        string playerId,
        string idempotencyKey,
        long expectedRevision,
        string eventId,
        int fromCell,
        int toCell,
        CancellationToken cancellationToken) =>
        MetaMutation.ExecuteAsync(
            context,
            playerId,
            idempotencyKey,
            expectedRevision,
            "sidegame.merge",
            MetaFingerprint.Of("sidegame.merge", expectedRevision, eventId, fromCell.ToString(CultureInfo.InvariantCulture), toCell.ToString(CultureInfo.InvariantCulture)),
            input => Play(input, eventId, run => SideGames.Merge(run, GameFor(input, eventId)!, fromCell, toCell, input.Now)),
            cancellationToken);

    public static SideGamesView? BuildView(PlayerState state, GameConfig active, DateTimeOffset now)
    {
        if (active.SideGames is not { } rules)
        {
            return null;
        }

        var views = new List<SideGameView>();
        foreach (var item in SideGames.ActiveEvents(rules, now))
        {
            if (SideGames.FindGame(rules, item.GameId) is not { Merge: { } merge } game)
            {
                continue;
            }

            var run = state.SideGames.Find(item.Id) ?? SideGames.StartRun(game, item, now);
            views.Add(new SideGameView(
                item.Id,
                game.Id,
                item.Title,
                game.Kind,
                item.Theme,
                item.StartsAt,
                item.EndsAt,
                run.SideTurns,
                game.StartingSideTurns,
                game.SideTurnsPerDominoTurn,
                merge.Columns,
                merge.Rows,
                merge.SpawnPerAction,
                run.Cells,
                merge.MaxTier,
                run.HighestTier,
                run.Merges,
                run.Completed,
                SideGames.HasMove(run, game),
                run.DominoTurnsEarned,
                merge.TopTierBonus,
                merge.DominoTurnsByTier));
        }

        return new SideGamesView(views);
    }

    private static GameResult<MetaChange<SideGameActionResponse>> Exchange(MetaInput input, string eventId, int dominoTurns)
    {
        if (dominoTurns is <= 0 or > MaxExchange)
        {
            return GameErrors.Validation($"dominoTurns must be between 1 and {MaxExchange}.");
        }

        if (Find(input, eventId) is not { } active)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "That side-game event is not active.");
        }

        var game = SideGames.FindGame(input.Active.SideGames, active.GameId)!;
        var wallet = TurnMath.Regenerate(input.State.TurnWallet, input.Now);
        if (wallet.Current < dominoTurns)
        {
            return new GameError(GameErrorCode.NoTurnsAvailable, "Not enough Domino turns for the exchange.");
        }

        int gained = checked(dominoTurns * game.SideTurnsPerDominoTurn);
        var run = input.State.SideGames.Find(active.Id) ?? SideGames.StartRun(game, active, input.Now);
        if (run.Completed)
        {
            return new GameError(GameErrorCode.SessionClosed, "This side-game event is already complete.");
        }

        run = run with { SideTurns = (int)Math.Min(int.MaxValue, (long)run.SideTurns + gained) };
        var state = input.State with
        {
            TurnWallet = wallet with { Current = wallet.Current - dominoTurns },
            SideGames = SideGames.Upsert(input.State.SideGames, run),
        };
        return GameResult<MetaChange<SideGameActionResponse>>.Ok(new MetaChange<SideGameActionResponse>(
            state,
            new SideGameActionResponse(View(state, input.Active, run, active, game, input.Now), gained, 0)));
    }

    private static GameResult<MetaChange<SideGameActionResponse>> Play(
        MetaInput input,
        string eventId,
        Func<SideGameRun, GameResult<SideGameActionResult>> action)
    {
        if (Find(input, eventId) is not { } active)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "That side-game event is not active.");
        }

        var game = SideGames.FindGame(input.Active.SideGames, active.GameId)!;
        var run = input.State.SideGames.Find(active.Id) ?? SideGames.StartRun(game, active, input.Now);
        var result = action(run);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        var played = result.Value.Run;
        var wallet = result.Value.DominoTurnsWon > 0
            ? TurnMath.Add(TurnMath.Regenerate(input.State.TurnWallet, input.Now), result.Value.DominoTurnsWon)
            : input.State.TurnWallet;
        var state = input.State with
        {
            TurnWallet = wallet,
            SideGames = SideGames.Upsert(input.State.SideGames, played),
        };
        return GameResult<MetaChange<SideGameActionResponse>>.Ok(new MetaChange<SideGameActionResponse>(
            state,
            new SideGameActionResponse(View(state, input.Active, played, active, game, input.Now), 0, result.Value.DominoTurnsWon, result.Value.Spawned)));
    }

    private static SideGameView View(
        PlayerState state,
        GameConfig active,
        SideGameRun run,
        SideGameEventDefinition item,
        SideGameDefinition game,
        DateTimeOffset now)
    {
        var merge = game.Merge!;
        return new SideGameView(
            item.Id,
            game.Id,
            item.Title,
            game.Kind,
            item.Theme,
            item.StartsAt,
            item.EndsAt,
            run.SideTurns,
            game.StartingSideTurns,
            game.SideTurnsPerDominoTurn,
            merge.Columns,
            merge.Rows,
            merge.SpawnPerAction,
            run.Cells,
            merge.MaxTier,
            run.HighestTier,
            run.Merges,
            run.Completed,
            SideGames.HasMove(run, game),
            run.DominoTurnsEarned,
            merge.TopTierBonus,
            merge.DominoTurnsByTier);
    }

    private static SideGameEventDefinition? Find(MetaInput input, string eventId) =>
        input.Active.SideGames?.Events.FirstOrDefault(e =>
            string.Equals(e.Id, eventId, StringComparison.Ordinal) && e.StartsAt <= input.Now && input.Now < e.EndsAt);

    private static SideGameDefinition? GameFor(MetaInput input, string eventId) =>
        Find(input, eventId) is { } active ? SideGames.FindGame(input.Active.SideGames, active.GameId) : null;
}

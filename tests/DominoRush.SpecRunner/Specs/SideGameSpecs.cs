using System.Text.Json.Nodes;
using DominoRush.Domain;

namespace DominoRush.SpecRunner;

internal static class SideGameSpecs
{
    private static readonly DateTimeOffset T0 = TestWorld.Epoch;

    private static SideGameDefinition Game(int spawnPerAction = 1) =>
        new(
            "merge-lab",
            "Merge Lab",
            SideGameKinds.Merge,
            10,
            1,
            new SideGameEarnRules(5, 20),
            new MergeGameRules(
                Columns: 3,
                Rows: 3,
                MaxTier: 4,
                SpawnPerAction: spawnPerAction,
                TurnsPerAction: 1,
                TopTierBonus: 50,
                DominoTurnsByTier: [0, 0, 1, 2, 5]));

    private static SideGameEventDefinition Event(string id, string gameId, DateTimeOffset starts, DateTimeOffset ends) =>
        new(id, gameId, "Merge Lab", starts, ends);

    private static SideGameRun Run(params int[] cells) =>
        new("event-1", "merge-lab", T0, 10, cells, 0, 0, 0, 0);

    [Spec("SIDE-01", "Side-game events are per game and a new run starts with the configured board and side turns")]
    public static void EventsAndStart()
    {
        var rules = new SideGamesRules(
            [Game()],
            [
                Event("event-1", "merge-lab", T0, T0.AddDays(2)),
                Event("event-2", "other-game", T0, T0.AddDays(3)),
            ]);

        Check.Equal(2, SideGames.ActiveEvents(rules, T0.AddHours(1)).Count, "both active events are listed");
        Check.Equal("event-1", SideGames.ActiveEvent(rules, "merge-lab", T0.AddHours(1))?.Id, "event for the game");
        Check.Equal(null, SideGames.ActiveEvent(rules, "merge-lab", T0.AddDays(2)), "half-open end");
        var game = SideGames.FindGame(rules, "merge-lab")!;
        var run = SideGames.StartRun(game, rules.Events[0], T0);
        Check.Equal(10, run.SideTurns, "starting side turns");
        Check.Equal(9, run.Cells.Count, "empty 3x3 board");
        Check.True(run.Cells.All(c => c == 0), "board starts empty");
    }

    [Spec("SIDE-02", "Spawn costs one side turn and fills the first empty cells up to the batch size")]
    public static void Spawn()
    {
        var game = Game(spawnPerAction: 2);
        var run = Run(0, 0, 0, 0, 0, 0, 0, 0, 0);
        var answer = Check.Ok(SideGames.Spawn(run, game), "spawn two");
        Check.Equal(9, answer.Run.SideTurns, "one action costs one turn");
        Check.Equal(2, answer.Spawned, "a batch of two");
        Check.Equal("1,1,0,0,0,0,0,0,0", string.Join(",", answer.Run.Cells), "first empty cells");
        Check.Equal(1, answer.Run.HighestTier, "highest tier is 1");

        var full = SideGames.Spawn(run with { Cells = Enumerable.Repeat(1, 9).ToArray() }, game);
        Check.Fails(full, GameErrorCode.LimitReached, "nothing spawned on a full board");
        Check.Equal(10, run.SideTurns, "a refused spawn spends nothing");
    }

    [Spec("SIDE-03", "Merge needs two equal pieces, pays the configured Domino turns and keeps the board deterministic")]
    public static void Merge()
    {
        var game = Game();
        var run = Run(1, 1, 0, 0, 0, 0, 0, 0, 0);
        var answer = Check.Ok(SideGames.Merge(run, game, 0, 1, T0), "merge two tier-1 pieces");
        Check.Equal("0,2,0,0,0,0,0,0,0", string.Join(",", answer.Run.Cells), "the merged piece lands in the drop cell");
        Check.Equal(10, answer.Run.SideTurns, "merges are free"); 
        Check.Equal(1, answer.DominoTurnsWon, "tier 2 pays 1");
        Check.Equal(2, answer.Run.HighestTier, "highest tier");
        Check.Equal(1, answer.Run.Merges, "one merge");

        Check.Fails(SideGames.Merge(run, game, 0, 2, T0), GameErrorCode.ValidationFailed, "different tiers");
        Check.Fails(SideGames.Merge(run, game, 0, 0, T0), GameErrorCode.ValidationFailed, "same cell");
        Check.Fails(SideGames.Spawn(run with { SideTurns = 0 }, game), GameErrorCode.NoTurnsAvailable, "no turns");
    }

    [Spec("SIDE-04", "The top tier pays its one-time bonus, completes the run and refuses further merges")]
    public static void TopTier()
    {
        var game = Game();
        var run = Run(3, 3, 0, 0, 0, 0, 0, 0, 0);
        var answer = Check.Ok(SideGames.Merge(run, game, 0, 1, T0), "merge into the top tier");
        Check.Equal(4, answer.Run.HighestTier, "top tier 4");
        Check.Equal(55, answer.DominoTurnsWon, "tier 4 reward plus the top bonus");
        Check.True(answer.TopTierReached, "top tier reached");
        Check.Equal(T0, answer.Run.CompletedAt, "completion timestamp");
        Check.Equal(55, answer.Run.DominoTurnsEarned, "earned total");

        var again = Run(4, 4, 0, 0, 0, 0, 0, 0, 0) with { CompletedAt = T0 };
        Check.Fails(SideGames.Merge(again, game, 0, 1, T0.AddDays(1)), GameErrorCode.SessionClosed, "completed run");
    }

    [Spec("SIDE-05", "Side turns from Domino play are capped per event and never reduce the wallet")]
    public static void EarnCap()
    {
        var game = Game();
        var run = Run(0, 0, 0, 0, 0, 0, 0, 0, 0) with { SideTurnsEarned = 18 };
        var once = SideGames.EarnFromTopple(run, game, qualifying: true);
        Check.Equal(20, once.SideTurnsEarned, "cap at 20");
        Check.Equal(12, once.SideTurns, "only the room is granted");
        var twice = SideGames.EarnFromTopple(once, game, qualifying: true);
        Check.Equal(12, twice.SideTurns, "a capped event stops granting");
        Check.Equal(10, SideGames.EarnFromTopple(run, game, qualifying: false).SideTurns, "a non-qualifying TOPPLE grants nothing");
    }

    [Spec("SIDE-06", "A merge board is full and dead only when no equal pair below the top tier exists")]
    public static void DeadBoard()
    {
        var game = Game();
        var wide = game with { Merge = game.Merge! with { MaxTier = 10, DominoTurnsByTier = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10] } };
        Check.True(SideGames.HasMove(Run(1, 1, 2, 0, 0, 0, 0, 0, 0), game), "an equal pair is a move");
        Check.False(SideGames.HasMove(Run(1, 2, 3, 4, 5, 6, 7, 8, 9), wide), "no equal pair");
        Check.False(SideGames.HasMove(Run(4, 4, 0, 0, 0, 0, 0, 0, 0), game), "top-tier pieces cannot merge");
    }

    [Spec("SIDE-07", "The side-game config section passes schema and semantic validation, and a bad reward table is refused")]
    public static void ConfigValidation()
    {
        const string valid = """
        {
          "events": [ { "id": "event-1", "gameId": "merge-lab", "title": "Merge Lab",
                        "startsAt": "2026-12-15T00:00:00Z", "endsAt": "2027-02-15T00:00:00Z" } ],
          "games": [ { "id": "merge-lab", "title": "Merge Lab", "kind": "Merge", "startingSideTurns": 10, "sideTurnsPerDominoTurn": 1,
                       "earn": { "sideTurnsPerQualifyingTopple": 5, "maxSideTurnsPerEvent": 500 },
                       "merge": { "columns": 5, "rows": 5, "maxTier": 13, "spawnPerAction": 1,
                                  "turnsPerAction": 1, "topTierBonus": 500,
                                  "dominoTurnsByTier": [0,0,1,1,2,3,5,8,13,21,34,55,89,144] } } ]
        }
        """;
        var report = ConfigCases.Validate(config => config["sideGames"] = JsonNode.Parse(valid));
        Check.True(report.IsValid, $"valid side games: {ConfigCases.Format(report.Issues)}");

        var bad = ConfigCases.Validate(config =>
        {
            var side = JsonNode.Parse(valid)!.AsObject();
            side["games"]!.AsArray()[0]!["merge"]!["dominoTurnsByTier"] = JsonNode.Parse("[0,1,2,3,4]");
            config["sideGames"] = side;
        });
        ConfigCases.ExpectIssue(bad, "sideGames.games[merge-lab].merge.dominoTurnsByTier", "wrong reward-table length");
    }

    [Spec("SIDE-08", "A merge event exchanges Domino turns, spawns pieces, pays Domino turns on a merge and persists the run")]
    public static async Task ExchangeAndPlay()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV14);
        world.Clock.Set(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
        const string eventId = "merge-lab-2026-12";

        var boot = await world.BootstrapAsync();
        var sideGames = boot.Meta!.SideGames!;
        Check.Equal(1, sideGames.Active.Count, "one active side game in bootstrap");
        Check.Equal(10, sideGames.Active[0].SideTurns, "starting side turns");

        var exchanged = Check.Ok(await world.Host.SideGames.ExchangeAsync(
            world.PlayerId, world.NextKey("sidegame"), world.State().Revision, eventId, 5, CancellationToken.None), "exchange five turns");
        Check.Equal(15, exchanged.SideGame.SideTurns, "five Domino turns become five side turns");
        Check.Equal(5, exchanged.SideTurnsGained, "gained side turns");
        Check.Equal(25, world.State().TurnWallet.Current, "Domino turns were spent");

        var spawned = Check.Ok(await world.Host.SideGames.SpawnAsync(
            world.PlayerId, world.NextKey("sidegame"), world.State().Revision, eventId, CancellationToken.None), "spawn a batch");
        Check.Equal(14, spawned.SideGame.SideTurns, "spawn costs one side turn");
        Check.Equal(1, spawned.Spawned, "one spark adds one item");
        Check.Equal(1, spawned.SideGame.Cells.Count(c => c == 1), "the configured batch was placed");

        var second = Check.Ok(await world.Host.SideGames.SpawnAsync(
            world.PlayerId, world.NextKey("sidegame"), world.State().Revision, eventId, CancellationToken.None), "spawn a second item");
        Check.Equal(13, second.SideGame.SideTurns, "a second spark costs one turn");

        var merged = Check.Ok(await world.Host.SideGames.MergeAsync(
            world.PlayerId, world.NextKey("sidegame"), world.State().Revision, eventId, 0, 1, CancellationToken.None), "merge two pieces");
        Check.Equal(0, merged.SideGame.Cells[0], "the source cell is empty");
        Check.Equal(2, merged.SideGame.Cells[1], "the drop cell holds tier 2");
        Check.Equal(1, merged.DominoTurnsWon, "tier 2 pays one Domino turn");
        Check.Equal(26, world.State().TurnWallet.Current, "Domino turns were credited");
        Check.Equal(eventId, world.State().SideGames.Find(eventId)!.EventId, "the run is persisted");
    }

    [Spec("SIDE-09", "A qualifying TOPPLE feeds the active side-game wallet; a non-qualifying one does not")]
    public static async Task ToppleFeedsSideTurns()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV14);
        world.Clock.Set(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
        const string eventId = "merge-lab-2026-12";

        await world.PlaceManyAsync(5);
        Check.Ok(await world.ToppleAsync(), "qualifying TOPPLE");
        Check.Equal(15, world.State().SideGames.Find(eventId)!.SideTurns, "starting 10 plus 5 from the TOPPLE");
        Check.Equal(5, world.State().SideGames.Find(eventId)!.SideTurnsEarned, "earned total");

        await world.PlaceManyAsync(3);
        Check.Ok(await world.ToppleAsync(), "short TOPPLE");
        Check.Equal(15, world.State().SideGames.Find(eventId)!.SideTurns, "a short TOPPLE grants no side turns");
    }
}

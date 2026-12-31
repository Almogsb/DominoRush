using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>
/// The build/topple core (master roadmap Phase 0 proof and Phase 1 schema): level codec and linter, placement
/// validation, deterministic chain solver, stone effects, stars and the replay hash. These specs are the server's
/// contract with the Unity client, so a change in event order or hash is a parity break, not a refactor.
/// </summary>
internal static class BuildSpecs
{
    private const string Seed = "seed-build-prototype";

    [Spec("BLD-01", "The shipped levels of all six worlds parse and pass the level linter")]
    public static void ShippedLevelsAreValid()
    {
        var files = Directory.GetFiles(LevelDirectory, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToList();
        Check.Equal(60, files.Count, "six worlds of ten levels");
        var worlds = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var level = BuildLevelCodec.Parse(File.ReadAllText(file));
            Check.Equal(BuildSchema.Version, level.SchemaVersion, $"{Path.GetFileName(file)} schema");
            Check.True(level.StoneBudget >= 1, $"{Path.GetFileName(file)} budget");
            var validation = BuildSolver.ValidateLevel(level);
            Check.True(validation.IsValid, $"{Path.GetFileName(file)} should be valid but got: {Describe(validation)}");
            worlds.TryGetValue(level.WorldId, out int count);
            worlds[level.WorldId] = count + 1;
            Check.Equal(count < 5 ? 1 : 2, level.Chapter, $"{Path.GetFileName(file)} chapter follows its position in the world");
        }

        Check.Equal(BuildWorlds.All.Count, worlds.Count, "every canonical world is installed");
        foreach (var world in BuildWorlds.All)
        {
            Check.True(worlds.TryGetValue(world.Id, out int installed) && installed == BuildWorlds.LevelsPerWorld, $"{world.Id} has {BuildWorlds.LevelsPerWorld} levels");
        }

        var first = Load("sunny-valley-01.json");
        Check.Equal("sv-01", first.LevelId, "first level id");
        Check.Equal(5, first.StoneBudget, "the proof level is a five-stone run");
        Check.Equal(5, first.Edges.Count, "the proof level has five slots");
        Check.True(first.StartNode is not null, "the proof level exposes a start");
    }

    [Spec("BLD-02", "A dangling edge, duplicate slot and unknown goal are level errors, never run outcomes")]
    public static void LevelLinterRejectsCorruption()
    {
        var level = Load("sunny-valley-01.json");

        var dangling = level with { Edges = [.. level.Edges.Take(4), new BuildEdge(4, "n4", "nope")] };
        ExpectError(dangling, "edge-node", "a dangling edge");

        var duplicate = level with { Edges = [.. level.Edges.Take(4), new BuildEdge(3, "n4", "n5")] };
        ExpectError(duplicate, "slot-duplicate", "a duplicate slot");

        var unknownGoal = level with { Goals = [new BuildStarGoal(1, "ReachTheMoon", 0)] };
        ExpectError(unknownGoal, "goal-kind", "an unknown goal");

        var overBudget = level with { StoneBudget = level.Limits.MaxPlacements + 1 };
        ExpectError(overBudget, "budget", "a budget above the cap");

        var unsupported = level with { SchemaVersion = 99 };
        ExpectError(unsupported, "schema", "an unsupported schema");
    }

    [Spec("BLD-03", "The same seed, level and placements resolve to the identical timeline and hash")]
    public static void ResolutionIsDeterministic()
    {
        var level = Load("sunny-valley-01.json");
        var placements = ProofPlacements();

        var first = BuildSolver.Resolve(level, placements, Seed, "run_a");
        var second = BuildSolver.Resolve(level, placements, Seed, "run_a");

        Check.Equal(BuildToppleResult.ToppledStatus, first.Status, "the proof run topples");
        Check.Equal(first.Hash, second.Hash, "the replay hash");
        Check.Equal(first.Score, second.Score, "the score");
        Check.Equal(first.Stars, second.Stars, "the stars");
        Check.Equal(first.Events.Count, second.Events.Count, "the event count");
        for (int i = 0; i < first.Events.Count; i++)
        {
            Check.Equal(first.Events[i], second.Events[i], $"event {i}");
        }

        Check.True(first.AllToppled, "every required stone toppled");
        Check.Equal(3, first.Stars, "the proof run reaches three stars");
        Check.Equal(2, first.Gems, "the Gem stone and the gem slot both pay");
        Check.Equal(first.Hash, BuildSolver.Hash(level, placements, Seed, first.Score, first.Stars, first.Status), "the stored hash reproduces");
    }

    [Spec("BLD-04", "A seed changes only Mystery amounts, never the event order or count")]
    public static void MysteryTieBreakIsSeededAndBounded()
    {
        var level = Load("sunny-valley-01.json") with
        {
            Inventory = new Dictionary<string, int>(StringComparer.Ordinal) { ["Mystery"] = 3 },
            Goals = [new BuildStarGoal(1, BuildGoalKinds.ToppleAll, 0)],
        };
        var placements = new List<BuildPlacement>
        {
            new(0, BuildStones.Mystery),
            new(1, BuildStones.Mystery),
            new(2, BuildStones.Mystery),
        };

        var alpha = BuildSolver.Resolve(level, placements, "alpha", "run");
        var beta = BuildSolver.Resolve(level, placements, "beta", "run");
        Check.Equal(alpha.Events.Count, beta.Events.Count, "the event count never depends on the seed");
        var alphaOutcomes = alpha.Events.Where(e => e.Effect.StartsWith("mystery", StringComparison.Ordinal)).ToList();
        var betaOutcomes = beta.Events.Where(e => e.Effect.StartsWith("mystery", StringComparison.Ordinal)).ToList();
        Check.Equal(3, alphaOutcomes.Count, "exactly one bonus per Mystery stone");
        Check.Equal(alphaOutcomes.Count, betaOutcomes.Count, "the outcome count never depends on the seed");
        for (int i = 0; i < alphaOutcomes.Count; i++)
        {
            Check.Equal(alphaOutcomes[i].Slot, betaOutcomes[i].Slot, $"outcome {i} slot");
            Check.Equal(alphaOutcomes[i].TimeMs, betaOutcomes[i].TimeMs, $"outcome {i} time");
        }

        Check.False(string.Equals(alpha.Hash, beta.Hash, StringComparison.Ordinal), "different seeds bind different hashes");
    }

    [Spec("BLD-05", "A gap stalls the chain unless a Wild bridges it")]
    public static void WildBridgesOneGap()
    {
        var level = Load("sunny-valley-01.json");

        var stalled = BuildSolver.Resolve(level, [new BuildPlacement(0, BuildStones.Gold)], Seed, "run");
        Check.Equal(BuildToppleResult.StalledStatus, stalled.Status, "a gap stalls");
        Check.Equal("gap", stalled.Stalls.Single().Reason, "the stall reason");
        Check.Equal(0, stalled.Stars, "a stalled run pays no star");

        var bridged = BuildSolver.Resolve(
            level,
            [new(0, BuildStones.Wild), new(2, BuildStones.Gem), new(3, BuildStones.Fire), new(4, BuildStones.Gold)],
            Seed,
            "run");
        Check.Equal(BuildToppleResult.ToppledStatus, bridged.Status, "a Wild crosses the gap");
        Check.Equal(1, bridged.BridgesUsed, "one bridge was spent");
        Check.True(bridged.Events.Any(e => e.Effect == BuildSolver.BridgeEffect), "the timeline shows the bridge");
    }

    [Spec("BLD-06", "A gate needs a Key and consumes it")]
    public static void KeyOpensOneGate()
    {
        var level = GatedLevel();
        var blocked = BuildSolver.Resolve(level, Five(BuildStones.Gold), Seed, "run");
        Check.Equal("gate-locked", blocked.Stalls.Single().Reason, "a gate without a Key stalls");

        var unlocked = BuildSolver.Resolve(level, [new(0, BuildStones.Key), new(1, BuildStones.Gold), new(2, BuildStones.Gold), new(3, BuildStones.Gold), new(4, BuildStones.Gold)], Seed, "run");
        Check.Equal(BuildToppleResult.ToppledStatus, unlocked.Status, "the Key opens the gate");
        Check.True(unlocked.Events.Any(e => e.Effect == BuildSolver.KeyEffect), "the timeline shows the unlock");
    }

    [Spec("BLD-07", "A hazard stalls the chain unless a Shield absorbs it")]
    public static void ShieldAbsorbsOneHazard()
    {
        var level = LinearLevel(hazardSlot: 1);
        var blocked = BuildSolver.Resolve(level, Five(BuildStones.Gold), Seed, "run");
        Check.Equal("hazard", blocked.Stalls.Single().Reason, "an unshielded hazard stalls");

        var shielded = BuildSolver.Resolve(
            level,
            [new(0, BuildStones.Shield), new(1, BuildStones.Gold), new(2, BuildStones.Gold), new(3, BuildStones.Gold), new(4, BuildStones.Gold)],
            Seed,
            "run");
        Check.Equal(BuildToppleResult.ToppledStatus, shielded.Status, "the Shield absorbs the hazard");
        Check.True(shielded.Events.Any(e => e.Effect == BuildSolver.ShieldEffect), "the timeline shows the absorb");
    }

    [Spec("BLD-08", "A Bouncer redirects the chain into a branch; without it the main path runs")]
    public static void BouncerTakesTheBranch()
    {
        var level = Load("sunny-valley-02-branch.json");

        var main = BuildSolver.Resolve(
            level,
            [new(0, BuildStones.Gold), new(1, BuildStones.Gold), new(2, BuildStones.Gold), new(3, BuildStones.Gold)],
            Seed,
            "run");
        Check.Equal(BuildToppleResult.ToppledStatus, main.Status, "the main path completes");
        Check.False(main.Events.Any(e => e.Slot >= 4), "the main path never enters the branch");

        var branch = BuildSolver.Resolve(
            level,
            [new(0, BuildStones.Gold), new(1, BuildStones.Bouncer), new(4, BuildStones.Gem), new(5, BuildStones.Gold)],
            Seed,
            "run");
        Check.Equal(BuildToppleResult.ToppledStatus, branch.Status, "the branch completes");
        Check.True(branch.Events.Any(e => e.Slot == 4 && e.Direction == BuildPlacement.Branch), "the branch edge is replayed");
        Check.Equal(2, branch.Gems, "the branch gem and the Gem stone are both collected");
    }

    [Spec("BLD-09", "Fire ignites the next stones and Chain replays the previous ones")]
    public static void FireAndChainAreOrderedEffects()
    {
        var level = LinearLevel();
        var fire = BuildSolver.Resolve(
            level,
            [new(0, BuildStones.Gold), new(1, BuildStones.Fire), new(2, BuildStones.Gold), new(3, BuildStones.Gold), new(4, BuildStones.Gold)],
            Seed,
            "run");
        Check.Equal(2, fire.Events.Count(e => e.Effect == BuildSolver.FireEffect), "Fire ignites at most two stones");
        Check.True(fire.Events.Any(e => e.Effect == "fire-burst"), "the burst beat is recorded");

        var chain = BuildSolver.Resolve(
            level,
            [new(0, BuildStones.Gold), new(1, BuildStones.Gold), new(2, BuildStones.Gold), new(3, BuildStones.Chain), new(4, BuildStones.Gold)],
            Seed,
            "run");
        Check.Equal(3, chain.Events.Count(e => e.Effect == BuildSolver.ChainEffect), "Chain replays the previous three stones");
        Check.Equal(3, chain.Replays, "the replay count is reported");
        Check.True(chain.Events.Where(e => e.Effect == BuildSolver.ChainEffect).All(e => e.Slot < 3), "only previous stones replay");
    }

    [Spec("BLD-10", "Stars count in order: a higher goal never pays without the lower ones")]
    public static void StarsAreMonotonic()
    {
        var level = Load("sunny-valley-01.json");

        var none = BuildSolver.Resolve(level, [new BuildPlacement(0, BuildStones.Gold)], Seed, "run");
        Check.Equal(0, none.Stars, "a stalled run never earns a star");

        var proof = BuildSolver.Resolve(level, ProofPlacements(), Seed, "run");
        Check.Equal(3, proof.Stars, "the full proof run earns all three");

        var scoreOnly = level with
        {
            Goals = [new(1, BuildGoalKinds.ToppleAll, 0), new(2, BuildGoalKinds.ScoreAtLeast, 10_000), new(3, BuildGoalKinds.GemsAtLeast, 1)],
        };
        var capped = BuildSolver.Resolve(scoreOnly, ProofPlacements(), Seed, "run");
        Check.Equal(1, capped.Stars, "a failed second goal blocks the third");
    }

    [Spec("BLD-11", "Placement validation rejects duplicate slots, unknown stones, inventory overruns and a stale budget")]
    public static void PlacementValidationIsServerSide()
    {
        var level = Load("sunny-valley-01.json");

        var duplicate = BuildSolver.ValidateRun(level, [new(0, BuildStones.Gold), new(0, BuildStones.Gold)]);
        Check.True(duplicate.Errors.Any(e => e.Code == "slot-duplicate"), "a duplicate slot is rejected");

        var unknown = BuildSolver.ValidateRun(level, [new(0, "Diamond")]);
        Check.True(unknown.Errors.Any(e => e.Code == "stone"), "an unknown stone is rejected");

        var missing = BuildSolver.ValidateRun(level, [new(99, BuildStones.Gold)]);
        Check.True(missing.Errors.Any(e => e.Code == "slot"), "a slot outside the level is rejected");

        var overrun = BuildSolver.ValidateRun(level, [new(0, BuildStones.Gold), new(1, BuildStones.Gold), new(2, BuildStones.Gold)]);
        Check.True(overrun.Errors.Any(e => e.Code == "inventory"), "more Gold than granted is rejected");

        var budget = BuildSolver.ValidateRun(level, Enumerable.Range(0, 6).Select(i => new BuildPlacement(i, BuildStones.Gold)).ToList());
        Check.True(budget.Errors.Any(e => e.Code == "budget"), "more stones than the budget is rejected");

        var empty = BuildSolver.Resolve(level, [], Seed, "run");
        Check.Equal(BuildToppleResult.RejectedStatus, empty.Status, "an empty build is rejected");
        Check.Empty(empty.Events, "a rejected run has no timeline");
    }

    [Spec("BLD-12", "The replay hash changes with a stone and the rejected result is hash-bound too")]
    public static void HashBindsPlacementsAndOutcome()
    {
        var level = Load("sunny-valley-01.json");
        var original = ProofPlacements();
        var changed = original.Select(p => p.Slot switch
        {
            0 => p with { StoneId = BuildStones.Wild },
            4 => p with { StoneId = BuildStones.Gold },
            _ => p,
        }).ToList();

        var first = BuildSolver.Resolve(level, original, Seed, "run");
        var second = BuildSolver.Resolve(level, changed, Seed, "run");
        Check.NotEqual(first.Hash, second.Hash, "a different placement changes the hash");
        Check.Equal(second.Hash, BuildSolver.Hash(level, changed, Seed, second.Score, second.Stars, second.Status), "the changed hash reproduces");

        var rejected = BuildSolver.Resolve(level, [new(99, BuildStones.Gold)], Seed, "run");
        Check.Equal(BuildToppleResult.RejectedStatus, rejected.Status, "the run is rejected");
        Check.False(string.IsNullOrEmpty(rejected.Hash), "a rejected run still carries an audit hash");
    }

    [Spec("BLD-13", "The event cap cuts the timeline deterministically and reports a stall")]
    public static void CapsStopTheTimeline()
    {
        var level = Load("sunny-valley-01.json") with { Limits = new BuildLimits(MaxEvents: 3, MaxActivations: 64, MaxPlacements: 64) };
        var run = BuildSolver.Resolve(level, ProofPlacements(), Seed, "run");
        Check.Equal("cap", run.Stalls.Single().Reason, "the cap stalls the chain");
        Check.True(run.Events.Count <= 3, "the timeline never exceeds the event cap");

        var again = BuildSolver.Resolve(level, ProofPlacements(), Seed, "run");
        Check.Equal(run.Hash, again.Hash, "a capped run is still deterministic");
        Check.Equal(run.Events.Count, again.Events.Count, "a capped run keeps the same event count");
    }

    [Spec("BLD-14", "The codec rejects malformed documents instead of guessing a level")]
    public static void CodecRejectsMalformedDocuments()
    {
        Check.Throws<FormatException>(() => BuildLevelCodec.Parse(""), "empty input");
        Check.Throws<FormatException>(() => BuildLevelCodec.Parse("{"), "broken JSON");
        Check.Throws<FormatException>(() => BuildLevelCodec.Parse("[]"), "a non-object root");
        Check.Throws<FormatException>(() => BuildLevelCodec.Parse("{\"schemaVersion\":1}"), "missing arrays");

        var level = File.ReadAllText(Path.Combine(LevelDirectory, "sunny-valley-01.json"));
        var parsed = BuildLevelCodec.Parse(level);
        Check.Equal("sv-01", parsed.LevelId, "the codec keeps the level id");
        Check.Equal(2, parsed.Inventory["Gold"], "the codec keeps the inventory");
        Check.Equal(1, parsed.GemSlots.Single(), "the codec keeps the gem slot");
    }

    [Spec("BLD-15", "The golden build parity vector reproduces byte-for-byte from the recorded seed and placements")]
    public static void GoldenParityVector()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "2.0-build-parity.json")));
        var root = document.RootElement;
        Check.Equal(BuildSchema.Version, root.GetProperty("schemaVersion").GetInt32(), "the fixture schema");
        var level = Load("sunny-valley-01.json");
        Check.Equal(root.GetProperty("levelId").GetString(), level.LevelId, "the fixture level");
        Check.Equal(root.GetProperty("levelVersion").GetInt32(), level.LevelVersion, "the fixture level version");
        string seed = root.GetProperty("seed").GetString()!;

        var placements = root.GetProperty("placements").EnumerateArray()
            .Select(p => new BuildPlacement(
                p.GetProperty("slot").GetInt32(),
                p.GetProperty("stone").GetString()!,
                p.GetProperty("orientation").GetString()!))
            .ToList();
        var result = BuildSolver.Resolve(level, placements, seed, "run_parity");
        var expected = root.GetProperty("expected");

        Check.Equal(expected.GetProperty("status").GetString(), result.Status, "the fixture status");
        Check.Equal(expected.GetProperty("score").GetInt32(), result.Score, "the fixture score");
        Check.Equal(expected.GetProperty("stars").GetInt32(), result.Stars, "the fixture stars");
        Check.Equal(expected.GetProperty("gems").GetInt32(), result.Gems, "the fixture gems");
        Check.Equal(expected.GetProperty("allToppled").GetBoolean(), result.AllToppled, "the fixture allToppled");
        Check.Equal(expected.GetProperty("bridgesUsed").GetInt32(), result.BridgesUsed, "the fixture bridges");
        Check.Equal(expected.GetProperty("replays").GetInt32(), result.Replays, "the fixture replays");
        Check.Equal(expected.GetProperty("hash").GetString(), result.Hash, "the fixture hash");

        var events = expected.GetProperty("events").EnumerateArray().ToList();
        Check.Equal(events.Count, result.Events.Count, "the fixture event count");
        for (int i = 0; i < events.Count; i++)
        {
            var e = events[i];
            var actual = result.Events[i];
            Check.Equal(e.GetProperty("sequence").GetInt32(), actual.Sequence, $"event {i} sequence");
            Check.Equal(e.GetProperty("nodeId").GetString(), actual.NodeId, $"event {i} node");
            Check.Equal(e.GetProperty("slot").GetInt32(), actual.Slot, $"event {i} slot");
            Check.Equal(e.GetProperty("timeMs").GetInt32(), actual.TimeMs, $"event {i} time");
            Check.Equal(e.GetProperty("direction").GetString(), actual.Direction, $"event {i} direction");
            Check.Equal(e.GetProperty("impulse").GetInt32(), actual.Impulse, $"event {i} impulse");
            Check.Equal(e.GetProperty("effect").GetString(), actual.Effect, $"event {i} effect");
            Check.Equal(e.GetProperty("scoreDelta").GetInt32(), actual.ScoreDelta, $"event {i} score delta");
        }
    }

    [Spec("BLD-16", "500 random valid runs keep the solver invariants: ordered events, caps, one stall and a stable hash")]
    public static void SolverFuzzInvariants()
    {
        var level = FuzzLevel();
        var random = new Random(20261217);
        var stones = BuildStones.All.Select(s => s.Id).ToArray();

        for (int run = 0; run < 500; run++)
        {
            int count = 1 + random.Next(level.StoneBudget);
            var slots = Enumerable.Range(0, level.StoneBudget).OrderBy(_ => random.Next()).Take(count).ToList();
            var placements = slots
                .Select(slot => new BuildPlacement(slot, stones[random.Next(stones.Length)]))
                .ToList();

            var first = BuildSolver.Resolve(level, placements, CreateSeed(run), $"run_{run}");
            Check.False(string.Equals(first.Status, BuildToppleResult.RejectedStatus, StringComparison.Ordinal), $"run {run} should be valid: {Describe(first.Validation)}");
            Check.Equal(placements.Count, first.Placements.Count, $"run {run} placements");
            Check.True(first.Events.Count <= level.Limits.MaxEvents, $"run {run} event cap");
            for (int i = 0; i < first.Events.Count; i++)
            {
                Check.Equal(i, first.Events[i].Sequence, $"run {run} event {i} sequence");
            }

            Check.Equal(first.Hash, BuildSolver.Hash(level, placements, CreateSeed(run), first.Score, first.Stars, first.Status), $"run {run} hash reproduces");
            if (string.Equals(first.Status, BuildToppleResult.ToppledStatus, StringComparison.Ordinal))
            {
                Check.True(first.AllToppled, $"run {run} toppled means all toppled");
                Check.True(first.Stars >= 1, $"run {run} toppled pays the first star");
                Check.Empty(first.Stalls, $"run {run} toppled has no stall");
            }
            else
            {
                Check.Equal(BuildToppleResult.StalledStatus, first.Status, $"run {run} status");
                Check.Equal(1, first.Stalls.Count, $"run {run} one stall");
            }

            var second = BuildSolver.Resolve(level, placements, CreateSeed(run), $"run_{run}");
            Check.Equal(first.Hash, second.Hash, $"run {run} repeat hash");
            Check.Equal(first.Score, second.Score, $"run {run} repeat score");
            Check.Equal(first.Events.Count, second.Events.Count, $"run {run} repeat events");
        }
    }

    [Spec("BLD-17", "Every level file on disk parses, lints and has a unique id and version")]
    public static void AllLevelFilesLint()
    {
        var files = Directory.GetFiles(LevelDirectory, "*.json");
        Check.Equal(60, files.Length, "sixty shipped levels are installed");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var level = BuildLevelCodec.Parse(File.ReadAllText(file));
            var validation = BuildSolver.ValidateLevel(level);
            Check.True(validation.IsValid, $"{Path.GetFileName(file)} should be valid but got: {Describe(validation)}");
            Check.True(ids.Add(level.LevelId), $"{Path.GetFileName(file)} duplicates level id {level.LevelId}");
            Check.True(level.LevelVersion >= 1, $"{Path.GetFileName(file)} level version");
        }
    }

    [Spec("BLD-18", "Each shipped level has an authored solution that reaches three stars")]
    public static void ShippedLevelsAreCompletable()
    {
        var first = BuildSolver.Resolve(Load("sunny-valley-01.json"), ProofPlacements(), Seed, "run");
        Check.Equal(BuildToppleResult.ToppledStatus, first.Status, "sv-01 topples");
        Check.Equal(3, first.Stars, "sv-01 reaches three stars");

        var branch = BuildSolver.Resolve(
            Load("sunny-valley-02-branch.json"),
            [new(0, BuildStones.Gold), new(1, BuildStones.Bouncer), new(4, BuildStones.Gem), new(5, BuildStones.Gold)],
            Seed,
            "run");
        Check.Equal(BuildToppleResult.ToppledStatus, branch.Status, "sv-02 topples");
        Check.Equal(3, branch.Stars, "sv-02 reaches three stars on its branch");

        var locked = BuildSolver.Resolve(
            Load("sunny-valley-03-locked-mill.json"),
            [new(0, BuildStones.Gold), new(1, BuildStones.Key), new(2, BuildStones.Gold), new(3, BuildStones.Shield), new(4, BuildStones.Gem), new(5, BuildStones.Gold)],
            Seed,
            "run");
        Check.Equal(BuildToppleResult.ToppledStatus, locked.Status, "sv-03 topples through its gate and hazard");
        Check.Equal(3, locked.Stars, "sv-03 reaches three stars");

        var echo = BuildSolver.Resolve(
            Load("sunny-valley-04-echo-hall.json"),
            [new(0, BuildStones.Gold), new(1, BuildStones.Chain), new(2, BuildStones.Gold), new(3, BuildStones.Fire), new(4, BuildStones.Mystery), new(5, BuildStones.Gem)],
            Seed,
            "run");
        Check.Equal(BuildToppleResult.ToppledStatus, echo.Status, "sv-04 topples");
        Check.Equal(3, echo.Stars, "sv-04 reaches three stars whatever the Mystery seed");

        var iron = BuildSolver.Resolve(
            Load("sunny-valley-05-iron-bridge.json"),
            [new(0, BuildStones.Heavy), new(1, BuildStones.Wild), new(3, BuildStones.Gem), new(4, BuildStones.Gold)],
            Seed,
            "run");
        Check.Equal(BuildToppleResult.ToppledStatus, iron.Status, "sv-05 bridges its gap with a Wild");
        Check.Equal(3, iron.Stars, "sv-05 reaches three stars");

        var shipped = new List<string>
        {
            BuildStones.Gold, BuildStones.Gem, BuildStones.Fire, BuildStones.Wild,
            BuildStones.Gold, BuildStones.Bouncer, BuildStones.Gem,
            BuildStones.Gold, BuildStones.Key, BuildStones.Shield, BuildStones.Gem,
            BuildStones.Chain, BuildStones.Mystery,
            BuildStones.Heavy,
        }.ToHashSet(StringComparer.Ordinal);
        Check.Equal(BuildStones.All.Count, shipped.Count, "the authored solutions use all ten approved stones");
    }

    [Spec("BLD-19", "The world and level reads serve installed content and refuse an unknown level")]
    public static async Task BuildReadApi()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        var (worldStatus, worldBody, _) = await server.SendAsync(() => server.Client.GetAsync("/api/v1/build/world"));
        Check.Equal(200, worldStatus, "world read");
        var worlds = JsonNode.Parse(worldBody)!["worlds"]!.AsArray();
        Check.Equal(6, worlds.Count, "six installed worlds");
        Check.Equal(string.Join(",", BuildWorlds.All.Select(w => w.Id)), string.Join(",", worlds.Select(w => w!["worldId"]!.GetValue<string>())), "the worlds are served in canonical order");
        Check.Equal("sunny-valley", worlds[0]!["worldId"]!.GetValue<string>(), "the world id");
        Check.Equal(10, worlds[0]!["levels"]!.AsArray().Count, "ten installed levels in the first world");
        Check.Equal(60, worlds.Sum(w => w!["levels"]!.AsArray().Count), "sixty installed levels in total");

        var (levelStatus, levelBody, _) = await server.SendAsync(() => server.Client.GetAsync("/api/v1/build/levels/sv-01"));
        Check.Equal(200, levelStatus, "level read");
        var level = JsonNode.Parse(levelBody)!;
        Check.Equal("sv-01", level["levelId"]!.GetValue<string>(), "the level id");
        Check.Equal(5, level["stoneBudget"]!.GetValue<int>(), "the level budget");
        Check.Equal(3, level["goals"]!.AsArray().Count, "the star goals");

        var (missingStatus, _, _) = await server.SendAsync(() => server.Client.GetAsync("/api/v1/build/levels/unknown-99"));
        Check.Equal(404, missingStatus, "an unknown level is 404");

        var (invalidStatus, _, _) = await server.SendAsync(() => server.Client.GetAsync("/api/v1/build/levels/bad%20id"));
        Check.Equal(400, invalidStatus, "a malformed level id is 400");

        var (redirectStatus, _, redirect) = await server.SendAsync(() => server.Client.GetAsync("/preview"));
        Check.Equal(302, redirectStatus, "the friendly preview route redirects");
        Check.Equal("/preview.html", redirect.Headers.Location!.OriginalString, "the redirect target");

        var (previewStatus, previewBody, preview) = await server.SendAsync(() => server.Client.GetAsync("/preview.html"));
        Check.Equal(200, previewStatus, "the preview page is served");
        Check.True(preview.Content.Headers.ContentType!.MediaType == "text/html", "the preview is HTML");
        Check.True(preview.Headers.CacheControl!.NoCache, "the preview page is never cached");
        Check.True(preview.Headers.TryGetValues("Content-Security-Policy", out var csp) && csp.All(v => !v.Contains("unsafe-inline", StringComparison.Ordinal)), "the preview keeps the self-only CSP without unsafe-inline");
        Check.False(previewBody.Contains("<script>", StringComparison.Ordinal) || previewBody.Contains(" style=\"", StringComparison.Ordinal), "the preview has no inline script or style");
        Check.True(previewBody.Contains("/css/preview.css", StringComparison.Ordinal) && previewBody.Contains("/js/preview.js", StringComparison.Ordinal), "the preview loads its own assets");

        var (cssStatus, _, _) = await server.SendAsync(() => server.Client.GetAsync("/css/preview.css"));
        Check.Equal(200, cssStatus, "the preview CSS is served");
        var (jsStatus, _, _) = await server.SendAsync(() => server.Client.GetAsync("/js/preview.js"));
        Check.Equal(200, jsStatus, "the preview JS is served");
    }

    [Spec("BLD-20", "A server-owned build places, commits once, replays the same hash and remembers the stars")]
    public static async Task BuildCommitOverHttp()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        long revision = 0;
        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold),
            (1, BuildStones.Gem),
            (2, BuildStones.Gold),
            (3, BuildStones.Fire),
            (4, BuildStones.Wild),
        };

        for (int i = 0; i < proof.Length; i++)
        {
            var (status, body) = await PostJsonAsync(server, "/api/v1/build/place", $"place-key-{i:D4}", PlaceJson(revision, proof[i].Slot, proof[i].Stone));
            Check.Equal(200, status, $"place {i}: {body}");
            var view = JsonNode.Parse(body)!;
            revision = view["revision"]!.GetValue<long>();
            Check.Equal(i + 1L, revision, "the revision advances by one per placement");
            Check.Equal(i + 1, view["placements"]!.AsArray().Count, "the session holds every placement");
        }

        var (toppleStatus, toppleBody) = await PostJsonAsync(server, "/api/v1/build/topple", "topple-key-0001", ToppleJson(revision));
        Check.Equal(200, toppleStatus, "topple: " + toppleBody);
        var topple = JsonNode.Parse(toppleBody)!;
        Check.Equal("toppled", topple["result"]!["status"]!.GetValue<string>(), "the run topples");
        Check.Equal(3, topple["result"]!["stars"]!.GetValue<int>(), "the proof run earns three stars");
        Check.Equal(3, topple["bestStars"]!.GetValue<int>(), "best stars are committed");
        string runId = topple["result"]!["runId"]!.GetValue<string>();
        string hash = topple["result"]!["hash"]!.GetValue<string>();

        var (replayStatus, replayBody, _) = await server.SendAsync(() => server.Client.GetAsync($"/api/v1/build/replay/{runId}"));
        Check.Equal(200, replayStatus, "replay: " + replayBody);
        var replay = JsonNode.Parse(replayBody)!;
        Check.Equal(hash, replay["hash"]!.GetValue<string>(), "the replay hash matches the commit");

        var (worldStatus, worldBody, _) = await server.SendAsync(() => server.Client.GetAsync("/api/v1/build/world"));
        Check.Equal(200, worldStatus, "world read");
        var summary = JsonNode.Parse(worldBody)!["worlds"]![0]!["levels"]!.AsArray().Single(l => l!["levelId"]!.GetValue<string>() == "sv-01")!;
        Check.Equal(3, summary["stars"]!.GetValue<int>(), "the world map shows the committed stars");

        var (retryStatus, retryBody) = await PostJsonAsync(server, "/api/v1/build/topple", "topple-key-0001", ToppleJson(revision));
        Check.Equal(200, retryStatus, "an idempotent retry: " + retryBody);
        Check.Equal(runId, JsonNode.Parse(retryBody)!["result"]!["runId"]!.GetValue<string>(), "the retry returns the same run");

        var (nextStatus, nextBody) = await PostJsonAsync(server, "/api/v1/build/place", "place-key-next", PlaceJson(0, 0, BuildStones.Gold));
        Check.Equal(200, nextStatus, "a new build starts after a commit: " + nextBody);
        Check.Equal(1L, JsonNode.Parse(nextBody)!["revision"]!.GetValue<long>(), "the new session starts at revision 1");
    }

    [Spec("BLD-21", "Build intents are revision checked, idempotent, inventory bound and refuse a missing session")]
    public static async Task BuildNegativeCases()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        var (unknownStatus, _) = await PostJsonAsync(server, "/api/v1/build/place", "place-key-0001", "{\"expectedRevision\":0,\"levelId\":\"nope-99\",\"slot\":0,\"stoneId\":\"Gold\",\"orientation\":\"forward\"}");
        Check.Equal(404, unknownStatus, "an unknown level is 404");

        var (firstStatus, firstBody) = await PostJsonAsync(server, "/api/v1/build/place", "place-key-0002", PlaceJson(0, 0, BuildStones.Gold));
        Check.Equal(200, firstStatus, "the first placement: " + firstBody);

        var (staleStatus, _) = await PostJsonAsync(server, "/api/v1/build/place", "place-key-0003", PlaceJson(0, 1, BuildStones.Gold));
        Check.Equal(409, staleStatus, "a stale expectedRevision is 409");

        var (conflictStatus, _) = await PostJsonAsync(server, "/api/v1/build/place", "place-key-0002", PlaceJson(0, 2, BuildStones.Gem));
        Check.Equal(409, conflictStatus, "the same key with another payload is 409");

        var (overrunStatus, overrunBody) = await PlaceManyAsync(server, 1, [BuildStones.Gold, BuildStones.Gold, BuildStones.Gold]);
        Check.Equal(400, overrunStatus, "three Gold stones exceed the inventory: " + overrunBody);

        var (sessionStatus, sessionBody, _) = await server.SendAsync(() => server.Client.GetAsync("/api/v1/build/session/sv-01"));
        Check.Equal(200, sessionStatus, "session read: " + sessionBody);
        long currentRevision = JsonNode.Parse(sessionBody)!["revision"]!.GetValue<long>();
        var (removeOne, removeOneBody) = await PostJsonAsync(server, "/api/v1/build/place", "place-key-remove-0", $"{{\"expectedRevision\":{currentRevision},\"levelId\":\"sv-01\",\"slot\":0,\"remove\":true}}");
        Check.Equal(200, removeOne, "removing the first stone: " + removeOneBody);
        long removeRevision = JsonNode.Parse(removeOneBody)!["revision"]!.GetValue<long>();
        var (removeTwo, removeTwoBody) = await PostJsonAsync(server, "/api/v1/build/place", "place-key-remove-1", $"{{\"expectedRevision\":{removeRevision},\"levelId\":\"sv-01\",\"slot\":1,\"remove\":true}}");
        Check.Equal(200, removeTwo, "removing the second stone: " + removeTwoBody);
        Check.Empty(JsonNode.Parse(removeTwoBody)!["placements"]!.AsArray(), "the removed placements are gone");

        using var fresh = TestWorld.Create(start: false);
        await using var freshServer = await TestServer.StartAsync(fresh);
        var (noSessionStatus, _) = await PostJsonAsync(freshServer, "/api/v1/build/topple", "topple-key-empty", ToppleJson(0));
        Check.Equal(400, noSessionStatus, "a topple without a placed session is refused");

        var (missingStatus, _, _) = await server.SendAsync(() => server.Client.GetAsync("/api/v1/build/replay/run_missing"));
        Check.Equal(404, missingStatus, "an unknown replay is 404");

        var (malformedStatus, _, _) = await server.SendAsync(() => server.Client.GetAsync("/api/v1/build/replay/bad%20id"));
        Check.Equal(400, malformedStatus, "a malformed run id is 400");
    }

    [Spec("BLD-22", "A tampered committed run is refused instead of replayed")]
    public static async Task TamperedBuildRunIsRefused()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        long revision = 0;
        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold),
            (1, BuildStones.Gem),
            (2, BuildStones.Gold),
            (3, BuildStones.Fire),
            (4, BuildStones.Wild),
        };
        for (int i = 0; i < proof.Length; i++)
        {
            var (status, body) = await PostJsonAsync(server, "/api/v1/build/place", $"tamper-place-{i:D4}", PlaceJson(revision, proof[i].Slot, proof[i].Stone));
            Check.Equal(200, status, $"place {i}: {body}");
            revision = JsonNode.Parse(body)!["revision"]!.GetValue<long>();
        }

        var (toppleStatus, toppleBody) = await PostJsonAsync(server, "/api/v1/build/topple", "tamper-topple", ToppleJson(revision));
        Check.Equal(200, toppleStatus, "topple: " + toppleBody);
        string runId = JsonNode.Parse(toppleBody)!["result"]!["runId"]!.GetValue<string>();

        string path = Directory.GetFiles(world.DataDirectory, runId + ".json", SearchOption.AllDirectories).SingleOrDefault()
            ?? throw new InvalidOperationException($"the committed run {runId} is not stored: {string.Join(", ", Directory.GetFiles(world.DataDirectory, "*.json", SearchOption.AllDirectories).Select(Path.GetFileName))}");
        Check.True(File.Exists(path), "the committed run is stored under the player");
        var run = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        run["result"]!["events"]![0]!["scoreDelta"] = 999;
        File.WriteAllText(path, run.ToJsonString());

        var (replayStatus, replayBody, _) = await server.SendAsync(() => server.Client.GetAsync($"/api/v1/build/replay/{runId}"));
        Check.Equal(500, replayStatus, "a tampered run is an integrity failure, not a replay: " + replayBody);
        Check.False(replayBody.Contains("\"status\":\"toppled\"", StringComparison.Ordinal), "the tampered outcome is not served");
    }

    [Spec("BLD-23", "A build session, its committed run and its stars survive a restart")]
    public static async Task BuildStateSurvivesRestart()
    {
        using var world = TestWorld.Create(start: true);
        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold),
            (1, BuildStones.Gem),
            (2, BuildStones.Gold),
            (3, BuildStones.Fire),
            (4, BuildStones.Wild),
        };
        long revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            var placed = await world.Host.Build.PlaceAsync(
                world.PlayerId,
                new BuildPlaceCommand($"restart-place-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None);
            revision = Check.Ok(placed, $"placement {i}").Revision;
        }

        Check.Equal(5L, revision, "five placements");

        world.Restart();
        var session = await world.Host.Build.SessionAsync(world.PlayerId, "sv-01", CancellationToken.None);
        var resumed = Check.Ok(session, "session after restart");
        Check.Equal(5L, resumed.Revision, "the revision survives");
        Check.Equal(5, resumed.Placements.Count, "every placement survives");

        var topple = await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("restart-topple-0001", 5, "sv-01"), CancellationToken.None);
        var committed = Check.Ok(topple, "topple");
        Check.Equal(3, committed.Result.Stars, "the proof run earns three stars");
        string runId = committed.Result.RunId;

        world.Restart();
        var replay = await world.Host.Build.ReplayAsync(world.PlayerId, runId, CancellationToken.None);
        Check.Equal(committed.Result.Hash, Check.Ok(replay, "replay after restart").Hash, "the committed run survives");
        var progress = await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None);
        var level = Check.Ok(progress, "world").Worlds.Single(w => w.WorldId == "sunny-valley").Levels.Single(l => l.LevelId == "sv-01");
        Check.Equal(3, level.Stars, "the stars survive");

        // The process dies after the stars are saved and before the session file is deleted.
        async Task PlaceOneAsync(string key) =>
            Check.Ok(await world.Host.Build.PlaceAsync(world.PlayerId, new BuildPlaceCommand(key, 0, "sv-01", 0, BuildStones.Gold, BuildPlacement.Forward, Remove: false), CancellationToken.None), key);
        async Task<int> CommitsAsync() => (await world.Host.Context.BuildStore.LoadProgressAsync(world.PlayerId, CancellationToken.None)).Commits.Count;

        await PlaceOneAsync("crash-build-place");
        world.CrashOnce("progress.json", AtomicWritePhase.Replaced);
        await Check.ThrowsAsync<SimulatedCrashException>(
            () => world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("crash-build-topple", 1, "sv-01"), CancellationToken.None), "crash before the session is cleared");
        world.Restart();
        Check.Equal(2, await CommitsAsync(), "the crashed topple is committed");
        Check.Fails(
            await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("crash-build-again", 1, "sv-01"), CancellationToken.None),
            GameErrorCode.ValidationFailed, "a new key cannot commit the same build twice");
        Check.Equal(2, await CommitsAsync(), "and nothing is counted twice");
        Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("crash-build-topple", 1, "sv-01"), CancellationToken.None), "the original key gets its answer");

        // The client disconnects at the same point: the commit finishes and the next build starts clean.
        await PlaceOneAsync("disconnect-build-place");
        using var disconnect = new CancellationTokenSource();
        world.FaultHook = (path, phase) =>
        {
            if (phase == AtomicWritePhase.Replaced && path.EndsWith("progress.json", StringComparison.Ordinal))
            {
                disconnect.Cancel();
            }
        };
        Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("disconnect-build-topple", 1, "sv-01"), disconnect.Token), "a disconnect after the commit");
        world.FaultHook = null;
        Check.True(await world.Host.Context.BuildStore.LoadSessionAsync(world.PlayerId, CancellationToken.None) is null, "the session is cleared");
        Check.Equal(3, await CommitsAsync(), "one commit per build");
    }

    [Spec("BLD-24", "Build sessions, runs and stars are isolated per player")]
    public static async Task BuildStateIsIsolated()
    {
        using var world = TestWorld.Create(start: true);
        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold), (1, BuildStones.Gem), (2, BuildStones.Gold), (3, BuildStones.Fire), (4, BuildStones.Wild),
        };
        long revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            var placed = await world.Host.Build.PlaceAsync(
                world.PlayerId,
                new BuildPlaceCommand($"iso-place-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None);
            revision = Check.Ok(placed, $"placement {i}").Revision;
        }

        var committed = Check.Ok(
            await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("iso-topple-0001", revision, "sv-01"), CancellationToken.None),
            "topple");

        const string other = "player_isolation_b";
        var otherReplay = await world.Host.Build.ReplayAsync(other, committed.Result.RunId, CancellationToken.None);
        Check.Equal(GameErrorCode.NotFound, otherReplay.Error!.Code, "another player cannot read the run");

        var otherWorld = Check.Ok(await world.Host.Build.WorldAsync(other, CancellationToken.None), "other world");
        Check.Equal(0, otherWorld.Worlds.Single(w => w.WorldId == "sunny-valley").Levels.Single(l => l.LevelId == "sv-01").Stars, "another player has no stars");

        var otherPlace = await world.Host.Build.PlaceAsync(
            other,
            new BuildPlaceCommand("iso-other-place", 0, "sv-01", 0, BuildStones.Gold, BuildPlacement.Forward, Remove: false),
            CancellationToken.None);
        Check.Equal(1L, Check.Ok(otherPlace, "other session").Revision, "another player gets their own session");

        var mine = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "my world");
        Check.Equal(3, mine.Worlds.Single(w => w.WorldId == "sunny-valley").Levels.Single(l => l.LevelId == "sv-01").Stars, "my stars are unchanged");
    }

    [Spec("BLD-25", "The SQLite build store commits a run, progress and session clear atomically and survives a restart")]
    public static async Task SqliteBuildStoreContract()
    {
        string directory = Path.Combine(Path.GetTempPath(), "DominoRushBuildStore", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string database = Path.Combine(directory, "build.db");
            var store = new SqliteBuildStore(database);
            const string player = "player_sqlite_build";
            var level = Load("sunny-valley-01.json");
            string seed = "sqlite-build-seed";
            string runId = "build_sqlite_0001";

            var session = new BuildSessionDocument(
                BuildSessionDocument.CurrentSchemaVersion, player, runId, level.LevelId, level.LevelVersion, seed, 1,
                [new BuildPlacement(0, BuildStones.Gold)],
                []);
            await store.SaveSessionAsync(player, session, CancellationToken.None);
            var loadedSession = await store.LoadSessionAsync(player, CancellationToken.None);
            Check.Equal(1L, loadedSession!.Revision, "the session revision round-trips");
            Check.Equal(1, loadedSession.Placements.Count, "the session placement round-trips");

            var result = BuildSolver.Resolve(level, ProofPlacements(), seed, runId);
            var progress = BuildProgressDocument.Initial(player) with
            {
                Stars = new Dictionary<string, int>(StringComparer.Ordinal) { [level.LevelId] = result.Stars },
                LastRuns = new Dictionary<string, string>(StringComparer.Ordinal) { [level.LevelId] = runId },
                Commits = [new BuildCommitRecord("commit-key-0001", "fingerprint", 6, runId)],
            };
            await store.CommitAsync(player, new BuildRunDocument(BuildRunDocument.CurrentSchemaVersion, player, result), progress, CancellationToken.None);

            Check.True(await store.LoadSessionAsync(player, CancellationToken.None) is null, "a commit clears the session");
            var committed = await store.LoadRunAsync(player, runId, CancellationToken.None);
            Check.Equal(result.Hash, committed!.Result.Hash, "the committed run round-trips");
            var storedProgress = await store.LoadProgressAsync(player, CancellationToken.None);
            Check.Equal(3, storedProgress.Stars[level.LevelId], "the stars round-trip");

            await store.CommitAsync(player, new BuildRunDocument(BuildRunDocument.CurrentSchemaVersion, player, result), progress, CancellationToken.None);

            var restarted = new SqliteBuildStore(database);
            Check.Equal(result.Hash, (await restarted.LoadRunAsync(player, runId, CancellationToken.None))!.Result.Hash, "a restart reads the run");
            Check.Equal(3, (await restarted.LoadProgressAsync(player, CancellationToken.None)).Stars[level.LevelId], "a restart reads the stars");

            await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={database}"))
            {
                await connection.OpenAsync();
                await using var damage = connection.CreateCommand();
                damage.CommandText = "INSERT INTO build_progress (player_id, document) VALUES ('player_broken', '{ truncated');";
                await damage.ExecuteNonQueryAsync();
            }

            Check.Equal(player, (await restarted.ListProgressAsync(CancellationToken.None)).Single().PlayerId, "a damaged row is skipped, not fatal for everybody");

            var other = BuildSolver.Resolve(level, [new BuildPlacement(0, BuildStones.Gold)], seed, runId);
            Check.False(string.Equals(other.Hash, result.Hash, StringComparison.Ordinal), "the second outcome differs");
            Check.Throws<IOException>(
                () => new SqliteBuildStore(database)
                    .CommitAsync(player, new BuildRunDocument(BuildRunDocument.CurrentSchemaVersion, player, other), progress, CancellationToken.None)
                    .GetAwaiter().GetResult(),
                "a conflicting run with the same id is refused");
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Spec("BLD-26", "The web preview places a real build, topples for three stars, replays the same hash and starts a new run in Edge")]
    public static async Task WebPreviewEndToEnd()
    {
        string? edge = EdgeRunner.Locate();
        if (edge is null)
        {
            Measurements.Record("BLD-26", "skipped: Microsoft Edge was not found; set DOMINORUSH_EDGE to msedge.exe");
            return;
        }

        string node = Environment.GetEnvironmentVariable("DOMINORUSH_NODE") ?? "node";
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        string url = new Uri(server.Client.BaseAddress!, "preview.html").ToString();
        string screenshot = Path.Combine(Path.GetTempPath(), "domino-preview-e2e.png");

        var start = new ProcessStartInfo(node)
        {
            WorkingDirectory = RepoPaths.Root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(Path.Combine("tests", "web", "preview-e2e.js"));
        start.ArgumentList.Add(url);
        start.ArgumentList.Add(screenshot);
        start.Environment["DOMINORUSH_EDGE"] = edge;

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Node could not be started for BLD-26.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw new SpecFailedException("The preview end-to-end run did not finish within 120 s.");
        }

        string output = (await stdout).Trim();
        string errors = (await stderr).Trim();
        Check.True(process.ExitCode == 0, $"preview end-to-end failed ({process.ExitCode}): {output} {errors}");
        var report = JsonNode.Parse(output)!.AsObject();
        Check.True(report["passed"]!.GetValue<bool>(), "the preview reported a pass");
        Check.Equal(5, report["placed"]!.AsArray().Count, "five stones were placed");
        string line = report["result"]!["line"]!.GetValue<string>();
        Check.True(line.Contains("score 93", StringComparison.Ordinal), "the proof run scores 93: " + line);
        Check.True(line.Contains("★★★", StringComparison.Ordinal), "the proof run earns three stars: " + line);
        Check.Equal("45", report["result"]!["crowns"]!.GetValue<string>(), "the first star chest and rival bounty pay 45 crowns");
        Check.True(report["result"]!["chest"]!.GetValue<string>().Contains("Star chest", StringComparison.Ordinal), "the result announces the star chest");
        Check.True(report["result"]!["chest"]!.GetValue<string>().Contains("New stones", StringComparison.Ordinal), "the result announces collected stones");
        Check.True(report["result"]!["chest"]!.GetValue<string>().Contains("Rival beaten", StringComparison.Ordinal), "the result announces the rival bounty");
        Check.True(report["result"]!["rival"]!.GetValue<string>().Contains("beaten today", StringComparison.Ordinal), "the rival line marks the daily bounty claimed");
        Check.Equal(10, report["result"]!["cards"]!.GetValue<int>(), "the collection shows all ten stones");
        Check.Equal(4, report["result"]!["ownedCards"]!.GetValue<int>(), "the proof run collects four stones");
        Check.True(report["result"]!["leaderboardEntries"]!.GetValue<int>() >= 1, "the leaderboard lists the run");
        Check.Equal("You", report["result"]!["leaderboardFirst"]!.GetValue<string>(), "your run is marked as yours");
        Check.Equal("93", report["result"]!["leaderboardScore"]!.GetValue<string>(), "the leaderboard shows the best score");
        Check.Equal(report["result"]!["hash"]!.GetValue<string>(), report["replayHash"]!.GetValue<string>(), "the replay keeps the committed hash");
        var shop = report["shop"]!.AsObject();
        Check.Equal(7, shop["items"]!.GetValue<int>(), "the shop lists seven board themes");
        Check.Equal("theme-sunset", shop["equipped"]!.GetValue<string>(), "buying the sunset theme equips it");
        Check.Equal("5", shop["crowns"]!.GetValue<string>(), "the sunset theme costs 40 of the 45 crowns");
        Check.True(shop["button"]!.GetValue<string>().Contains("Using", StringComparison.Ordinal), "the equipped theme reads Using");
        Check.Equal(6, shop["owned"]!.GetValue<int>(), "the remaining themes stay buyable");
        Check.True(shop["status"]!.GetValue<string>().Contains("bought", StringComparison.Ordinal), "the status announces the purchase");
        var weekly = report["weekly"]!.AsObject();
        Check.Equal(3, weekly["count"]!.GetValue<int>(), "the weekly goals panel lists three goals");
        Check.Equal(0, weekly["claimable"]!.GetValue<int>(), "no weekly goal is complete after the first run");
        string weeklyText = string.Join(" | ", weekly["progress"]!.AsArray().Select(p => p!.GetValue<string>()));
        Check.True(weeklyText.Contains("3 / 9", StringComparison.Ordinal), "the stars goal shows 3 of 9: " + weeklyText);
        Check.True(weeklyText.Contains("1 / 6", StringComparison.Ordinal), "the topple goal shows 1 of 6: " + weeklyText);
        Check.True(weeklyText.Contains("2 / 8", StringComparison.Ordinal), "the gem goal shows 2 of 8: " + weeklyText);
        var league = report["league"]!.AsObject();
        Check.Equal(1, league["entries"]!.GetValue<int>(), "the weekly league lists the one player who ran this week");
        Check.Equal("You", league["first"]!.GetValue<string>(), "your league row is marked You");
        Check.Equal("3\u2605 \u00B7 1T \u00B7 2G", league["score"]!.GetValue<string>(), "the league row shows weekly stars, topples and gems");
        Check.True(league["summary"]!.GetValue<string>().Contains("your rank: 1 of 1", StringComparison.Ordinal), "the league summary shows your rank: " + league["summary"]!.GetValue<string>());
        var pass = report["pass"]!.AsObject();
        Check.Equal(8, pass["count"]!.GetValue<int>(), "the season pass panel lists eight tiers");
        Check.Equal(0, pass["claimable"]!.GetValue<int>(), "no pass tier is earned at three stars");
        Check.True(pass["tiers"]![0]!.GetValue<string>().Contains("Tier 1", StringComparison.Ordinal), "the first tier is labelled");
        Check.True(pass["tiers"]![1]!.GetValue<string>().Contains("Meadow Boards", StringComparison.Ordinal), "the second tier names its theme");
        var ads = report["ads"]!.AsObject();
        Check.True(ads["before"]!.GetValue<string>().Contains("3 left", StringComparison.Ordinal), "three rewarded ads are offered today: " + ads["before"]!.GetValue<string>());
        Check.True(ads["after"]!.GetValue<string>().Contains("2 left", StringComparison.Ordinal), "watching one ad leaves two today: " + ads["after"]!.GetValue<string>());
        Check.Equal("30", ads["crowns"]!.GetValue<string>(), "the rewarded ad pays 25 crowns on top of the 5 left");
        Check.True(ads["status"]!.GetValue<string>().Contains("Rewarded ad", StringComparison.Ordinal), "the status announces the ad reward");
        var progression = report["progression"]!.AsObject();
        Check.True(progression["nextEnabled"]!.GetValue<bool>(), "the next level is offered after the first run");
        Check.True(progression["nextText"]!.GetValue<string>().Contains("Windmill", StringComparison.Ordinal), "the next level is Windmill Branch");
        Check.Equal(58, progression["lockedOptions"]!.GetValue<int>(), "only the next level unlocks");
        Check.True(progression["dailyEnabled"]!.GetValue<bool>(), "the daily chest is available after a run");
        Check.True(progression["dailyText"]!.GetValue<string>().StartsWith("Daily +20", StringComparison.Ordinal), "the daily chest offers 20 crowns");
        Check.True(progression["progress"]!.GetValue<string>().StartsWith("3 of 180", StringComparison.Ordinal), "the world progress shows three stars");
        Check.Equal("0 / 5", report["after"]!["stones"]!.GetValue<string>(), "a new run clears the board");
        Check.Equal(0, report["after"]!["filled"]!.GetValue<int>(), "no stone is left after a new run");
        Check.True(File.Exists(screenshot), "the browser screenshot was captured");
        var mobile = report["mobile"]!.AsObject();
        Check.False(mobile["horizontalOverflow"]!.GetValue<bool>(), "the mobile layout has no horizontal overflow");
        Check.Empty(mobile["smallTargets"]!.AsArray(), "every visible control is at least 44 px");
        Check.Empty(mobile["unnamed"]!.AsArray(), "every control has an accessible name");
        Check.Empty(mobile["duplicateIds"]!.AsArray(), "the page has no duplicate ids");
        Check.Equal(0, mobile["inlineScripts"]!.GetValue<int>(), "the preview has no inline script");
        Check.Equal(0, mobile["inlineStyles"]!.GetValue<int>(), "the preview has no inline style");
        Check.Equal("en", mobile["lang"]!.GetValue<string>(), "the page declares its language");
        Check.Equal("img", mobile["canvasRole"]!.GetValue<string>(), "the canvas is an image");
        Check.Equal("status", mobile["statusRole"]!.GetValue<string>(), "the status is a live status");
        Check.Equal("polite", mobile["statusLive"]!.GetValue<string>(), "the status is polite");
        Check.True(File.Exists(screenshot.Replace(".png", "-mobile.png", StringComparison.OrdinalIgnoreCase)), "the mobile screenshot was captured");
        Measurements.Record("BLD-26", "Edge preview: 5 placements, topple 93/3 stars, replay hash equal, new run empty, mobile 390 px clean");
    }

    [Spec("BLD-27", "A build commit appends one hash-chained audit record; a retry appends nothing and tampering is detected")]
    public static async Task BuildCommitIsAudited()
    {
        using var world = TestWorld.Create(start: true);
        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold), (1, BuildStones.Gem), (2, BuildStones.Gold), (3, BuildStones.Fire), (4, BuildStones.Wild),
        };
        long revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            var placed = await world.Host.Build.PlaceAsync(
                world.PlayerId,
                new BuildPlaceCommand($"audit-place-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None);
            revision = Check.Ok(placed, $"placement {i}").Revision;
        }

        var committed = Check.Ok(
            await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("audit-topple-0001", revision, "sv-01"), CancellationToken.None),
            "topple");

        var entries = await world.Host.BuildAudit.ReadAsync(world.PlayerId, CancellationToken.None);
        Check.Equal(1, entries.Count, "one commit, one build audit record");
        Check.True(BuildAuditCanonical.Verify(entries), "the build audit chain verifies");
        Check.Equal(committed.Result.RunId, entries[0].RunId, "the record names the run");
        Check.Equal(committed.Result.Hash, entries[0].OutcomeHash, "the record seals the outcome hash");
        Check.Equal(3, entries[0].Stars, "the record keeps the stars");
        Check.Equal(93, entries[0].Score, "the record keeps the score");

        var retry = Check.Ok(
            await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("audit-topple-0001", revision, "sv-01"), CancellationToken.None),
            "idempotent retry");
        Check.Equal(committed.Result.Hash, retry.Result.Hash, "the retry returns the same run");
        Check.Equal(1, (await world.Host.BuildAudit.ReadAsync(world.PlayerId, CancellationToken.None)).Count, "the retry appends nothing");

        var tampered = entries.Select(e => e with { Score = 999 }).ToList();
        Check.False(BuildAuditCanonical.Verify(tampered), "an edited record fails verification");

        string path = Path.Combine(world.DataDirectory, "players", world.PlayerId, "build", "audit.jsonl");
        Check.True(File.Exists(path), "the build ledger is stored under the player");
        File.WriteAllText(path, File.ReadAllText(path).Replace(committed.Result.Hash, new string('0', committed.Result.Hash.Length), StringComparison.Ordinal));
        var reread = await world.Host.BuildAudit.ReadAsync(world.PlayerId, CancellationToken.None);
        Check.False(BuildAuditCanonical.Verify(reread), "an edited outcome hash is detected on read");

        File.AppendAllText(path, "{torn");
        var withTorn = await world.Host.BuildAudit.ReadAsync(world.PlayerId, CancellationToken.None);
        Check.Equal(1, withTorn.Count, "a torn last line is ignored");
        Check.False(BuildAuditCanonical.Verify(withTorn), "the edited record is still refused");

        // A crash tail must not stop later commits: the first append lands after it, the next one reads past it.
        for (int i = 1; i <= 2; i++)
        {
            Check.Ok(
                await world.Host.Build.PlaceAsync(world.PlayerId, new BuildPlaceCommand($"audit-after-place-{i}", 0, "sv-01", 0, BuildStones.Gold, BuildPlacement.Forward, Remove: false), CancellationToken.None),
                $"placement {i} after the torn line");
            Check.Ok(
                await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand($"audit-after-topple-{i}", 1, "sv-01"), CancellationToken.None),
                $"topple {i} after the torn line");
        }

        var continued = await world.Host.BuildAudit.ReadAsync(world.PlayerId, CancellationToken.None);
        Check.Equal(3, continued.Count, "both later commits are recorded after the torn line");
        Check.Equal(continued[1].Hash, continued[2].PreviousHash, "and stay chained");
    }

    [Spec("BLD-28", "Backup and restore keep the build session, committed run, stars and build audit")]
    public static async Task BuildStateBacksUpAndRestores()
    {
        using var original = TestWorld.Create(start: true);
        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold), (1, BuildStones.Gem), (2, BuildStones.Gold), (3, BuildStones.Fire), (4, BuildStones.Wild),
        };
        long revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            var placed = await original.Host.Build.PlaceAsync(
                original.PlayerId,
                new BuildPlaceCommand($"backup-place-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None);
            revision = Check.Ok(placed, $"placement {i}").Revision;
        }

        var committed = Check.Ok(
            await original.Host.Build.ToppleAsync(original.PlayerId, new BuildToppleCommand("backup-topple-0001", revision, "sv-01"), CancellationToken.None),
            "topple");
        string backupRoot = Path.Combine(original.Root, "backups");
        string output;
        using (DataDirectoryLock.Acquire(original.DataDirectory))
        {
            (int code, output) = Scripts.Run("backup-data.ps1", "-DataDirectory", original.DataDirectory, "-BackupRoot", backupRoot);
            Check.Equal(0, code, "backup: " + output);
        }

        string backup = Scripts.Value(output, "Backup directory");
        using var restored = TestWorld.Create(start: false);
        var (restoreCode, restoreOutput) = Scripts.Run("restore-data.ps1", "-Backup", backup, "-DataDirectory", restored.DataDirectory);
        Check.Equal(0, restoreCode, "restore: " + restoreOutput);
        restored.Clock.Set(original.Clock.UtcNow);
        restored.Restart();

        var replay = await restored.Host.Build.ReplayAsync(original.PlayerId, committed.Result.RunId, CancellationToken.None);
        Check.Equal(committed.Result.Hash, Check.Ok(replay, "restored replay").Hash, "the committed run replays after restore");
        var world = Check.Ok(await restored.Host.Build.WorldAsync(original.PlayerId, CancellationToken.None), "restored world");
        Check.Equal(3, world.Worlds.Single(w => w.WorldId == "sunny-valley").Levels.Single(l => l.LevelId == "sv-01").Stars, "the stars survive the restore");

        var audit = await restored.Host.BuildAudit.ReadAsync(original.PlayerId, CancellationToken.None);
        Check.True(BuildAuditCanonical.Verify(audit), "the build audit survives the restore");
        Check.Equal(1, audit.Count, "one build audit record");
    }

    [Spec("BLD-29", "Levels unlock in order: the next level opens only after a star on the previous one")]
    public static async Task LevelsUnlockInOrder()
    {
        using var world = TestWorld.Create(start: true);
        var start = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        var levels = start.Worlds.SelectMany(w => w.Levels).ToList();
        Check.Equal(60, levels.Count, "sixty levels on the ladder");
        Check.Equal(10, start.Worlds.Single(w => w.WorldId == "sunny-valley").Levels.Count, "the first world has ten levels");
        Check.True(levels.Single(l => l.LevelId == "sv-01").Unlocked, "the first level is open");
        Check.False(levels.Single(l => l.LevelId == "sv-02").Unlocked, "the second level starts locked");
        Check.False(levels.Single(l => l.LevelId == "sv-06").Unlocked, "the next chapter starts locked");
        Check.False(levels.Single(l => l.LevelId == "ch-01").Unlocked, "the next world starts locked");
        Check.Equal(0, start.Stars, "no stars yet");
        Check.Equal(180, start.MaxStars, "sixty levels, three stars each");

        var locked = await world.Host.Build.SessionAsync(world.PlayerId, "sv-02", CancellationToken.None);
        Check.Equal(GameErrorCode.ValidationFailed, locked.Error!.Code, "a locked level refuses a session");

        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold), (1, BuildStones.Gem), (2, BuildStones.Gold), (3, BuildStones.Fire), (4, BuildStones.Wild),
        };
        long revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            var placed = await world.Host.Build.PlaceAsync(
                world.PlayerId,
                new BuildPlaceCommand($"ladder-place-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None);
            revision = Check.Ok(placed, $"placement {i}").Revision;
        }

        Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("ladder-topple-0001", revision, "sv-01"), CancellationToken.None), "topple");

        var after = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world after");
        Check.Equal(3, after.Stars, "the first level pays three stars");
        Check.True(after.Worlds.SelectMany(w => w.Levels).Single(l => l.LevelId == "sv-02").Unlocked, "the second level opens after one star");
        Check.False(after.Worlds.SelectMany(w => w.Levels).Single(l => l.LevelId == "sv-03").Unlocked, "the third level stays locked");
        var next = Check.Ok(await world.Host.Build.SessionAsync(world.PlayerId, "sv-02", CancellationToken.None), "next session");
        Check.Equal(0L, next.Revision, "the next level starts an empty build");
    }

    [Spec("BLD-30", "The star-chest track pays each threshold once, stores crowns and opened chests, and validates its content")]
    public static async Task StarChestsPayOnce()
    {
        string rewardsPath = Path.Combine(RepoPaths.ConfigDirectory, "build", "rewards.json");
        var track = BuildRewardTrackCodec.Parse(File.ReadAllText(rewardsPath));
        Check.True(BuildRewardTrack.Validate(track).IsValid, "the shipped reward track is valid");
        Check.Equal(14, track.Chests.Count, "fourteen star chests cover the 180-star track");
        Check.Equal(180, track.Chests.OrderBy(c => c.Stars).Last().Stars, "the last chest is at 180 stars");
        Check.Equal(3, track.Chests[0].Stars, "the first chest is at three stars");

        using var world = TestWorld.Create(start: true);
        var start = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        Check.Equal(0, start.Crowns, "a new player has no crowns");
        Check.Equal(14, start.Chests.Count, "the world lists every chest");
        Check.True(start.Chests.All(c => !c.Opened), "no chest is open yet");

        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold), (1, BuildStones.Gem), (2, BuildStones.Gold), (3, BuildStones.Fire), (4, BuildStones.Wild),
        };
        long revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            var placed = await world.Host.Build.PlaceAsync(
                world.PlayerId,
                new BuildPlaceCommand($"chest-place-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None);
            revision = Check.Ok(placed, $"placement {i}").Revision;
        }

        var first = Check.Ok(
            await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("chest-topple-0001", revision, "sv-01"), CancellationToken.None),
            "first topple");
        Check.Equal(30, first.CrownsAwarded, "three stars open the 30-crown chest");
        Check.Equal(45, first.Crowns, "the chest and the practice-rival bounty are banked");
        Check.Equal("star-3", first.ChestsOpened.Single().Id, "only the first chest opens");

        var after = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world after");
        Check.Equal(45, after.Crowns, "the world reports the crowns");
        Check.True(after.Chests.Single(c => c.Id == "star-3").Opened, "the first chest is open");
        Check.False(after.Chests.Single(c => c.Id == "star-6").Opened, "the second chest is still locked");

        revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            var placed = await world.Host.Build.PlaceAsync(
                world.PlayerId,
                new BuildPlaceCommand($"chest-again-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None);
            revision = Check.Ok(placed, $"again {i}").Revision;
        }

        var second = Check.Ok(
            await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("chest-topple-0002", revision, "sv-01"), CancellationToken.None),
            "second topple");
        Check.Equal(0, second.CrownsAwarded, "the same threshold never pays twice");
        Check.Equal(45, second.Crowns, "the crowns stay at 45");

        var badTrack = new BuildRewardTrack(1, [new BuildChest("a", 3, 10), new BuildChest("b", 3, 10)]);
        Check.False(BuildRewardTrack.Validate(badTrack).IsValid, "duplicate thresholds are refused");
        var badCrowns = new BuildRewardTrack(1, [new BuildChest("a", 3, 0)]);
        Check.False(BuildRewardTrack.Validate(badCrowns).IsValid, "a zero-crown chest is refused");
    }

    [Spec("BLD-31", "Successful runs collect their stones; completing all ten pays one 100-crown set bonus")]
    public static async Task StoneCollectionCompletes()
    {
        using var world = TestWorld.Create(start: true);
        var empty = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        Check.Equal(10, empty.Collection.Count, "the collection lists all ten stones");
        Check.True(empty.Collection.All(c => !c.Owned), "the collection starts empty");
        Check.False(empty.CollectionComplete, "the set is not complete");

        async Task<BuildToppleResponse> PlayAsync(string levelId, BuildPlacement[] placements, string key)
        {
            long revision = 0;
            for (int i = 0; i < placements.Length; i++)
            {
                var placed = await world.Host.Build.PlaceAsync(
                    world.PlayerId,
                    new BuildPlaceCommand($"{key}-place-{i:D4}", revision, levelId, placements[i].Slot, placements[i].StoneId, placements[i].Orientation, Remove: false),
                    CancellationToken.None);
                revision = Check.Ok(placed, $"{key} placement {i}").Revision;
            }

            return Check.Ok(
                await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand($"{key}-topple", revision, levelId), CancellationToken.None),
                $"{key} topple");
        }

        var first = await PlayAsync(
            "sv-01",
            [
                new(0, BuildStones.Gold), new(1, BuildStones.Gem), new(2, BuildStones.Gold),
                new(3, BuildStones.Fire), new(4, BuildStones.Wild),
            ],
            "collect-01");
        Check.Equal(4, first.NewStones.Count, "the first run collects four stones");
        Check.False(first.CollectionCompleted, "the set is not complete yet");

        await PlayAsync("sv-02", [new(0, BuildStones.Gold), new(1, BuildStones.Bouncer), new(4, BuildStones.Gem), new(5, BuildStones.Gold)], "collect-02");
        await PlayAsync(
            "sv-03",
            [
                new(0, BuildStones.Gold), new(1, BuildStones.Key), new(2, BuildStones.Gold),
                new(3, BuildStones.Shield), new(4, BuildStones.Gem), new(5, BuildStones.Gold),
            ],
            "collect-03");
        var fourth = await PlayAsync(
            "sv-04",
            [
                new(0, BuildStones.Gold), new(1, BuildStones.Chain), new(2, BuildStones.Gold),
                new(3, BuildStones.Fire), new(4, BuildStones.Mystery), new(5, BuildStones.Gem),
            ],
            "collect-04");
        Check.False(fourth.CollectionCompleted, "nine stones are not the full set");

        var last = await PlayAsync(
            "sv-05",
            [new(0, BuildStones.Heavy), new(1, BuildStones.Wild), new(3, BuildStones.Gem), new(4, BuildStones.Gold)],
            "collect-05");
        Check.True(last.CollectionCompleted, "the last missing stone completes the set");
        Check.Equal(100, last.CollectionBonusCrowns, "the set pays 100 crowns");
        Check.Equal(765, last.Crowns, "five chests, five rival bounties and the set bonus are banked");

        var complete = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world complete");
        Check.True(complete.CollectionComplete, "the world reports a complete collection");
        Check.True(complete.CollectionRewardClaimed, "the set bonus is marked claimed");
        Check.True(complete.Collection.All(c => c.Owned), "every stone is owned");

        var again = await PlayAsync(
            "sv-01",
            [new(0, BuildStones.Gold), new(1, BuildStones.Gem), new(2, BuildStones.Gold), new(3, BuildStones.Fire), new(4, BuildStones.Wild)],
            "collect-again");
        Check.False(again.CollectionCompleted, "the set never pays twice");
        Check.Equal(0, again.CollectionBonusCrowns, "no second set bonus");
        Check.Equal(765, again.Crowns, "the crowns stay at 765");
    }

    [Spec("BLD-32", "The daily crown chest pays once per UTC day, keeps a streak, resets after a miss and is idempotent")]
    public static async Task DailyChestPaysOncePerDay()
    {
        using var world = TestWorld.Create(start: true);
        world.Clock.Set(DateTimeOffset.Parse("2026-12-18T12:00:00Z", CultureInfo.InvariantCulture));

        var dayOne = Check.Ok(await world.Host.Build.DailyClaimAsync(world.PlayerId, "daily-key-0001", CancellationToken.None), "day one");
        Check.Equal(20, dayOne.CrownsAwarded, "day one pays 20");
        Check.Equal(1, dayOne.Streak, "the streak starts at one");
        Check.Equal(20, dayOne.Crowns, "the crowns are banked");

        var retry = Check.Ok(await world.Host.Build.DailyClaimAsync(world.PlayerId, "daily-key-0001", CancellationToken.None), "retry");
        Check.Equal(0, retry.CrownsAwarded, "a retry pays nothing");
        Check.Equal(20, retry.Crowns, "the balance is unchanged");

        var second = await world.Host.Build.DailyClaimAsync(world.PlayerId, "daily-key-0002", CancellationToken.None);
        Check.Equal(GameErrorCode.AlreadyClaimed, second.Error!.Code, "one claim per day");

        world.Clock.Set(DateTimeOffset.Parse("2026-12-19T08:00:00Z", CultureInfo.InvariantCulture));
        var dayTwo = Check.Ok(await world.Host.Build.DailyClaimAsync(world.PlayerId, "daily-key-0003", CancellationToken.None), "day two");
        Check.Equal(30, dayTwo.CrownsAwarded, "day two pays 30");
        Check.Equal(2, dayTwo.Streak, "the streak rises");
        Check.Equal(50, dayTwo.Crowns, "the crowns add");

        world.Clock.Set(DateTimeOffset.Parse("2026-12-21T08:00:00Z", CultureInfo.InvariantCulture));
        var afterMiss = Check.Ok(await world.Host.Build.DailyClaimAsync(world.PlayerId, "daily-key-0004", CancellationToken.None), "after a miss");
        Check.Equal(20, afterMiss.CrownsAwarded, "a missed day resets the ladder");
        Check.Equal(1, afterMiss.Streak, "the streak restarts at one");
        Check.Equal(70, afterMiss.Crowns, "the crowns add once");

        var worldNow = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world now");
        Check.True(worldNow.Daily.ClaimedToday, "today is claimed");
        Check.Equal(2, worldNow.Daily.NextStreak, "tomorrow would be day two");
        Check.Equal(30, worldNow.Daily.NextReward, "tomorrow pays 30");
        Check.False(worldNow.Daily.Available, "the daily chest is spent");

        world.Clock.Set(DateTimeOffset.Parse("2026-12-22T00:00:01Z", CultureInfo.InvariantCulture));
        var tomorrow = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "tomorrow");
        Check.True(tomorrow.Daily.Available, "the next UTC day reopens the chest");
        Check.Equal(30, tomorrow.Daily.NextReward, "the next claim pays 30");
    }

    [Spec("BLD-33", "The leaderboard ranks best scores, marks you, masks rival names and never exposes player ids")]
    public static async Task LeaderboardRanksAndMasks()
    {
        using var world = TestWorld.Create(start: true);
        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold), (1, BuildStones.Gem), (2, BuildStones.Gold), (3, BuildStones.Fire), (4, BuildStones.Wild),
        };
        long revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            var placed = await world.Host.Build.PlaceAsync(
                world.PlayerId,
                new BuildPlaceCommand($"rank-a-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None);
            revision = Check.Ok(placed, $"A placement {i}").Revision;
        }

        Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("rank-a-topple", revision, "sv-01"), CancellationToken.None), "A topple");

        const string other = "player_rank_b";
        Check.Ok(
            await world.Host.Build.PlaceAsync(other, new BuildPlaceCommand("rank-b-0001", 0, "sv-01", 0, BuildStones.Gold, BuildPlacement.Forward, Remove: false), CancellationToken.None),
            "B placement");
        var bRun = Check.Ok(await world.Host.Build.ToppleAsync(other, new BuildToppleCommand("rank-b-topple", 1, "sv-01"), CancellationToken.None), "B topple");
        Check.Equal(10, bRun.Result.Score, "the one-stone run scores 10");

        var mine = Check.Ok(await world.Host.Build.LeaderboardAsync(world.PlayerId, "sv-01", CancellationToken.None), "my leaderboard");
        Check.Equal(2, mine.Entries.Count, "two ranked runs");
        Check.Equal("You", mine.Entries[0].Name, "the best run is yours");
        Check.Equal(93, mine.Entries[0].Score, "your best score");
        Check.True(mine.Entries[1].Name.StartsWith("Rival ", StringComparison.Ordinal), "the rival name is masked");
        Check.Equal(10, mine.Entries[1].Score, "the rival score");
        Check.Equal(1, mine.YourRank, "you are first");
        Check.Equal(2, mine.Participants, "two participants");
        Check.False(mine.Entries.Any(e => e.Name.Contains(other, StringComparison.Ordinal) || e.Name.Contains(world.PlayerId, StringComparison.Ordinal)), "no raw player id is exposed");

        var theirs = Check.Ok(await world.Host.Build.LeaderboardAsync(other, "sv-01", CancellationToken.None), "rival leaderboard");
        Check.Equal(2, theirs.Entries.Count, "two ranked runs for the rival view");
        Check.Equal("You", theirs.Entries[1].Name, "the other player sees their own run marked you");
        Check.Equal(10, theirs.Entries[1].Score, "the other player's best");
        Check.Equal(2, theirs.YourRank, "the other player is second");
        Check.True(theirs.Entries[0].Name.StartsWith("Rival ", StringComparison.Ordinal), "your run is masked to them");
        Check.Equal(93, theirs.Entries[0].Score, "the masked run is your 93");

        var myWorld = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        Check.Equal(93, myWorld.Worlds.Single(w => w.WorldId == "sunny-valley").Levels.Single(l => l.LevelId == "sv-01").BestScore, "the world shows the best score");

        // One damaged file must not close the shared screens for everybody.
        string brokenDir = Path.Combine(world.DataDirectory, "players", "player_broken", "build");
        Directory.CreateDirectory(brokenDir);
        File.WriteAllText(Path.Combine(brokenDir, "progress.json"), "{ truncated");
        Check.Equal(2, Check.Ok(await world.Host.Build.LeaderboardAsync(other, "sv-01", CancellationToken.None), "leaderboard beside a damaged player").Participants, "the damaged player is skipped");

        Check.Ok(await world.Host.Build.DailyClaimAsync(world.PlayerId, "rank-a-daily", CancellationToken.None), "a second save leaves a backup");
        File.WriteAllText(Path.Combine(world.DataDirectory, "players", world.PlayerId, "build", "progress.json"), "{ truncated");
        var fromBackup = Check.Ok(await world.Host.Build.LeaderboardAsync(world.PlayerId, "sv-01", CancellationToken.None), "my own damaged file");
        Check.Equal(93, fromBackup.Entries[0].Score, "is read from its backup");
    }

    [Spec("BLD-34", "A daily rival bounty targets the next real best score, pays once, and costs the rival nothing")]
    public static async Task RivalBountyTargetsAndPays()
    {
        using var world = TestWorld.Create(start: true);
        var start = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        var practice = start.Worlds.Single(w => w.WorldId == "sunny-valley").Levels.Single(l => l.LevelId == "sv-01").Rival!;
        Check.True(practice.Practice, "a solo player gets a practice rival");
        Check.Equal(60, practice.Score, "the practice target");
        Check.Equal(15, practice.Reward, "the practice reward");

        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold), (1, BuildStones.Gem), (2, BuildStones.Gold), (3, BuildStones.Fire), (4, BuildStones.Wild),
        };
        long revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            revision = Check.Ok(await world.Host.Build.PlaceAsync(
                world.PlayerId,
                new BuildPlaceCommand($"rival-a-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None), $"A placement {i}").Revision;
        }

        var aWin = Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("rival-a-topple", revision, "sv-01"), CancellationToken.None), "A topple");
        Check.True(aWin.RivalWon, "the proof run beats the practice rival");
        Check.Equal(15, aWin.RivalReward, "the practice bounty");
        Check.Equal(45, aWin.Crowns, "chest plus rival bounty");

        const string other = "player_rival_b";
        var bStart = Check.Ok(await world.Host.Build.WorldAsync(other, CancellationToken.None), "B world");
        var bRival = bStart.Worlds.Single(w => w.WorldId == "sunny-valley").Levels.Single(l => l.LevelId == "sv-01").Rival!;
        Check.False(bRival.Practice, "B sees a real rival");
        Check.Equal(93, bRival.Score, "B must beat A's best");
        Check.True(bRival.Name.StartsWith("Rival ", StringComparison.Ordinal), "the rival name is masked");
        Check.False(bRival.Name.Contains(world.PlayerId, StringComparison.Ordinal), "no player id is exposed");

        Check.Ok(await world.Host.Build.PlaceAsync(other, new BuildPlaceCommand("rival-b-lose", 0, "sv-01", 0, BuildStones.Gold, BuildPlacement.Forward, Remove: false), CancellationToken.None), "B placement");
        var bLose = Check.Ok(await world.Host.Build.ToppleAsync(other, new BuildToppleCommand("rival-b-lose-topple", 1, "sv-01"), CancellationToken.None), "B losing topple");
        Check.False(bLose.RivalWon, "10 points do not beat 93");
        Check.Equal(0, bLose.Crowns, "a loss pays nothing");

        revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            revision = Check.Ok(await world.Host.Build.PlaceAsync(
                other,
                new BuildPlaceCommand($"rival-b-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None), $"B placement {i}").Revision;
        }

        var bWin = Check.Ok(await world.Host.Build.ToppleAsync(other, new BuildToppleCommand("rival-b-win", revision, "sv-01"), CancellationToken.None), "B winning topple");
        Check.True(bWin.RivalWon, "93 ties A's 93 and wins");
        Check.Equal(25, bWin.RivalReward, "a real rival pays 25");
        Check.Equal(55, bWin.Crowns, "B's chest plus the rival bounty");

        var aAfter = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "A after");
        Check.Equal(45, aAfter.Crowns, "the rival keeps their crowns");
        Check.True(aAfter.Worlds.Single(w => w.WorldId == "sunny-valley").Levels.Single(l => l.LevelId == "sv-01").Rival!.ClaimedToday, "A's bounty is claimed today");
    }

    [Spec("BLD-35", "Every shipped level has two authored solutions that earn three stars across seeds, and each world mixes topple, gem and chain goals")]
    public static void AuthoredSolutionsCoverAllWorlds()
    {
        string solutionsPath = Path.Combine(RepoPaths.ConfigDirectory, "build", "solutions.json");
        var root = JsonNode.Parse(File.ReadAllText(solutionsPath))!;
        Check.Equal(1, root["schemaVersion"]!.GetValue<int>(), "solutions schema");
        var entries = root["levels"]!.AsObject();
        var levels = Directory.GetFiles(LevelDirectory, "*.json")
            .Select(f => BuildLevelCodec.Parse(File.ReadAllText(f)))
            .OrderBy(l => BuildWorlds.OrderOf(l.WorldId)).ThenBy(l => l.WorldId, StringComparer.Ordinal).ThenBy(l => l.LevelId, StringComparer.Ordinal)
            .ToList();
        Check.Equal(60, levels.Count, "sixty shipped levels");
        Check.Equal(60, entries.Count, "one manifest entry per level");
        string[] seeds = ["seed-build-prototype", "seed-build-alpha", "seed-build-beta", "seed-spec-gamma"];
        var stonesUsed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var level in levels)
        {
            Check.True(entries.TryGetPropertyValue(level.LevelId, out var entryNode), $"{level.LevelId} has an authored entry");
            var entry = entryNode!.AsObject();
            var solutions = entry["solutions"]!.AsArray();
            Check.True(solutions.Count >= 2, $"{level.LevelId} has at least two authored solutions");
            var distinct = new HashSet<string>(StringComparer.Ordinal);
            foreach (var solution in solutions)
            {
                var placements = solution!["placements"]!.AsArray().Select(p => new BuildPlacement(
                    p!["slot"]!.GetValue<int>(),
                    p["stone"]!.GetValue<string>(),
                    p["orientation"]?.GetValue<string>() ?? BuildPlacement.Forward)).ToList();
                string key = string.Join(",", placements.OrderBy(p => p.Slot).Select(p => $"{p.Slot}:{p.StoneId}"));
                Check.True(distinct.Add(key), $"{level.LevelId} authored solutions differ");
                foreach (var placement in placements)
                {
                    stonesUsed.Add(placement.StoneId);
                }

                foreach (string seed in seeds)
                {
                    var result = BuildSolver.Resolve(level, placements, seed, "authored");
                    Check.Equal(BuildToppleResult.ToppledStatus, result.Status, $"{level.LevelId} {key} topples under {seed}");
                    Check.Equal(3, result.Stars, $"{level.LevelId} {key} earns three stars under {seed}");
                }
            }

            var goals = entry["goals"]!.AsArray();
            Check.Equal(3, goals.Count, $"{level.LevelId} declares three star goals");
            Check.Equal(
                string.Join("|", level.Goals.OrderBy(g => g.Stars).Select(g => $"{g.Stars}:{g.Kind}:{g.Target}")),
                string.Join("|", goals.Select(g => $"{g!["stars"]!.GetValue<int>()}:{g["kind"]!.GetValue<string>()}:{g["target"]!.GetValue<int>()}")),
                $"{level.LevelId} manifest goals match the level file");
        }

        foreach (var world in BuildWorlds.All)
        {
            var installed = levels.Where(l => l.WorldId == world.Id).ToList();
            Check.Equal(10, installed.Count, $"{world.Id} has ten levels");
            Check.Equal(5, installed.Count(l => l.Chapter == 1), $"{world.Id} chapter one has five levels");
            Check.Equal(5, installed.Count(l => l.Chapter == 2), $"{world.Id} chapter two has five levels");
            var focus = installed.Select(l => entries[l.LevelId]!["focus"]!.GetValue<string>()).ToList();
            if (world.Id == "sunny-valley")
            {
                // The five original Sunny Valley levels shipped before the per-world mix; they keep their goals.
                Check.True(focus.Count(f => f == "gem") >= 3, "sunny-valley keeps its gem levels");
                Check.Equal(3, focus.Count(f => f == "chain"), "sunny-valley has three chain levels");
            }
            else
            {
                Check.Equal(4, focus.Count(f => f == "topple"), $"{world.Id} has four topple levels");
                Check.Equal(3, focus.Count(f => f == "gem"), $"{world.Id} has three gem levels");
                Check.Equal(3, focus.Count(f => f == "chain"), $"{world.Id} has three chain levels");
                Check.True(installed.All(l => l.Goals.OrderBy(g => g.Stars).Last().Kind == (focus[installed.IndexOf(l)] == "gem" ? BuildGoalKinds.GemsAtLeast : BuildGoalKinds.ScoreAtLeast)), $"{world.Id} third star matches its focus");
            }

            Check.True(installed.Any(l => l.Edges.Any(e => e.Gate)), $"{world.Id} exercises gates");
            Check.True(installed.Any(l => l.Edges.Any(e => e.Branch)), $"{world.Id} exercises branches");
        }

        Check.Equal(BuildStones.All.Count, stonesUsed.Count, "the authored solutions use all ten stones");
        Check.True(stonesUsed.All(s => BuildStones.IsKnown(s)), "only known stones are used");
    }

    [Spec("BLD-36", "The crown shop buys a board theme once, equips it, is idempotent and refuses an unaffordable or unknown item")]
    public static async Task CrownShopBuysThemes()
    {
        string rewardsPath = Path.Combine(RepoPaths.ConfigDirectory, "build", "rewards.json");
        var track = BuildRewardTrackCodec.Parse(File.ReadAllText(rewardsPath));
        Check.Equal(7, track.ShopItems.Count, "seven board themes ship in the crown shop");
        var sunset = track.ShopItems.Single(i => i.Id == "theme-sunset");
        Check.Equal(40, sunset.Cost, "the first theme costs 40 crowns");

        using var world = TestWorld.Create(start: true);
        var start = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        Check.Equal(7, start.Shop.Count, "the world lists every shop item");
        Check.True(start.Shop.All(i => !i.Owned && !i.Equipped), "nothing is owned at the start");
        Check.Equal<string?>(null, start.EquippedTheme, "no theme is equipped at the start");

        var poor = await world.Host.Build.ShopBuyAsync(world.PlayerId, new BuildShopBuyCommand("shop-poor-0001", 0, "theme-sunset"), CancellationToken.None);
        Check.Equal(GameErrorCode.NotEnoughCurrency, poor.Error!.Code, "an empty wallet cannot buy a theme");

        var unknown = await world.Host.Build.ShopBuyAsync(world.PlayerId, new BuildShopBuyCommand("shop-unknown-0001", 0, "theme-nope"), CancellationToken.None);
        Check.Equal(GameErrorCode.NotFound, unknown.Error!.Code, "an unknown theme is refused");

        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold), (1, BuildStones.Gem), (2, BuildStones.Gold), (3, BuildStones.Fire), (4, BuildStones.Wild),
        };
        long revision = 0;
        for (int i = 0; i < proof.Length; i++)
        {
            revision = Check.Ok(await world.Host.Build.PlaceAsync(
                world.PlayerId,
                new BuildPlaceCommand($"shop-place-{i:D4}", revision, "sv-01", proof[i].Slot, proof[i].Stone, BuildPlacement.Forward, Remove: false),
                CancellationToken.None), $"placement {i}").Revision;
        }

        var run = Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("shop-topple-0001", revision, "sv-01"), CancellationToken.None), "topple");
        Check.Equal(45, run.Crowns, "the proof run banks 45 crowns");

        var bought = Check.Ok(await world.Host.Build.ShopBuyAsync(world.PlayerId, new BuildShopBuyCommand("shop-buy-0001", 0, "theme-sunset"), CancellationToken.None), "buy sunset");
        Check.Equal(40, bought.CrownsSpent, "the theme costs 40 crowns");
        Check.Equal(5, bought.Crowns, "the balance drops to 5");
        Check.True(bought.Owned && bought.Equipped, "a purchase owns and equips the theme");

        var retry = Check.Ok(await world.Host.Build.ShopBuyAsync(world.PlayerId, new BuildShopBuyCommand("shop-buy-0001", 0, "theme-sunset"), CancellationToken.None), "retry");
        Check.Equal(0, retry.CrownsSpent, "a retry pays nothing");
        Check.Equal(5, retry.Crowns, "the balance is unchanged");

        var again = Check.Ok(await world.Host.Build.ShopBuyAsync(world.PlayerId, new BuildShopBuyCommand("shop-buy-0002", 0, "theme-sunset"), CancellationToken.None), "re-equip");
        Check.Equal(0, again.CrownsSpent, "an owned theme re-equips for free");
        Check.Equal(5, again.Crowns, "the balance stays at 5");

        var world2 = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world after");
        Check.Equal("theme-sunset", world2.EquippedTheme, "the world reports the equipped theme");
        var owned = world2.Shop.Single(i => i.Id == "theme-sunset");
        Check.True(owned.Owned && owned.Equipped, "the shop marks the theme owned and equipped");
        Check.True(world2.Shop.Where(i => i.Id != "theme-sunset").All(i => !i.Owned), "no other theme is owned");

        world.Restart();
        var restored = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world after restart");
        Check.Equal("theme-sunset", restored.EquippedTheme, "the equipped theme survives a restart");
        Check.Equal(5, restored.Crowns, "the spent crowns survive a restart");
    }

    [Spec("BLD-37", "Weekly goals count committed stars, topples and gems per UTC ISO week, pay crowns once and reset next week")]
    public static async Task WeeklyGoalsPayOncePerWeek()
    {
        using var world = TestWorld.Create(start: true);
        world.Clock.Set(DateTimeOffset.Parse("2026-12-17T12:00:00Z", CultureInfo.InvariantCulture));
        var start = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        Check.Equal(3, start.Weekly.Count, "three weekly goals ship");
        Check.Equal("stars,topples,gems", string.Join(",", start.Weekly.Select(g => g.Kind)), "stars, topples and gems goals");
        Check.True(start.Weekly.All(g => g.Progress == 0 && !g.Claimed && !g.Claimable), "a fresh week starts at zero");

        async Task<BuildToppleResponse> PlayAsync(string key, BuildPlacement[] placements)
        {
            long revision = 0;
            for (int i = 0; i < placements.Length; i++)
            {
                var placed = await world.Host.Build.PlaceAsync(
                    world.PlayerId,
                    new BuildPlaceCommand($"{key}-place-{i:D3}", revision, "sv-01", placements[i].Slot, placements[i].StoneId, placements[i].Orientation, Remove: false),
                    CancellationToken.None);
                revision = Check.Ok(placed, $"{key} placement {i}").Revision;
            }

            return Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand($"{key}-topple", revision, "sv-01"), CancellationToken.None), $"{key} topple");
        }

        var proof = new BuildPlacement[]
        {
            new(0, BuildStones.Gold), new(1, BuildStones.Gem), new(2, BuildStones.Gold), new(3, BuildStones.Fire), new(4, BuildStones.Wild),
        };

        var early = await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-early-0001", 0, "weekly-stars"), CancellationToken.None);
        Check.Equal(GameErrorCode.NotReady, early.Error!.Code, "a goal cannot be claimed before it is complete");
        var unknown = await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-unknown-0001", 0, "weekly-nope"), CancellationToken.None);
        Check.Equal(GameErrorCode.NotFound, unknown.Error!.Code, "an unknown weekly goal is refused");

        await PlayAsync("weekly-01", proof);
        var afterOne = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "after one run");
        Check.Equal(3, afterOne.Weekly.Single(g => g.Kind == "stars").Progress, "the proof run earns 3 of 9 stars");
        Check.Equal(1, afterOne.Weekly.Single(g => g.Kind == "topples").Progress, "the proof run topples once");
        Check.Equal(2, afterOne.Weekly.Single(g => g.Kind == "gems").Progress, "the proof run collects 2 of 8 gems");
        Check.True(afterOne.Weekly.All(g => !g.Claimable), "no goal is complete after one run");

        await PlayAsync("weekly-stall", [new(0, BuildStones.Gold)]);
        var afterStall = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "after stall");
        Check.Equal(1, afterStall.Weekly.Single(g => g.Kind == "topples").Progress, "a stalled run does not count as a topple");
        Check.Equal(3, afterStall.Weekly.Single(g => g.Kind == "stars").Progress, "a stalled run earns no weekly stars");

        await PlayAsync("weekly-02", proof);
        await PlayAsync("weekly-03", proof);
        var afterThree = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "after three runs");
        var starsGoal = afterThree.Weekly.Single(g => g.Kind == "stars");
        Check.True(starsGoal.Claimable, "three proof runs complete the 9-star goal");
        Check.Equal(9, starsGoal.Progress, "the stars goal shows 9 of 9");

        int crownsBefore = afterThree.Crowns;
        var claimed = Check.Ok(await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-claim-stars", 0, "weekly-stars"), CancellationToken.None), "claim stars");
        Check.Equal(60, claimed.CrownsAwarded, "the stars goal pays 60 crowns");
        Check.Equal(crownsBefore + 60, claimed.Crowns, "the crowns are banked");
        var retry = Check.Ok(await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-claim-stars", 0, "weekly-stars"), CancellationToken.None), "retry");
        Check.Equal(0, retry.CrownsAwarded, "a retry pays nothing");
        Check.Equal(claimed.Crowns, retry.Crowns, "the balance is unchanged on retry");
        var again = await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-claim-stars-2", 0, "weekly-stars"), CancellationToken.None);
        Check.Equal(GameErrorCode.AlreadyClaimed, again.Error!.Code, "a goal pays once per week");
        var conflict = await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-claim-stars", 0, "weekly-gems"), CancellationToken.None);
        Check.Equal(GameErrorCode.IdempotencyKeyConflict, conflict.Error!.Code, "a key reused for another goal conflicts");

        await PlayAsync("weekly-04", proof);
        await PlayAsync("weekly-05", proof);
        await PlayAsync("weekly-06", proof);
        var sixth = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "after six runs");
        Check.True(sixth.Weekly.Single(g => g.Kind == "topples").Claimable, "six runs complete the topple goal");
        Check.True(sixth.Weekly.Single(g => g.Kind == "gems").Claimable, "six runs complete the gem goal");
        var topples = Check.Ok(await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-claim-topples", 0, "weekly-topples"), CancellationToken.None), "claim topples");
        Check.Equal(50, topples.CrownsAwarded, "the topple goal pays 50 crowns");
        var gems = Check.Ok(await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-claim-gems", 0, "weekly-gems"), CancellationToken.None), "claim gems");
        Check.Equal(50, gems.CrownsAwarded, "the gem goal pays 50 crowns");

        world.Clock.Set(DateTimeOffset.Parse("2026-12-24T12:00:00Z", CultureInfo.InvariantCulture));
        var nextWeek = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "next week");
        Check.True(nextWeek.Weekly.All(g => g.Progress == 0 && !g.Claimed && !g.Claimable), "the next week starts fresh");
        var nextEarly = await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-next-0001", 0, "weekly-stars"), CancellationToken.None);
        Check.Equal(GameErrorCode.NotReady, nextEarly.Error!.Code, "the next week needs new progress");
        await PlayAsync("weekly-next-01", proof);
        await PlayAsync("weekly-next-02", proof);
        await PlayAsync("weekly-next-03", proof);
        var nextStars = Check.Ok(await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("weekly-next-stars", 0, "weekly-stars"), CancellationToken.None), "next week stars");
        Check.Equal(60, nextStars.CrownsAwarded, "the stars goal pays again in the new week");
    }

    [Spec("BLD-38", "The free season pass pays each earned tier once for total stars, unlocks its board theme and refuses an unearned tier")]
    public static async Task SeasonPassPaysEarnedTiers()
    {
        using var world = TestWorld.Create(start: true);
        var start = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        var pass = start.Pass!;
        Check.Equal("launch-season", pass.Id, "the launch season pass ships");
        Check.Equal(8, pass.Tiers.Count, "eight free tiers");
        Check.Equal(6, pass.Tiers[0].Stars, "tier one needs six stars");
        Check.Equal(40, pass.Tiers[0].Crowns, "tier one pays 40 crowns");
        Check.Equal("theme-meadow", pass.Tiers[1].ItemId, "tier two unlocks the Meadow theme");
        Check.True(pass.Tiers.All(t => !t.Claimed && !t.Claimable), "no tier is claimable at zero stars");
        Check.Equal(0, pass.Stars, "the pass shows total stars earned");

        async Task PlayAsync(string levelId, BuildPlacement[] placements, string key)
        {
            long revision = 0;
            for (int i = 0; i < placements.Length; i++)
            {
                var placed = await world.Host.Build.PlaceAsync(
                    world.PlayerId,
                    new BuildPlaceCommand($"{key}-place-{i:D3}", revision, levelId, placements[i].Slot, placements[i].StoneId, placements[i].Orientation, Remove: false),
                    CancellationToken.None);
                revision = Check.Ok(placed, $"{key} placement {i}").Revision;
            }

            var toppled = Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand($"{key}-topple", revision, levelId), CancellationToken.None), $"{key} topple");
            Check.Equal(3, toppled.Stars, $"{key} earns three stars");
        }

        var unearned = await world.Host.Build.PassClaimAsync(world.PlayerId, new BuildPassClaimCommand("pass-early-0001", 0, 1), CancellationToken.None);
        Check.Equal(GameErrorCode.NotReady, unearned.Error!.Code, "an unearned tier cannot be claimed");
        var unknown = await world.Host.Build.PassClaimAsync(world.PlayerId, new BuildPassClaimCommand("pass-unknown-0001", 0, 99), CancellationToken.None);
        Check.Equal(GameErrorCode.NotFound, unknown.Error!.Code, "an unknown tier is refused");

        await PlayAsync("sv-01", [new(0, BuildStones.Gold), new(1, BuildStones.Gem), new(2, BuildStones.Gold), new(3, BuildStones.Fire), new(4, BuildStones.Wild)], "pass-01");
        await PlayAsync("sv-02", [new(0, BuildStones.Gold), new(1, BuildStones.Bouncer), new(4, BuildStones.Gem), new(5, BuildStones.Gold)], "pass-02");
        var six = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "six stars");
        Check.Equal(6, six.Pass!.Stars, "two three-star levels earn six pass stars");
        Check.True(six.Pass.Tiers[0].Claimable, "tier one is claimable at six stars");
        Check.False(six.Pass.Tiers[1].Claimable, "tier two needs fifteen stars");
        int before = six.Crowns;
        var tierOne = Check.Ok(await world.Host.Build.PassClaimAsync(world.PlayerId, new BuildPassClaimCommand("pass-claim-0001", 0, 1), CancellationToken.None), "claim tier one");
        Check.Equal(40, tierOne.CrownsAwarded, "tier one pays 40 crowns");
        Check.Equal(before + 40, tierOne.Crowns, "the crowns are banked");
        Check.Equal<string?>(null, tierOne.ItemId, "tier one names no theme");
        Check.False(tierOne.Unlocked, "tier one unlocks no theme");
        var retry = Check.Ok(await world.Host.Build.PassClaimAsync(world.PlayerId, new BuildPassClaimCommand("pass-claim-0001", 0, 1), CancellationToken.None), "retry");
        Check.Equal(0, retry.CrownsAwarded, "a retry pays nothing");
        var twice = await world.Host.Build.PassClaimAsync(world.PlayerId, new BuildPassClaimCommand("pass-claim-0002", 0, 1), CancellationToken.None);
        Check.Equal(GameErrorCode.AlreadyClaimed, twice.Error!.Code, "a tier pays once");
        var conflict = await world.Host.Build.PassClaimAsync(world.PlayerId, new BuildPassClaimCommand("pass-claim-0001", 0, 2), CancellationToken.None);
        Check.Equal(GameErrorCode.IdempotencyKeyConflict, conflict.Error!.Code, "a key reused for another tier conflicts");

        await PlayAsync("sv-03", [new(0, BuildStones.Gem), new(1, BuildStones.Key), new(2, BuildStones.Gold), new(3, BuildStones.Shield), new(4, BuildStones.Gold), new(5, BuildStones.Gold)], "pass-03");
        await PlayAsync("sv-04", [new(0, BuildStones.Fire), new(1, BuildStones.Gem), new(2, BuildStones.Gold), new(3, BuildStones.Chain), new(4, BuildStones.Mystery), new(5, BuildStones.Gold)], "pass-04");
        await PlayAsync("sv-05", [new(0, BuildStones.Gem), new(1, BuildStones.Gold), new(2, BuildStones.Heavy), new(3, BuildStones.Wild)], "pass-05");
        var fifteen = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "fifteen stars");
        Check.Equal(15, fifteen.Pass!.Stars, "five three-star levels earn fifteen pass stars");
        Check.True(fifteen.Pass.Tiers[1].Claimable, "tier two is claimable at fifteen stars");
        Check.Equal("Meadow Boards", fifteen.Pass.Tiers[1].ItemName, "tier two names its theme");
        Check.False(fifteen.Shop.Single(i => i.Id == "theme-meadow").Owned, "the theme is not owned before the claim");
        var tierTwo = Check.Ok(await world.Host.Build.PassClaimAsync(world.PlayerId, new BuildPassClaimCommand("pass-claim-0003", 0, 2), CancellationToken.None), "claim tier two");
        Check.Equal(60, tierTwo.CrownsAwarded, "tier two pays 60 crowns");
        Check.Equal("theme-meadow", tierTwo.ItemId, "tier two grants the Meadow theme");
        Check.True(tierTwo.Unlocked, "the theme is reported unlocked");
        var after = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "after tier two");
        Check.True(after.Shop.Single(i => i.Id == "theme-meadow").Owned, "the theme is owned in the shop");
        Check.False(after.Shop.Single(i => i.Id == "theme-meadow").Equipped, "a pass theme is not auto-equipped");
        Check.Equal<string?>(null, after.EquippedTheme, "the equipped theme stays empty");
        Check.Equal(2, after.Pass!.Tiers.Count(t => t.Claimed), "two tiers are marked claimed");
        var tierThree = await world.Host.Build.PassClaimAsync(world.PlayerId, new BuildPassClaimCommand("pass-claim-0004", 0, 3), CancellationToken.None);
        Check.Equal(GameErrorCode.NotReady, tierThree.Error!.Code, "thirty stars are needed for tier three");

        world.Restart();
        var restored = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "after restart");
        Check.Equal(2, restored.Pass!.Tiers.Count(t => t.Claimed), "claimed tiers survive a restart");
        Check.True(restored.Shop.Single(i => i.Id == "theme-meadow").Owned, "the pass theme survives a restart");
    }

    [Spec("BLD-39", "Rewarded ads are opt-in, pay cosmetic crowns only, stop at the daily cap, are idempotent and reset the next UTC day")]
    public static async Task RewardedAdsAreCappedAndOptIn()
    {
        string rewardsPath = Path.Combine(RepoPaths.ConfigDirectory, "build", "rewards.json");
        var track = BuildRewardTrackCodec.Parse(File.ReadAllText(rewardsPath));
        Check.Equal(3, track.Ads!.DailyCap, "three rewarded ads per day");
        Check.Equal(25, track.Ads.Crowns, "one rewarded ad pays 25 crowns");

        using var world = TestWorld.Create(start: true);
        world.Clock.Set(DateTimeOffset.Parse("2026-12-18T09:00:00Z", CultureInfo.InvariantCulture));
        var start = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        Check.True(start.Ads.Enabled && start.Ads.Available, "rewarded ads start available");
        Check.Equal(3, start.Ads.Remaining, "three views remain today");
        Check.Equal(25, start.Ads.Crowns, "the ad pays 25 crowns");
        Check.Equal(0, start.Ads.WatchedToday, "none watched yet");

        var declined = await world.Host.Build.AdClaimAsync(world.PlayerId, new BuildAdClaimCommand("ad-declined-0001", 0, false), CancellationToken.None);
        Check.Equal(GameErrorCode.ValidationFailed, declined.Error!.Code, "an ad is opt-in");

        var first = Check.Ok(await world.Host.Build.AdClaimAsync(world.PlayerId, new BuildAdClaimCommand("ad-claim-0001", 0, true), CancellationToken.None), "first ad");
        Check.Equal(25, first.CrownsAwarded, "the ad pays 25 cosmetic crowns");
        Check.Equal(25, first.Crowns, "the crowns are banked");
        Check.Equal(2, first.Remaining, "two views remain");
        Check.Equal(1, first.WatchedToday, "one watched today");
        var retry = Check.Ok(await world.Host.Build.AdClaimAsync(world.PlayerId, new BuildAdClaimCommand("ad-claim-0001", 0, true), CancellationToken.None), "retry");
        Check.Equal(0, retry.CrownsAwarded, "a retry pays nothing");
        Check.Equal(25, retry.Crowns, "the balance is unchanged on retry");
        Check.Equal(2, retry.Remaining, "the retry does not consume a view");

        Check.Ok(await world.Host.Build.AdClaimAsync(world.PlayerId, new BuildAdClaimCommand("ad-claim-0002", 0, true), CancellationToken.None), "second ad");
        var third = Check.Ok(await world.Host.Build.AdClaimAsync(world.PlayerId, new BuildAdClaimCommand("ad-claim-0003", 0, true), CancellationToken.None), "third ad");
        Check.Equal(75, third.Crowns, "three ads pay 75 crowns");
        Check.Equal(0, third.Remaining, "no views remain");
        Check.Equal(3, third.WatchedToday, "three watched today");
        var capped = await world.Host.Build.AdClaimAsync(world.PlayerId, new BuildAdClaimCommand("ad-claim-0004", 0, true), CancellationToken.None);
        Check.Equal(GameErrorCode.LimitReached, capped.Error!.Code, "the fourth view is refused by the daily cap");

        var spent = Check.Ok(await world.Host.Build.ShopBuyAsync(world.PlayerId, new BuildShopBuyCommand("ad-shop-0001", 0, "theme-sunset"), CancellationToken.None), "spend ad crowns");
        Check.Equal(40, spent.CrownsSpent, "ad crowns buy a cosmetic board theme");
        Check.Equal(35, spent.Crowns, "the cosmetic shop accepts rewarded-ad crowns");

        world.Restart();
        var restored = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "after restart");
        Check.False(restored.Ads.Available, "the daily cap survives a restart");
        Check.Equal(0, restored.Ads.Remaining, "no views remain after a restart");
        Check.Equal(35, restored.Crowns, "the balance survives a restart");

        world.Clock.Set(DateTimeOffset.Parse("2026-12-19T00:00:01Z", CultureInfo.InvariantCulture));
        var tomorrow = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "tomorrow");
        Check.True(tomorrow.Ads.Available, "the next UTC day reopens rewarded ads");
        Check.Equal(3, tomorrow.Ads.Remaining, "three views are available again");
        var next = Check.Ok(await world.Host.Build.AdClaimAsync(world.PlayerId, new BuildAdClaimCommand("ad-claim-0005", 0, true), CancellationToken.None), "next day ad");
        Check.Equal(25, next.CrownsAwarded, "the next day pays again");
        Check.Equal(60, next.Crowns, "the crowns add");
    }

    [Spec("BLD-40", "The weekly league ranks this ISO week's stars, topples and gems, masks rival names and resets next week")]
    public static async Task WeeklyLeagueRanksAndResets()
    {
        using var world = TestWorld.Create(start: true);
        world.Clock.Set(DateTimeOffset.Parse("2026-12-17T12:00:00Z", CultureInfo.InvariantCulture));
        var empty = Check.Ok(await world.Host.Build.LeagueAsync(world.PlayerId, CancellationToken.None), "empty league");
        Check.Equal(0, empty.Participants, "no one has scored this week");
        Check.Equal(0, empty.YourRank, "you are unranked with no weekly runs");
        Check.Empty(empty.Entries, "the league is empty");

        const string other = "player_league_b";
        async Task PlayProofAsync(string player, string prefix)
        {
            var proof = new BuildPlacement[]
            {
                new(0, BuildStones.Gold), new(1, BuildStones.Gem), new(2, BuildStones.Gold), new(3, BuildStones.Fire), new(4, BuildStones.Wild),
            };
            long revision = 0;
            for (int i = 0; i < proof.Length; i++)
            {
                var placed = await world.Host.Build.PlaceAsync(
                    player,
                    new BuildPlaceCommand($"{prefix}-place-{i:D3}", revision, "sv-01", proof[i].Slot, proof[i].StoneId, proof[i].Orientation, Remove: false),
                    CancellationToken.None);
                revision = Check.Ok(placed, $"{prefix} placement {i}").Revision;
            }

            Check.Ok(await world.Host.Build.ToppleAsync(player, new BuildToppleCommand($"{prefix}-topple", revision, "sv-01"), CancellationToken.None), $"{prefix} topple");
        }

        await PlayProofAsync(world.PlayerId, "league-a1");
        await PlayProofAsync(world.PlayerId, "league-a2");
        await PlayProofAsync(other, "league-b1");

        var mine = Check.Ok(await world.Host.Build.LeagueAsync(world.PlayerId, CancellationToken.None), "my league");
        Check.Equal("2026-W51", mine.Week, "the league names the current ISO week");
        Check.Equal(2, mine.Participants, "two players scored this week");
        Check.Equal(2, mine.Entries.Count, "both players are listed");
        Check.Equal("You", mine.Entries[0].Name, "the leader is you");
        Check.Equal(6, mine.Entries[0].Stars, "two proof runs earn six weekly stars");
        Check.Equal(2, mine.Entries[0].Topples, "two weekly topples");
        Check.Equal(4, mine.Entries[0].Gems, "four weekly gems");
        Check.Equal(1, mine.YourRank, "you are first");
        Check.True(mine.Entries[1].Name.StartsWith("Rival ", StringComparison.Ordinal), "the rival name is masked");
        Check.Equal(3, mine.Entries[1].Stars, "the rival has three weekly stars");
        Check.False(mine.Entries[1].You, "the rival row is not marked You");
        Check.False(
            mine.Entries.Any(e => e.Name.Contains(other, StringComparison.Ordinal) || e.Name.Contains(world.PlayerId, StringComparison.Ordinal)),
            "no raw player id is exposed");

        var theirs = Check.Ok(await world.Host.Build.LeagueAsync(other, CancellationToken.None), "rival league");
        Check.Equal(2, theirs.YourRank, "the rival sees themselves second");
        Check.Equal("You", theirs.Entries[1].Name, "their own row is marked You");
        Check.True(theirs.Entries[0].Name.StartsWith("Rival ", StringComparison.Ordinal), "the other row is masked for them");
        Check.Equal(6, theirs.Entries[0].Stars, "the rival sees the leader's weekly stars");

        world.Clock.Set(DateTimeOffset.Parse("2026-12-24T12:00:00Z", CultureInfo.InvariantCulture));
        var next = Check.Ok(await world.Host.Build.LeagueAsync(world.PlayerId, CancellationToken.None), "next week league");
        Check.Equal("2026-W52", next.Week, "the league week rolls over");
        Check.Equal(0, next.Participants, "last week's runs do not carry into the new league");
        Check.Equal(0, next.YourRank, "you are unranked in the new week");
        Check.Empty(next.Entries, "the new week's league is empty");
    }

    [Spec("BLD-41", "Every build crown movement is written to a hash-chained crown ledger whose balance reconciles with the wallet and detects tampering")]
    public static async Task BuildCrownLedgerReconciles()
    {
        using var world = TestWorld.Create(start: true);
        world.Clock.Set(DateTimeOffset.Parse("2026-12-18T09:00:00Z", CultureInfo.InvariantCulture));
        Check.Empty(await world.Host.BuildEconomyAudit.ReadAsync(world.PlayerId, CancellationToken.None), "the ledger starts empty");

        async Task<BuildToppleResponse> PlayAsync(string levelId, BuildPlacement[] placements, string key)
        {
            long revision = 0;
            for (int i = 0; i < placements.Length; i++)
            {
                var placed = await world.Host.Build.PlaceAsync(
                    world.PlayerId,
                    new BuildPlaceCommand($"{key}-place-{i:D3}", revision, levelId, placements[i].Slot, placements[i].StoneId, placements[i].Orientation, Remove: false),
                    CancellationToken.None);
                revision = Check.Ok(placed, $"{key} placement {i}").Revision;
            }

            return Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand($"{key}-topple", revision, levelId), CancellationToken.None), $"{key} topple");
        }

        var proof = new BuildPlacement[]
        {
            new(0, BuildStones.Gold), new(1, BuildStones.Gem), new(2, BuildStones.Gold), new(3, BuildStones.Fire), new(4, BuildStones.Wild),
        };

        await PlayAsync("sv-01", proof, "ledger-01");
        var afterRun = await world.Host.BuildEconomyAudit.ReadAsync(world.PlayerId, CancellationToken.None);
        Check.Equal(2, afterRun.Count, "the first run records its chest and rival bounty");
        Check.Equal("topple:chests", afterRun[0].Reason, "the chest movement is first");
        Check.Equal(30, afterRun[0].Amount, "the three-star chest pays 30");
        Check.Equal(30, afterRun[0].Balance, "the balance after the chest is 30");
        Check.Equal("topple:rival", afterRun[1].Reason, "the rival bounty is second");
        Check.Equal(15, afterRun[1].Amount, "the practice rival pays 15");
        Check.Equal(45, afterRun[1].Balance, "the balance after the bounty is 45");

        Check.Ok(await world.Host.Build.ToppleAsync(world.PlayerId, new BuildToppleCommand("ledger-01-topple", 5, "sv-01"), CancellationToken.None), "retry topple");
        Check.Equal(2, (await world.Host.BuildEconomyAudit.ReadAsync(world.PlayerId, CancellationToken.None)).Count, "an idempotent retry records no movement");

        Check.Ok(await world.Host.Build.DailyClaimAsync(world.PlayerId, "ledger-daily-01", CancellationToken.None), "daily claim");
        Check.Ok(await world.Host.Build.DailyClaimAsync(world.PlayerId, "ledger-daily-01", CancellationToken.None), "daily retry");
        Check.Ok(await world.Host.Build.ShopBuyAsync(world.PlayerId, new BuildShopBuyCommand("ledger-shop-01", 0, "theme-sunset"), CancellationToken.None), "shop buy");
        Check.Ok(await world.Host.Build.ShopBuyAsync(world.PlayerId, new BuildShopBuyCommand("ledger-shop-02", 0, "theme-sunset"), CancellationToken.None), "free re-equip");
        for (int i = 0; i < 3; i++)
        {
            Check.Ok(await world.Host.Build.AdClaimAsync(world.PlayerId, new BuildAdClaimCommand($"ledger-ad-00{i}", 0, true), CancellationToken.None), $"ad {i}");
        }

        Check.Ok(await world.Host.Build.AdClaimAsync(world.PlayerId, new BuildAdClaimCommand("ledger-ad-000", 0, true), CancellationToken.None), "ad retry");
        await PlayAsync("sv-01", proof, "ledger-02");
        await PlayAsync("sv-01", proof, "ledger-03");
        Check.Ok(await world.Host.Build.WeeklyClaimAsync(world.PlayerId, new BuildWeeklyClaimCommand("ledger-weekly-01", 0, "weekly-stars"), CancellationToken.None), "weekly claim");
        await PlayAsync("sv-02", [new(0, BuildStones.Gold), new(1, BuildStones.Bouncer), new(4, BuildStones.Gem), new(5, BuildStones.Gold)], "ledger-04");
        Check.Ok(await world.Host.Build.PassClaimAsync(world.PlayerId, new BuildPassClaimCommand("ledger-pass-01", 0, 1), CancellationToken.None), "pass claim");

        var entries = await world.Host.BuildEconomyAudit.ReadAsync(world.PlayerId, CancellationToken.None);
        var reasons = entries.Select(e => e.Reason).ToList();
        Check.Equal(
            "topple:chests,topple:rival,daily,shop:theme-sunset,ad,ad,ad,weekly:weekly-stars,topple:chests,topple:rival,pass:1",
            string.Join(",", reasons),
            "the ledger records every movement in order and nothing for retries or free re-equips");
        Check.Equal(-40, entries[3].Amount, "the shop purchase is a negative movement");
        Check.Equal(25, entries[3].Balance, "the balance after the purchase is 25");

        var wallet = Check.Ok(await world.Host.Build.WorldAsync(world.PlayerId, CancellationToken.None), "world");
        Check.Equal(275, wallet.Crowns, "the wallet ends at 275 crowns");
        Check.True(BuildEconomyCanonical.Verify(entries), "the crown ledger chain verifies");
        Check.Equal(275, BuildEconomyCanonical.BalanceOf(entries), "the ledger ends on the wallet balance");
        Check.Equal(275, BuildEconomyCanonical.SumOf(entries), "the sum of every movement equals the balance");
        foreach (var entry in entries)
        {
            Check.False(string.IsNullOrWhiteSpace(entry.Hash), "every line is sealed");
        }

        string path = Path.Combine(world.DataDirectory, "players", world.PlayerId, "build", "economy.jsonl");
        Check.True(File.Exists(path), "the crown ledger is stored under the player");

        var edited = entries.Select((entry, index) => index == 0 ? entry with { Amount = 9000 } : entry).ToList();
        Check.False(BuildEconomyCanonical.Verify(edited), "an inflated movement fails verification");
        var cut = entries.Skip(1).ToList();
        Check.False(BuildEconomyCanonical.Verify(cut), "a removed movement fails verification");

        world.Restart();
        var restored = await world.Host.BuildEconomyAudit.ReadAsync(world.PlayerId, CancellationToken.None);
        Check.True(BuildEconomyCanonical.Verify(restored), "the crown ledger verifies after a restart");
        Check.Equal(275, BuildEconomyCanonical.BalanceOf(restored), "the balance survives a restart");

        File.WriteAllText(path, File.ReadAllText(path).Replace(entries[0].Hash, new string('0', entries[0].Hash.Length), StringComparison.Ordinal));
        var reread = await world.Host.BuildEconomyAudit.ReadAsync(world.PlayerId, CancellationToken.None);
        Check.False(BuildEconomyCanonical.Verify(reread), "an edited line hash is detected on read");

        // A returning player whose wallet predates the ledger gets an opening line, so the chain still reconciles.
        using var legacy = TestWorld.Create(start: true);
        string legacyDir = Path.Combine(legacy.DataDirectory, "players", legacy.PlayerId, "build");
        Directory.CreateDirectory(legacyDir);
        var seeded = BuildProgressDocument.Initial(legacy.PlayerId) with { Crowns = 50 };
        var persistence = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        File.WriteAllBytes(Path.Combine(legacyDir, "progress.json"), JsonSerializer.SerializeToUtf8Bytes(seeded, persistence));
        var daily = Check.Ok(await legacy.Host.Build.DailyClaimAsync(legacy.PlayerId, "legacy-daily-01", CancellationToken.None), "legacy daily");
        Check.Equal(70, daily.Crowns, "the returning wallet claims 20 on top of 50");
        var legacyEntries = await legacy.Host.BuildEconomyAudit.ReadAsync(legacy.PlayerId, CancellationToken.None);
        Check.Equal("opening,daily", string.Join(",", legacyEntries.Select(e => e.Reason)), "the ledger opens with the pre-existing balance");
        Check.Equal(50, legacyEntries[0].Amount, "the opening line carries the pre-existing 50 crowns");
        Check.Equal(70, legacyEntries[1].Balance, "the claim lands on 70");
        Check.True(BuildEconomyCanonical.Verify(legacyEntries), "the returning wallet's ledger verifies");

        // A crash tail must not turn later, already committed payouts into failures.
        File.AppendAllText(Path.Combine(legacyDir, "economy.jsonl"), "{torn");
        for (int i = 2; i <= 3; i++)
        {
            legacy.Clock.Advance(TimeSpan.FromDays(1));
            Check.Ok(await legacy.Host.Build.DailyClaimAsync(legacy.PlayerId, $"legacy-daily-0{i}", CancellationToken.None), $"daily {i} after the torn line");
        }

        // A client that disconnects right after the payout is saved still leaves its ledger line.
        using var disconnect = new CancellationTokenSource();
        legacy.FaultHook = (file, phase) =>
        {
            if (phase == AtomicWritePhase.Replaced && file.EndsWith("progress.json", StringComparison.Ordinal))
            {
                disconnect.Cancel();
            }
        };
        legacy.Clock.Advance(TimeSpan.FromDays(1));
        var last = Check.Ok(await legacy.Host.Build.DailyClaimAsync(legacy.PlayerId, "legacy-daily-04", disconnect.Token), "a disconnect after the commit");
        var recovered = await legacy.Host.BuildEconomyAudit.ReadAsync(legacy.PlayerId, CancellationToken.None);
        Check.Equal("opening,daily,daily,daily,daily", string.Join(",", recovered.Select(e => e.Reason)), "every payout is recorded");
        Check.True(BuildEconomyCanonical.Verify(recovered), "the ledger verifies past the torn line");
        Check.Equal(last.Crowns, BuildEconomyCanonical.BalanceOf(recovered), "and ends on the wallet balance");
    }

    [Spec("BLD-42", "Committed build runs feed toppled and stuck-run counters without double counting, and the client error beacon accepts only allow-listed labels")]
    public static async Task BuildRunCountersAndClientErrors()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);

        long revision = 0;
        var proof = new (int Slot, string Stone)[]
        {
            (0, BuildStones.Gold), (1, BuildStones.Gem), (2, BuildStones.Gold), (3, BuildStones.Fire), (4, BuildStones.Wild),
        };
        for (int i = 0; i < proof.Length; i++)
        {
            var (status, body) = await PostJsonAsync(server, "/api/v1/build/place", $"metrics-place-{i:D4}", PlaceJson(revision, proof[i].Slot, proof[i].Stone));
            Check.Equal(200, status, $"place {i}: {body}");
            revision = JsonNode.Parse(body)!["revision"]!.GetValue<long>();
        }

        var (toppleStatus, toppleBody) = await PostJsonAsync(server, "/api/v1/build/topple", "metrics-topple-0001", ToppleJson(revision));
        Check.Equal(200, toppleStatus, "topple: " + toppleBody);
        var (retryStatus, _) = await PostJsonAsync(server, "/api/v1/build/topple", "metrics-topple-0001", ToppleJson(revision));
        Check.Equal(200, retryStatus, "idempotent retry");

        var (stallPlaceStatus, stallPlaceBody) = await PostJsonAsync(server, "/api/v1/build/place", "metrics-place-stall", PlaceJson(0, 0, BuildStones.Gold));
        Check.Equal(200, stallPlaceStatus, "stalled place: " + stallPlaceBody);
        long stallRevision = JsonNode.Parse(stallPlaceBody)!["revision"]!.GetValue<long>();
        var (stallStatus, stallBody) = await PostJsonAsync(server, "/api/v1/build/topple", "metrics-topple-0002", ToppleJson(stallRevision));
        Check.Equal(200, stallStatus, "stalled topple: " + stallBody);
        Check.Equal("stalled", JsonNode.Parse(stallBody)!["result"]!["status"]!.GetValue<string>(), "the one-stone run stalls");

        var (metricsStatus, metricsBody, _) = await server.SendAsync(() => server.Client.GetAsync("/metrics"));
        Check.Equal(200, metricsStatus, "metrics read");
        Check.True(metricsBody.Contains("domino_build_runs_total{levelId=\"sv-01\",outcome=\"toppled\"} 1", StringComparison.Ordinal), "one committed topple is counted once: " + metricsBody);
        Check.True(metricsBody.Contains("domino_build_runs_total{levelId=\"sv-01\",outcome=\"stalled\"} 1", StringComparison.Ordinal), "one stalled run is counted");
        Check.True(metricsBody.Contains("domino_build_stuck_runs_total 1", StringComparison.Ordinal), "the stuck-run counter is 1");

        var (snapshotStatus, snapshotBody, _) = await server.SendAsync(() => server.Client.GetAsync("/metrics?format=json"));
        Check.Equal(200, snapshotStatus, "json metrics read");
        var snapshot = JsonNode.Parse(snapshotBody)!;
        Check.Equal(1, snapshot["build"]!["toppled"]!.GetValue<int>(), "the snapshot reports one toppled run");
        Check.Equal(1, snapshot["build"]!["stalled"]!.GetValue<int>(), "the snapshot reports one stuck run");
        Check.Equal(1, snapshot["build"]!["runs"]!.AsArray().Single(r => r!["outcome"]!.GetValue<string>() == "toppled")!["count"]!.GetValue<int>(), "the per-level row counts once, not per retry");

        var (errorStatus, errorBody, _) = await server.SendAsync(() => server.PostAsync("/api/v1/telemetry/client-error", "{\"kind\":\"js-error\",\"route\":\"preview\"}", idempotencyKey: null));
        Check.Equal(200, errorStatus, "client error beacon: " + errorBody);
        Check.True(JsonNode.Parse(errorBody)!["recorded"]!.GetValue<bool>(), "the beacon is recorded");

        var (badKindStatus, _, _) = await server.SendAsync(() => server.PostAsync("/api/v1/telemetry/client-error", "{\"kind\":\"free text message\",\"route\":\"preview\"}", idempotencyKey: null));
        Check.Equal(400, badKindStatus, "a non-allow-listed kind is refused");
        var (extraFieldStatus, _, _) = await server.SendAsync(() => server.PostAsync("/api/v1/telemetry/client-error", "{\"kind\":\"js-error\",\"route\":\"preview\",\"message\":\"secret\"}", idempotencyKey: null));
        Check.Equal(400, extraFieldStatus, "extra fields such as a message are refused");
        var (badRouteStatus, _, _) = await server.SendAsync(() => server.PostAsync("/api/v1/telemetry/client-error", "{\"kind\":\"js-error\",\"route\":\"not a route\"}", idempotencyKey: null));
        Check.Equal(400, badRouteStatus, "a route outside the allow-list is refused");

        var (afterStatus, afterBody, _) = await server.SendAsync(() => server.Client.GetAsync("/metrics"));
        Check.Equal(200, afterStatus, "metrics read after beacon");
        Check.True(afterBody.Contains("domino_client_errors_total{kind=\"js-error\",route=\"preview\"} 1", StringComparison.Ordinal), "the beacon is counted once under its labels");
        Check.False(afterBody.Contains("secret", StringComparison.Ordinal), "no beacon payload text reaches the metrics");
    }

    [Spec("BLD-43", "Ten-stone balance: every stone is used and none dominates the authored solutions, and every level has three star goals its solutions satisfy")]
    public static void TenStoneBalanceAndStarThresholds()
    {
        var levels = Directory.GetFiles(LevelDirectory, "*.json")
            .Select(f => BuildLevelCodec.Parse(File.ReadAllText(f)))
            .OrderBy(l => BuildWorlds.OrderOf(l.WorldId)).ThenBy(l => l.WorldId, StringComparer.Ordinal).ThenBy(l => l.LevelId, StringComparer.Ordinal)
            .ToList();
        Check.Equal(60, levels.Count, "sixty shipped levels");
        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, "build", "solutions.json")))!;
        var entries = root["levels"]!.AsObject();

        var slotsByStone = new Dictionary<string, int>(StringComparer.Ordinal);
        var levelsByStone = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var inventoryStones = new HashSet<string>(StringComparer.Ordinal);
        int totalSlots = 0;
        foreach (var level in levels)
        {
            foreach (string stone in level.Inventory.Keys)
            {
                inventoryStones.Add(stone);
            }

            Check.Equal(3, level.Goals.Count, $"{level.LevelId} has three star goals");
            Check.Equal("1,2,3", string.Join(",", level.Goals.Select(g => g.Stars)), $"{level.LevelId} goals are 1, 2 and 3 stars");
            Check.True(level.Goals.Select(g => g.Kind).Distinct(StringComparer.Ordinal).Count() >= 2, $"{level.LevelId} mixes goal kinds");
            foreach (var goal in level.Goals)
            {
                Check.True(goal.Kind is "ToppleAll" or "ScoreAtLeast" or "GemsAtLeast", $"{level.LevelId} goal kind {goal.Kind}");
                if (string.Equals(goal.Kind, "ToppleAll", StringComparison.Ordinal))
                {
                    Check.Equal(0, goal.Target, $"{level.LevelId} ToppleAll needs no numeric target");
                }
                else
                {
                    Check.True(goal.Target > 0, $"{level.LevelId} {goal.Kind} target is positive");
                }
            }

            var solutions = entries[level.LevelId]!["solutions"]!.AsArray();
            var levelStones = new HashSet<string>(StringComparer.Ordinal);
            foreach (var solution in solutions)
            {
                var placements = solution!["placements"]!.AsArray().Select(p => new BuildPlacement(
                    p!["slot"]!.GetValue<int>(),
                    p["stone"]!.GetValue<string>(),
                    p["orientation"]?.GetValue<string>() ?? BuildPlacement.Forward)).ToList();
                foreach (var placement in placements)
                {
                    slotsByStone.TryGetValue(placement.StoneId, out int slots);
                    slotsByStone[placement.StoneId] = slots + 1;
                    totalSlots++;
                    levelStones.Add(placement.StoneId);
                    if (!levelsByStone.TryGetValue(placement.StoneId, out var used))
                    {
                        used = new HashSet<string>(StringComparer.Ordinal);
                        levelsByStone[placement.StoneId] = used;
                    }

                    used.Add(level.LevelId);
                }

                var result = BuildSolver.Resolve(level, placements, "seed-build-prototype", "balance");
                Check.Equal(BuildToppleResult.ToppledStatus, result.Status, $"{level.LevelId} authored solution topples");
                foreach (var goal in level.Goals)
                {
                    bool met = goal.Kind switch
                    {
                        "ToppleAll" => result.AllToppled,
                        "ScoreAtLeast" => result.Score >= goal.Target,
                        "GemsAtLeast" => result.Gems >= goal.Target,
                        _ => false,
                    };
                    Check.True(met, $"{level.LevelId} authored solution meets the {goal.Stars}-star {goal.Kind} goal");
                }
            }

            Check.True(levelStones.Any(s => !string.Equals(s, BuildStones.Gold, StringComparison.Ordinal)), $"{level.LevelId} solutions use at least one special stone");
        }

        Check.Equal(10, BuildStones.All.Count, "ten stones ship");
        Check.True(totalSlots > 0, "the authored solutions hold placements");
        foreach (var stone in BuildStones.All)
        {
            Check.True(slotsByStone.TryGetValue(stone.Id, out int slots) && slots > 0, $"{stone.Id} appears in authored solutions");
            Check.True(levelsByStone.TryGetValue(stone.Id, out var used) && used.Count >= 5, $"{stone.Id} is used in at least five levels");
            Check.True(inventoryStones.Contains(stone.Id), $"{stone.Id} is granted by at least one level");
            double share = (double)slots / totalSlots;
            double ceiling = stone.Id == BuildStones.Gold ? 0.35 : stone.Id == BuildStones.Gem ? 0.25 : 0.15;
            double floor = stone.Id == BuildStones.Gold || stone.Id == BuildStones.Gem ? 0.05 : 0.02;
            Check.True(share <= ceiling, $"{stone.Id} share {share:P1} stays under {ceiling:P0} (no dominant stone)");
            Check.True(share >= floor, $"{stone.Id} share {share:P1} stays above {floor:P0}");
        }
    }

    private static string PlaceJson(long revision, int slot, string stone) =>
        $"{{\"expectedRevision\":{revision},\"levelId\":\"sv-01\",\"slot\":{slot},\"stoneId\":\"{stone}\",\"orientation\":\"forward\"}}";

    private static string ToppleJson(long revision) =>
        $"{{\"expectedRevision\":{revision},\"levelId\":\"sv-01\"}}";

    private static async Task<(int Status, string Body)> PostJsonAsync(TestServer server, string path, string key, string json)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var response = await server.Client.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<(int Status, string Body)> PlaceManyAsync(TestServer server, long revision, IReadOnlyList<string> stones)
    {
        int slot = 1;
        (int Status, string Body) last = (0, string.Empty);
        foreach (string stone in stones)
        {
            last = await PostJsonAsync(server, "/api/v1/build/place", $"many-key-{slot:D4}", PlaceJson(revision, slot, stone));
            if (last.Status != 200)
            {
                return last;
            }

            revision = JsonNode.Parse(last.Body)!["revision"]!.GetValue<long>();
            slot++;
        }

        return last;
    }

    private static string LevelDirectory => Path.Combine(RepoPaths.Root, "config", "build", "levels");

    private static string Describe(BuildValidation validation) =>
        string.Join("; ", validation.Errors.Select(e => $"{e.Code} {e.Message}"));

    private static void ExpectError(BuildLevel level, string code, string what)
    {
        var validation = BuildSolver.ValidateLevel(level);
        Check.False(validation.IsValid, $"{what}: the level should be invalid");
        Check.True(validation.Errors.Any(e => string.Equals(e.Code, code, StringComparison.Ordinal)), $"{what}: expected '{code}' but got {Describe(validation)}");
    }

    private static BuildLevel Load(string file) =>
        BuildLevelCodec.Parse(File.ReadAllText(Path.Combine(LevelDirectory, file)));

    private static List<BuildPlacement> ProofPlacements() =>
    [
        new(0, BuildStones.Gold),
        new(1, BuildStones.Gem),
        new(2, BuildStones.Gold),
        new(3, BuildStones.Fire),
        new(4, BuildStones.Wild),
    ];

    private static List<BuildPlacement> Five(string stoneId) =>
        Enumerable.Range(0, 5).Select(slot => new BuildPlacement(slot, stoneId)).ToList();

    private static string CreateSeed(int run) => string.Create(CultureInfo.InvariantCulture, $"seed-{run:D4}");

    private static BuildLevel FuzzLevel()
    {
        var inventory = BuildStones.All.ToDictionary(s => s.Id, _ => 8, StringComparer.Ordinal);
        var nodes = Enumerable.Range(0, 9)
            .Select(i => i == 8
                ? new BuildNode($"n{i}", 0, 0, i, BuildNodeKinds.Finish)
                : new BuildNode($"n{i}", 0, 0, i, i == 0 ? BuildNodeKinds.Start : BuildNodeKinds.Path))
            .ToList();
        var edges = Enumerable.Range(0, 8)
            .Select(slot => new BuildEdge(slot, $"n{slot}", $"n{slot + 1}"))
            .ToList();
        return new BuildLevel(
            BuildSchema.Version,
            "spec-fuzz",
            "spec-world",
            1,
            1,
            "Spec Fuzz",
            8,
            inventory,
            nodes,
            edges,
            [],
            [new BuildStarGoal(1, BuildGoalKinds.ToppleAll, 0)],
            new BuildLimits(MaxEvents: 128, MaxActivations: 64, MaxPlacements: 64));
    }

    /// <summary>A five-slot linear level with one optionally hazardous edge, for effect specs.</summary>
    private static BuildLevel LinearLevel(int? hazardSlot = null, int? gateSlot = null) =>
        new(
            BuildSchema.Version,
            "spec-linear",
            "spec-world",
            1,
            1,
            "Spec Linear",
            5,
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [BuildStones.Gold] = 5,
                [BuildStones.Wild] = 1,
                [BuildStones.Fire] = 1,
                [BuildStones.Chain] = 1,
                [BuildStones.Key] = 1,
                [BuildStones.Shield] = 1,
                [BuildStones.Heavy] = 1,
                [BuildStones.Bouncer] = 1,
                [BuildStones.Gem] = 1,
                [BuildStones.Mystery] = 1,
            },
            [
                new("n0", 0, 0, 0, BuildNodeKinds.Start),
                new("n1", 0, 0, 1, BuildNodeKinds.Path),
                new("n2", 0, 0, 2, BuildNodeKinds.Path),
                new("n3", 0, 0, 3, BuildNodeKinds.Path),
                new("n4", 0, 0, 4, BuildNodeKinds.Path),
                new("n5", 0, 0, 5, BuildNodeKinds.Finish),
            ],
            [
                new(0, "n0", "n1"),
                new(1, "n1", "n2", Gate: gateSlot == 1, Hazard: hazardSlot == 1),
                new(2, "n2", "n3", Gate: gateSlot == 2, Hazard: hazardSlot == 2),
                new(3, "n3", "n4", Gate: gateSlot == 3, Hazard: hazardSlot == 3),
                new(4, "n4", "n5", Gate: gateSlot == 4, Hazard: hazardSlot == 4),
            ],
            [],
            [new BuildStarGoal(1, BuildGoalKinds.ToppleAll, 0)],
            BuildLimits.Default);

    private static BuildLevel GatedLevel() =>
        LinearLevel(gateSlot: 1);
}

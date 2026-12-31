using System.Text.Json;
using DominoRush.Domain;

namespace DominoRush.SpecRunner;

/// <summary>
/// A platform-independent parity vector for the endless line. Unity (or any future client) must reproduce these exact
/// tiles from the same seed and position; a mismatch is a parity break, not a balance change.
/// </summary>
internal static class ParitySpecs
{
    [Spec("PAR-01", "The v15 line parity vectors reproduce byte-for-byte from the recorded seed and positions")]
    public static void LineParityVectors()
    {
        var config = ConfigCases.Repo.Find("v15")!;
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "2.0-line-parity.json")));
        var root = document.RootElement;
        string seed = root.GetProperty("seed").GetString()!;
        Check.Equal("v15", root.GetProperty("configVersion").GetString(), "the fixture names v15");
        Check.Equal(3, root.GetProperty("pips").GetInt32(), "the fixture records three pips");

        foreach (var vector in root.GetProperty("positions").EnumerateArray())
        {
            long position = vector.GetProperty("position").GetInt64();
            var tile = LineMath.TileAt(seed, position, config);
            Check.Equal(vector.GetProperty("type").GetString(), tile.TypeId, $"position {position} type");
            Check.Equal(vector.GetProperty("left").GetInt32(), tile.LeftPip, $"position {position} left pip");
            Check.Equal(vector.GetProperty("right").GetInt32(), tile.RightPip, $"position {position} right pip");
        }
    }

    [Spec("PAR-02", "The build golden-replay harness: thirteen recorded replays across all six worlds and all ten stones reproduce byte-for-byte")]
    public static void BuildGoldenReplays()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "2.0-build-golden.json")));
        var root = document.RootElement;
        Check.Equal(1, root.GetProperty("schemaVersion").GetInt32(), "the golden manifest schema");
        string seed = root.GetProperty("seed").GetString()!;
        var vectors = root.GetProperty("vectors").EnumerateArray().ToList();
        Check.Equal(13, vectors.Count, "thirteen golden replays are recorded");

        string levelDirectory = Path.Combine(RepoPaths.ConfigDirectory, "build", "levels");
        var levels = Directory.GetFiles(levelDirectory, "*.json")
            .Select(file => BuildLevelCodec.Parse(File.ReadAllText(file)))
            .ToDictionary(level => level.LevelId, StringComparer.Ordinal);
        var worlds = new HashSet<string>(StringComparer.Ordinal);
        var stones = new HashSet<string>(StringComparer.Ordinal);

        foreach (var vector in vectors)
        {
            string levelId = vector.GetProperty("levelId").GetString()!;
            var level = levels[levelId];
            Check.Equal(level.WorldId, vector.GetProperty("worldId").GetString(), $"{levelId} world");
            Check.Equal(level.LevelVersion, vector.GetProperty("levelVersion").GetInt32(), $"{levelId} version");
            Check.Equal(seed, vector.GetProperty("seed").GetString(), $"{levelId} seed");
            worlds.Add(level.WorldId);

            var placements = vector.GetProperty("placements").EnumerateArray()
                .Select(p => new BuildPlacement(
                    p.GetProperty("slot").GetInt32(),
                    p.GetProperty("stone").GetString()!,
                    p.GetProperty("orientation").GetString()!))
                .ToList();
            foreach (var placement in placements)
            {
                stones.Add(placement.StoneId);
            }

            var result = BuildSolver.Resolve(level, placements, seed, "run_golden_replay");
            var expected = vector.GetProperty("expected");
            Check.Equal(expected.GetProperty("status").GetString(), result.Status, $"{levelId} status");
            Check.Equal(expected.GetProperty("score").GetInt32(), result.Score, $"{levelId} score");
            Check.Equal(3, result.Stars, $"{levelId} golden replay earns three stars");
            Check.Equal(expected.GetProperty("stars").GetInt32(), result.Stars, $"{levelId} stars");
            Check.Equal(expected.GetProperty("gems").GetInt32(), result.Gems, $"{levelId} gems");
            Check.Equal(expected.GetProperty("allToppled").GetBoolean(), result.AllToppled, $"{levelId} allToppled");
            Check.Equal(expected.GetProperty("bridgesUsed").GetInt32(), result.BridgesUsed, $"{levelId} bridges");
            Check.Equal(expected.GetProperty("replays").GetInt32(), result.Replays, $"{levelId} replays");
            Check.Equal(expected.GetProperty("hash").GetString(), result.Hash, $"{levelId} hash");

            var events = expected.GetProperty("events").EnumerateArray().ToList();
            Check.Equal(events.Count, result.Events.Count, $"{levelId} event count");
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                var actual = result.Events[i];
                Check.Equal(e.GetProperty("sequence").GetInt32(), actual.Sequence, $"{levelId} event {i} sequence");
                Check.Equal(e.GetProperty("nodeId").GetString(), actual.NodeId, $"{levelId} event {i} node");
                Check.Equal(e.GetProperty("slot").GetInt32(), actual.Slot, $"{levelId} event {i} slot");
                Check.Equal(e.GetProperty("timeMs").GetInt32(), actual.TimeMs, $"{levelId} event {i} time");
                Check.Equal(e.GetProperty("direction").GetString(), actual.Direction, $"{levelId} event {i} direction");
                Check.Equal(e.GetProperty("impulse").GetInt32(), actual.Impulse, $"{levelId} event {i} impulse");
                Check.Equal(e.GetProperty("effect").GetString(), actual.Effect, $"{levelId} event {i} effect");
                Check.Equal(e.GetProperty("scoreDelta").GetInt32(), actual.ScoreDelta, $"{levelId} event {i} score delta");
            }
        }

        Check.Equal(6, worlds.Count, "every canonical world has a golden replay");
        Check.Equal(10, stones.Count, "every approved stone appears in the golden replays");
    }
}

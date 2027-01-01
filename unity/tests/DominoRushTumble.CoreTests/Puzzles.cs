using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DominoRush.Features.Build;

// "dotnet run -c Release -- --puzzles": writes the puzzle catalog of the Unity game from the 60 levels in config/build/levels
// (shared with the server, never changed here). Copies and puzzles that cannot be lost are replaced, every board of every
// puzzle is tried, and the star goals and the order follow what those boards score. The same input gives the same file.
internal static class Puzzles
{
    private const int MaxBoards = 21000;

    // Of all boards, how many may earn three stars, by place in the world. Each later world is stricter.
    private static readonly double[] ThreeStarShare = { 0.40, 0.25, 0.18, 0.13, 0.10, 0.07, 0.05, 0.035, 0.025, 0.012 };
    private static readonly double[] WinShare = { 1.0, 0.8, 0.7, 0.55, 0.45, 0.35, 0.3, 0.25, 0.2, 0.15 };

    private static readonly Dictionary<string, string[]> Names = new Dictionary<string, string[]>
    {
        { "sunny-valley", new[] { "Pumpkin Patch", "Barn Dance", "Haystack Hop", "Creek Crossing", "Picnic Hill", "Scarecrow Row", "Duck Pond", "Cider Press" } },
        { "candy-harbor", new[] { "Toffee Twist", "Sherbet Shore", "Gumdrop Bay", "Jelly Jetty", "Fudge Ferry", "Mint Marina", "Waffle Wharf", "Syrup Strait" } },
        { "crystal-cavern", new[] { "Amber Alley", "Quartz Quarry", "Ruby Ravine", "Opal Passage", "Onyx Steps", "Topaz Turn", "Garnet Grotto", "Pearl Pool" } },
        { "sky-garden", new[] { "Daisy Drift", "Rainbow Rail", "Tulip Tower", "Kite Corner", "Lily Loft", "Swallow Swing", "Bamboo Bend", "Orchid Orbit" } },
        { "toy-factory", new[] { "Robot Row", "Yo-yo Yard", "Puppet Parade", "Top Spinner", "Kazoo Corner", "Train Track", "Marble Maze", "Button Bay" } },
        { "moon-festival", new[] { "Comet Court", "Drum Terrace", "Silk Road", "Rocket Ridge", "Dragon Gate", "Tea House", "Paper Crane", "Starlit Stairs" } },
    };

    internal sealed class Facts
    {
        public int Boards;
        public readonly List<int> Scores = new List<int>();
        public readonly List<string> Seen = new List<string>();
        public double Wins => Scores.Count / (double)Math.Max(1, Boards);
    }

    // Each world brings something new: the first stones only, then the side road with its Bouncer and the Heavy, the Chain, the Mystery.
    private static bool Known(string stone, int world)
    {
        return stone == BuildStones.Bouncer || stone == BuildStones.Heavy ? world >= 1 : stone == BuildStones.Chain ? world >= 2 : stone != BuildStones.Mystery || world >= 4;
    }

    // Two puzzles that differ only in where a gem lies play the same.
    private static string Family(BuildLevel level)
    {
        var parts = Signature(level).Split('|');
        return parts[0] + "|" + parts[1] + "|" + parts[3];
    }

    public static string Signature(BuildLevel level)
    {
        return string.Join(",", level.Inventory.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + p.Value)) + "|" + level.StoneBudget + "|" + string.Join(",", level.GemSlots) + "|" +
            string.Join(",", level.Edges.Select(e => e.Slot + e.From + e.To + (e.Gate ? "G" : "") + (e.Hazard ? "H" : "") + (e.Branch ? "B" : "")));
    }

    // Every distinct way to use the whole stone budget. Returns false when there are more than the limit.
    public static bool EachBoard(BuildLevel level, int limit, Action<List<BuildPlacement>> visit)
    {
        var slots = level.Edges.Select(e => e.Slot).ToList();
        var left = new Dictionary<string, int>(level.Inventory);
        var size = Math.Min(level.StoneBudget, slots.Count);
        var board = new List<BuildPlacement>();
        var count = 0;
        Func<int, bool> place = null;
        place = at =>
        {
            if (board.Count == size)
            {
                if (++count > limit) return false;
                visit(board);
                return true;
            }

            if (at == slots.Count) return true;
            foreach (var stone in left.Keys.ToList())
            {
                if (left[stone] == 0) continue;
                left[stone]--;
                board.Add(new BuildPlacement(slots[at], stone, level.FindEdge(slots[at]).Branch ? BuildPlacement.Branch : BuildPlacement.Forward));
                var go = place(at + 1);
                board.RemoveAt(board.Count - 1);
                left[stone]++;
                if (!go) return false;
            }

            return slots.Count - at <= size - board.Count || place(at + 1); // leave it empty
        };
        return place(0);
    }

    // Mystery stones are luck, so a board counts with its worst result.
    private static BuildToppleResult Worst(BuildLevel level, List<BuildPlacement> board)
    {
        var worst = BuildSolver.Resolve(level, board, "a", "p");
        if (!worst.IsSuccess || !board.Exists(p => p.StoneId == BuildStones.Mystery)) return worst;
        for (var i = 0; i < 40; i++)
        {
            var other = BuildSolver.Resolve(level, board, "seed-build-" + i, "p");
            if (other.Score < worst.Score) worst = other;
        }

        return worst;
    }

    private static Facts Measure(BuildLevel level, int limit)
    {
        if (!EachBoard(level, limit, _ => { })) return null; // count first, judging a board costs far more
        var facts = new Facts();
        var complete = EachBoard(level, limit, board =>
        {
            facts.Boards++;
            var result = Worst(level, board);
            if (!result.IsSuccess) return;
            facts.Scores.Add(result.Score);
            facts.Seen.Add(string.Join(";", board.Select(p => p.Slot + ":" + p.StoneId)));
        });
        return complete ? facts : null;
    }

    // These places always have a side branch: a choice of road, not only of stones.
    private static bool Forked(int world, int place)
    {
        return world > 0 && (place == 3 || place == 5 || place == 6 || place == 8);
    }

    private static BuildLevel Invent(Random random, int world, int place)
    {
        var level = new BuildLevel { SchemaVersion = 1, LevelVersion = 2, LevelId = "new-01", WorldId = BuildCampaign.WorldOrder[world], Chapter = 1, DisplayName = "New" };
        var length = place < 3 ? 5 : 6;
        level.Nodes.Add(new BuildNode("n0", 0, 0, 0, BuildNodeKinds.Start));
        for (var i = 1; i <= length; i++) level.Nodes.Add(new BuildNode("n" + i, 0, 0, i, i == length ? BuildNodeKinds.Finish : BuildNodeKinds.Path));
        var bag = new List<string>();
        var gate = random.Next(3) > 0 ? 1 + random.Next(length - 1) : -1;
        var hazard = random.Next(3) > 0 ? 1 + random.Next(length - 1) : -1;
        if (hazard == gate) hazard = -1;
        if (world == 0 && place == 1) { gate = 3 + random.Next(2); hazard = -1; } // one early puzzle teaches the Key,
        if (world == 0 && place == 2) { gate = -1; hazard = 3 + random.Next(2); } // one the Shield
        for (var i = 0; i < length; i++) level.Edges.Add(new BuildEdge(i, "n" + i, "n" + (i + 1), i == gate, false, i == hazard));
        if (gate >= 0) bag.Add(BuildStones.Key);
        if (hazard >= 0) bag.Add(BuildStones.Shield);
        level.StoneBudget = length;
        if (random.Next(3) == 0 && place >= 2 && world + place > 2) { level.StoneBudget--; bag.Add(BuildStones.Wild); } // one gap to bridge
        if (Forked(world, place))
        {
            var fork = 2 + random.Next(length - 3);
            level.Nodes.Add(new BuildNode("b0", 2, 0, fork + 1, BuildNodeKinds.Branch));
            level.Nodes.Add(new BuildNode("b1", 2, 0, fork + 2, BuildNodeKinds.Finish));
            level.Edges.Add(new BuildEdge(length, "n" + fork, "b0", false, true));
            level.Edges.Add(new BuildEdge(length + 1, "b0", "b1", false, true));
            bag.Add(BuildStones.Bouncer);
        }

        var extras = new[] { BuildStones.Gem, BuildStones.Fire, BuildStones.Chain, BuildStones.Heavy, BuildStones.Gem, BuildStones.Fire, BuildStones.Chain, BuildStones.Mystery, BuildStones.Gold }.Where(s => Known(s, world)).ToArray();
        var wanted = level.StoneBudget + (place < 3 ? 0 : 1); // one stone too many: something has to stay out
        while (bag.Count < wanted)
        {
            var stone = random.Next(3) == 0 ? BuildStones.Gold : extras[random.Next(extras.Length)];
            if (bag.Count(s => s == stone) < (stone == BuildStones.Gold ? 3 : 2)) bag.Add(stone); // three of a kind make a dull choice
        }

        foreach (var stone in bag.OrderBy(s => Array.FindIndex(BuildStones.All, d => d.Id == s))) level.Inventory[stone] = level.Inventory.TryGetValue(stone, out var n) ? n + 1 : 1;
        for (var i = 0; i < 1 + random.Next(2); i++)
        {
            var slot = 1 + random.Next(level.Edges.Count - 1);
            if (!level.GemSlots.Contains(slot)) level.GemSlots.Add(slot);
        }

        level.GemSlots.Sort();
        level.Goals.Add(new BuildStarGoal(1, BuildGoalKinds.ToppleAll, 0));
        var check = BuildSolver.ValidateLevel(level);
        if (!check.IsValid) throw new Exception("the generator made a broken level: " + check.Errors[0].Message);
        return level;
    }

    // The highest score that still leaves at least one board, without more boards than the share allows.
    private static int Target(Facts facts, double share)
    {
        var scores = facts.Scores.Distinct().OrderByDescending(s => s).ToList();
        var target = scores[0];
        foreach (var score in scores)
        {
            if (facts.Scores.Count(s => s >= score) > share * facts.Boards) break;
            target = score;
        }

        return target;
    }

    // A hundred boards at random show whether the whole count is worth the time.
    private static bool Promising(BuildLevel level, Random random, double share)
    {
        var wins = 0;
        var scores = new HashSet<int>();
        for (var i = 0; i < 100; i++)
        {
            var slots = level.Edges.Select(e => e.Slot).OrderBy(_ => random.Next()).Take(level.StoneBudget);
            var stones = new Queue<string>(level.Inventory.SelectMany(p => Enumerable.Repeat(p.Key, p.Value)).OrderBy(_ => random.Next()));
            var result = BuildSolver.Resolve(level, slots.Select(s => new BuildPlacement(s, stones.Dequeue())).ToList(), "a", "p");
            if (!result.IsSuccess) continue;
            wins++;
            scores.Add(result.Score);
        }

        return wins >= 20 * share && wins <= 20 + (110 * share) && scores.Count > 1;
    }

    private static T[] InParallel<S, T>(IList<S> items, Func<S, T> work)
    {
        var results = new T[items.Count];
        Parallel.For(0, items.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i => results[i] = work(items[i]));
        return results;
    }

    // Batches of random puzzles until one fits its place. Each batch that gives none makes the limits a little wider.
    private static KeyValuePair<BuildLevel, Facts> Search(Random random, int world, int place, HashSet<string> taken)
    {
        for (var slack = 1.0; slack < 20; slack *= 1.15)
        {
            var batch = Enumerable.Range(0, 400).Select(_ => Invent(random, world, place)).Where(l => !taken.Contains(Family(l)) && Promising(l, random, WinShare[place])).Take(24).ToList();
            var facts = InParallel(batch, level => Measure(level, MaxBoards));
            for (var i = 0; i < batch.Count; i++)
            {
                if (!Good(facts[i], world, place, slack) || facts[i].Wins > WinShare[place] * slack || facts[i].Wins < WinShare[place] * 0.3 / slack) continue;
                taken.Add(Family(batch[i]));
                return new KeyValuePair<BuildLevel, Facts>(batch[i], facts[i]);
            }
        }

        throw new Exception("no puzzle fits place " + place + " of world " + world);
    }

    private static bool Good(Facts facts, int world, int place, double slack)
    {
        if (facts == null || facts.Scores.Count == 0) return false;
        var best = facts.Scores.Max();
        var top = facts.Scores.Count(s => s == best) / (double)facts.Boards;
        return top <= Share(world, place) * 1.1 * slack && facts.Scores.Distinct().Count() >= 4 && facts.Wins >= 0.04;
    }

    private static double Share(int world, int place)
    {
        return ThreeStarShare[place] * Math.Pow(0.88, world);
    }

    public static void Write(string repo)
    {
        var old = Directory.GetFiles(Path.Combine(repo, "config", "build", "levels"), "*.json").Select(f => BuildLevelCodec.Parse(File.ReadAllText(f))).ToList();
        var campaign = new BuildCampaign(old);
        var taken = new HashSet<string>();
        var worlds = BuildCampaign.WorldOrder.Select(id => campaign.LevelsForWorld(id)).ToList();
        var keep = worlds.Select(list => list.Select(level => taken.Add(Family(level))).ToArray()).ToList();
        var output = new List<BuildLevel>[worlds.Count];
        var log = new List<string>[worlds.Count];
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var w = 0; w < worlds.Count; w++)
        {
            var random = new Random(4100 + w);
            var names = new Queue<string>(Names[BuildCampaign.WorldOrder[w]]);
            var measured = InParallel(worlds[w], level => Measure(level, MaxBoards));
            var pool = new List<KeyValuePair<BuildLevel, Facts>>();
            for (var i = 0; i < worlds[w].Count; i++)
            {
                // The very first puzzle stays. A finale and a first level keep their place, so they are judged for it; the rest for a middle one.
                if (w + i == 0 || (!(w == 0 && i < 3) && worlds[w][i].Inventory.Keys.All(s => Known(s, w)) && (!Forked(w, i) || worlds[w][i].Edges.Exists(e => e.Branch)) && keep[w][i] && Good(measured[i], w, i == 0 || i == 9 ? i : 5, 1))) { pool.Add(new KeyValuePair<BuildLevel, Facts>(worlds[w][i], measured[i])); continue; }
                var found = Search(random, w, i, taken);
                Console.Error.WriteLine(watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s: " + worlds[w][i].LevelId + " replaced, boards " + found.Value.Boards);
                found.Key.WorldId = worlds[w][i].WorldId;
                found.Key.DisplayName = i == 0 || i == 9 ? worlds[w][i].DisplayName : names.Dequeue();
                pool.Add(found);
            }

            // The first level and the finale stay; between them come first the puzzles that more boards win and that use fewer kinds of stones.
            var middle = pool.Skip(1).Take(8).OrderByDescending(p => p.Value.Wins / p.Key.Inventory.Count).ThenBy(p => p.Value.Boards).ToList();
            var ordered = new[] { pool[0] }.Concat(middle).Concat(new[] { pool[9] }).ToList();
            output[w] = new List<BuildLevel>();
            log[w] = new List<string>();
            for (var i = 0; i < ordered.Count; i++)
            {
                var level = ordered[i].Key;
                var facts = ordered[i].Value;
                level.LevelId = worlds[w][0].LevelId.Substring(0, 3) + (i + 1).ToString("00", CultureInfo.InvariantCulture);
                level.LevelVersion = 2;
                level.Chapter = i < 5 ? 1 : 2;
                var three = Target(facts, w + i == 0 ? 0.5 : // the first puzzle cannot be lost, but three stars take a second look
                     Math.Min(Share(w, i), facts.Wins * 0.35));
                var two = Math.Min(three - 8, Target(facts, facts.Wins * 0.7));
                level.Goals.Clear();
                level.Goals.Add(new BuildStarGoal(1, BuildGoalKinds.ToppleAll, 0));
                level.Goals.Add(new BuildStarGoal(2, BuildGoalKinds.ScoreAtLeast, two));
                level.Goals.Add(new BuildStarGoal(3, BuildGoalKinds.ScoreAtLeast, three));
                level.Solution.Clear();
                var best = facts.Scores.IndexOf(facts.Scores.Max());
                foreach (var part in facts.Seen[best].Split(';')) level.Solution.Add(new BuildPlacement(int.Parse(part.Split(':')[0], CultureInfo.InvariantCulture), part.Split(':')[1], level.FindEdge(int.Parse(part.Split(':')[0], CultureInfo.InvariantCulture)).Branch ? BuildPlacement.Branch : BuildPlacement.Forward));
                Bend(level, i, w);
                output[w].Add(level);
                log[w].Add(level.LevelId + " " + level.DisplayName + " | boards " + facts.Boards + " | win " + (100 * facts.Wins).ToString("0.0", CultureInfo.InvariantCulture) + "% | three stars " +
                    (100.0 * facts.Scores.Count(s => s >= three) / facts.Boards).ToString("0.00", CultureInfo.InvariantCulture) + "% | goals " + two + ", " + three);
            }
        }

        foreach (var line in log.SelectMany(l => l)) Console.WriteLine(line);
        var text = Encode(output.SelectMany(l => l));
        File.WriteAllText(Path.Combine(repo, "config", "g0", "build-levels.v2.json"), text);
        File.WriteAllText(Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "build-levels.json"), text);
    }

    // The rules know nothing of the shape: the road only bends so that no two boards in a row look the same.
    private static readonly int[][] Shapes =
    {
        new[] { 0, 0, 0, 0, 0, 0, 0 }, new[] { 0, 0, -1, -1, 0, 0, 0 }, new[] { -1, -1, 0, 0, -1, -1, 0 }, new[] { 0, -1, -1, -1, -1, 0, 0 }, new[] { -1, 0, 0, 0, 0, -1, -1 }, new[] { -1, -1, -1, 0, 0, 0, 0 },
    };

    private static void Bend(BuildLevel level, int place, int world)
    {
        var shape = Shapes[place == 0 ? 0 : 1 + ((place + world) % (Shapes.Length - 1))];
        foreach (var node in level.Nodes) if (node.Id[0] == 'n') node.X = shape[node.Z];
    }

    private static string Encode(IEnumerable<BuildLevel> levels)
    {
        var text = new StringBuilder("{\n  \"levels\": [\n");
        var first = true;
        foreach (var l in levels)
        {
            if (!first) text.Append(",\n");
            first = false;
            text.Append("    {\"schemaVersion\": 1, \"levelId\": \"" + l.LevelId + "\", \"worldId\": \"" + l.WorldId + "\", \"chapter\": " + l.Chapter + ", \"levelVersion\": " + l.LevelVersion + ", \"displayName\": \"" + l.DisplayName + "\", \"stoneBudget\": " + l.StoneBudget + ",\n");
            text.Append("      \"inventory\": {" + string.Join(", ", l.Inventory.Select(p => "\"" + p.Key + "\": " + p.Value)) + "},\n");
            text.Append("      \"nodes\": [" + string.Join(", ", l.Nodes.Select(n => "{\"id\": \"" + n.Id + "\", \"x\": " + n.X + ", \"y\": " + n.Y + ", \"z\": " + n.Z + ", \"kind\": \"" + n.Kind + "\"}")) + "],\n");
            text.Append("      \"edges\": [" + string.Join(", ", l.Edges.Select(e => "{\"slot\": " + e.Slot + ", \"from\": \"" + e.From + "\", \"to\": \"" + e.To + "\"" + (e.Gate ? ", \"gate\": true" : "") + (e.Branch ? ", \"branch\": true" : "") + (e.Hazard ? ", \"hazard\": true" : "") + "}")) + "],\n");
            text.Append("      \"gemSlots\": [" + string.Join(", ", l.GemSlots) + "],\n");
            text.Append("      \"goals\": [" + string.Join(", ", l.Goals.Select(g => "{\"stars\": " + g.Stars + ", \"kind\": \"" + g.Kind + "\", \"target\": " + g.Target + "}")) + "],\n");
            text.Append("      \"solution\": [" + string.Join(", ", l.Solution.Select(p => "{\"slot\": " + p.Slot + ", \"stone\": \"" + p.StoneId + "\"}")) + "],\n");
            text.Append("      \"limits\": {\"maxEvents\": " + l.Limits.MaxEvents + ", \"maxActivations\": " + l.Limits.MaxActivations + ", \"maxPlacements\": " + l.Limits.MaxPlacements + "}}");
        }

        return text.Append("\n  ]\n}\n").ToString();
    }
}

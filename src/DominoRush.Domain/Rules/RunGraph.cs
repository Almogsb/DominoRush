using System.Globalization;
using System.Text;

namespace DominoRush.Domain;

/// <summary>Result of routing a spatial run. A rejected request never produces a partial graph.</summary>
public enum RunRouteStatus
{
    Ok,
    InvalidLength,
    InvalidChoice,
    TooManyChoices,
}

/// <param name="Index">Position in the run, 0 first.</param>
/// <param name="Q">Axial column on the pointy-top hex grid.</param>
/// <param name="R">Axial row on the pointy-top hex grid.</param>
/// <param name="Direction">0..5; a turn moves one sixth of the compass.</param>
/// <param name="Modifier">Gate, Crystal or TowerGate, or null for a plain node.</param>
public sealed record RunNode(int Index, int Q, int R, int Direction, string? Modifier);

/// <param name="AfterIndex">The node the choice moves into.</param>
/// <param name="Choices">The legal intents at this junction, always L, C and R.</param>
public sealed record RunJunction(int AfterIndex, IReadOnlyList<string> Choices);

/// <param name="Kind">Line, Corner or Loop; Split waits for the Splitter MVP.</param>
/// <param name="AnchorIndex">First node of the geometry.</param>
/// <param name="Length">Nodes covered by the geometry.</param>
/// <param name="RewardBasisPoints">Configured reward, as basis points of the run's own Coins.</param>
public sealed record RunCombo(string Kind, int AnchorIndex, int Length, int RewardBasisPoints);

/// <param name="Hash">Deterministic fingerprint of the seed, the layout and the chosen route.</param>
public sealed record RunResult(
    RunRouteStatus Status,
    string? Error,
    IReadOnlyList<RunNode> Nodes,
    IReadOnlyList<RunJunction> Junctions,
    IReadOnlyList<RunCombo> Combos,
    string Hash);

/// <summary>
/// Pure spatial-run routing (WP3.1). No clock, no I/O and no randomness beyond the caller's server seed: the same
/// seed, configuration and junction choices yield the identical coordinates, modifiers, geometry and hash.
/// </summary>
public static class RunGraph
{
    /// <summary>Axial steps of a pointy-top hex grid, clockwise from east.</summary>
    private static readonly (int Q, int R)[] Steps = [(1, 0), (1, -1), (0, -1), (-1, 0), (-1, 1), (0, 1)];

    /// <summary>How many junction choices a run of this length expects.</summary>
    public static int JunctionCount(RunRules rules) =>
        rules.NodeCount < 2 || rules.JunctionEvery < 1 ? 0 : (rules.NodeCount - 1) / rules.JunctionEvery;

    /// <summary>
    /// Routes the run. Missing choices auto-route straight (the default); each supplied choice must be L, C or R and
    /// there can be no more choices than junctions. The server calls this with the stored intents.
    /// </summary>
    public static RunResult Route(int seed, RunRules rules, IReadOnlyList<string>? choices = null)
    {
        var supplied = choices ?? [];
        if (rules.JunctionEvery < 1)
        {
            return Reject(RunRouteStatus.InvalidLength, "junctionEvery must be at least 1.");
        }

        if (rules.NodeCount < 1 || rules.NodeCount > rules.MaxNodeCount)
        {
            return Reject(RunRouteStatus.InvalidLength, string.Create(CultureInfo.InvariantCulture, $"nodeCount must be between 1 and maxNodeCount ({rules.MaxNodeCount})."));
        }

        int expected = JunctionCount(rules);
        if (supplied.Count > expected)
        {
            return Reject(RunRouteStatus.TooManyChoices, string.Create(CultureInfo.InvariantCulture, $"The run has {expected} junction(s) but {supplied.Count} choice(s) were supplied."));
        }

        for (int i = 0; i < supplied.Count; i++)
        {
            if (!IsChoice(supplied[i]))
            {
                return Reject(RunRouteStatus.InvalidChoice, string.Create(CultureInfo.InvariantCulture, $"Junction {i} choice '{supplied[i]}' is not L, C or R."));
            }
        }

        var nodes = new List<RunNode>(rules.NodeCount);
        var junctions = new List<RunJunction>(expected);
        var used = new List<string>(expected);
        int q = 0;
        int r = 0;
        int direction = 0;
        nodes.Add(new RunNode(0, 0, 0, 0, null));

        int choiceIndex = 0;
        for (int index = 1; index < rules.NodeCount; index++)
        {
            if (index % rules.JunctionEvery == 0)
            {
                string choice = choiceIndex < supplied.Count ? supplied[choiceIndex] : RunChoices.Center;
                used.Add(choice);
                junctions.Add(new RunJunction(index, [RunChoices.Left, RunChoices.Center, RunChoices.Right]));
                choiceIndex++;
                direction = Turn(direction, choice);
            }

            q += Steps[direction].Q;
            r += Steps[direction].R;
            nodes.Add(new RunNode(index, q, r, direction, ModifierFor(seed, index, rules)));
        }

        var combos = DetectCombos(nodes, rules);
        string hash = Fingerprint(seed, rules, nodes, junctions, used);
        return new RunResult(RunRouteStatus.Ok, null, nodes, junctions, combos, hash);
    }

    public static bool IsChoice(string? choice) =>
        choice is RunChoices.Left or RunChoices.Center or RunChoices.Right;

    /// <summary>Left, center or right from the current direction, normalized to 0..5.</summary>
    public static int Turn(int direction, string choice) => choice switch
    {
        RunChoices.Left => ((direction - 1) % 6 + 6) % 6,
        RunChoices.Right => (direction + 1) % 6,
        _ => direction,
    };

    /// <summary>
    /// Geometry combos of a routed path: every straight run of at least <see cref="RunRules.LineLength"/> nodes is a
    /// Line, two turns no farther apart than <see cref="RunRules.CornerWindow"/> nodes are a Corner, and a path that
    /// returns to a visited cell closes a Loop.
    /// </summary>
    public static IReadOnlyList<RunCombo> DetectCombos(IReadOnlyList<RunNode> nodes, RunRules rules)
    {
        var combos = new List<RunCombo>();

        int start = 0;
        for (int index = 1; index <= nodes.Count; index++)
        {
            if (index == nodes.Count || nodes[index].Direction != nodes[start].Direction)
            {
                int length = index - start;
                if (length >= rules.LineLength && rules.LineBonusBasisPoints > 0)
                {
                    combos.Add(new RunCombo("Line", start, length, rules.LineBonusBasisPoints));
                }

                start = index;
            }
        }

        var turns = new List<int>();
        for (int index = 1; index < nodes.Count; index++)
        {
            if (nodes[index].Direction != nodes[index - 1].Direction)
            {
                turns.Add(index);
            }
        }

        for (int i = 1; i < turns.Count; i++)
        {
            int gap = turns[i] - turns[i - 1];
            if (gap <= rules.CornerWindow && rules.CornerBonusBasisPoints > 0)
            {
                combos.Add(new RunCombo("Corner", turns[i - 1], gap + 1, rules.CornerBonusBasisPoints));
            }
        }

        var firstAt = new Dictionary<(int Q, int R), int>();
        for (int index = 0; index < nodes.Count; index++)
        {
            var cell = (nodes[index].Q, nodes[index].R);
            if (firstAt.TryGetValue(cell, out int first))
            {
                if (rules.LoopBonusBasisPoints > 0)
                {
                    combos.Add(new RunCombo("Loop", first, index - first + 1, rules.LoopBonusBasisPoints));
                }

                firstAt[cell] = index;
            }
            else
            {
                firstAt[cell] = index;
            }
        }

        return combos;
    }

    /// <summary>The seeded modifier of a node, if this index carries one; weights decide the id.</summary>
    public static string? ModifierFor(int seed, int index, RunRules rules)
    {
        if (index == 0 || rules.ModifierEvery < 1 || index % rules.ModifierEvery != 0 || rules.Modifiers.Count == 0)
        {
            return null;
        }

        long total = 0;
        foreach (var modifier in rules.Modifiers)
        {
            total += modifier.Weight;
        }

        if (total <= 0)
        {
            return null;
        }

        long roll = (long)(Mix(seed, index) % (ulong)total);
        foreach (var modifier in rules.Modifiers)
        {
            if (roll < modifier.Weight)
            {
                return modifier.Id;
            }

            roll -= modifier.Weight;
        }

        return rules.Modifiers[^1].Id;
    }

    /// <summary>Deterministic fingerprint of the resolved route; a different choice must change it.</summary>
    public static string Fingerprint(int seed, RunRules rules, IReadOnlyList<RunNode> nodes, IReadOnlyList<RunJunction> junctions, IReadOnlyList<string> choices)
    {
        var text = new StringBuilder();
        text.Append(seed.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(rules.Mode).Append('|')
            .Append(nodes.Count.ToString(CultureInfo.InvariantCulture)).Append('|');
        foreach (var node in nodes)
        {
            text.Append(node.Q.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(node.R.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(node.Direction.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(node.Modifier ?? "-").Append(';');
        }

        text.Append('|');
        foreach (var junction in junctions)
        {
            text.Append(junction.AfterIndex.ToString(CultureInfo.InvariantCulture)).Append(';');
        }

        text.Append('|').Append(string.Join(",", choices));

        ulong hash = 14695981039346656037UL;
        foreach (char c in text.ToString())
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        return hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static RunResult Reject(RunRouteStatus status, string error) =>
        new(status, error, [], [], [], string.Empty);

    private static ulong Mix(int seed, int index)
    {
        ulong x = (uint)seed + (0x9E3779B97F4A7C15UL * (ulong)(uint)(index + 1));
        x ^= x >> 30;
        x *= 0xBF58476D1CE4E5B9UL;
        x ^= x >> 27;
        x *= 0x94D049BB133111EBUL;
        x ^= x >> 31;
        return x;
    }
}

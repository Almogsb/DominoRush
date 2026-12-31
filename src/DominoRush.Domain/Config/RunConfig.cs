namespace DominoRush.Domain;

/// <summary>The run layout flag (Domino Rush 2.0 WP3.1): the web client stays linear, the spatial graph is opt-in.</summary>
public static class RunModes
{
    public const string Linear = "linear";
    public const string Graph = "graph";
}

/// <summary>The three legal junction intents; the server validates them, the client never computes the path.</summary>
public static class RunChoices
{
    public const string Left = "L";
    public const string Center = "C";
    public const string Right = "R";
}

/// <summary>Path modifier ids the spatial run may place on a node.</summary>
public static class RunModifiers
{
    public const string Gate = "Gate";
    public const string Crystal = "Crystal";
    public const string TowerGate = "TowerGate";
}

/// <summary>
/// The spatial run (Domino Rush 2.0 pillar 1, WP3.1). The path is a graph on a pointy-top hex grid: a straight
/// advance every node, a three-way junction with a server-validated choice every <see cref="JunctionEvery"/> nodes,
/// and seeded path modifiers. Everything is a pure function of the seed, the choices and this configuration, so a
/// replay and both clients resolve the same graph.
/// </summary>
/// <param name="Mode">linear keeps the existing sequence; graph enables junction routing.</param>
/// <param name="NodeCount">Nodes in one run; at most <paramref name="MaxNodeCount"/>.</param>
/// <param name="MaxNodeCount">Safety bound on the routed length (the existing sequence bound stays independent).</param>
/// <param name="JunctionEvery">A junction is placed at every node index that is a positive multiple of this.</param>
/// <param name="ModifierEvery">A seeded path modifier is placed at every positive multiple of this index.</param>
public sealed record RunRules(
    string Mode,
    int NodeCount,
    int MaxNodeCount,
    int JunctionEvery,
    int ModifierEvery,
    IReadOnlyList<RunModifierRule> Modifiers,
    int LineLength,
    int LineBonusBasisPoints,
    int CornerWindow,
    int CornerBonusBasisPoints,
    int LoopBonusBasisPoints);

/// <param name="Id">Gate, Crystal or TowerGate.</param>
/// <param name="Weight">Relative draw weight among the configured modifiers.</param>
/// <param name="MultiplierBasisPoints">Reward multiplier applied where the run resolves the modifier (10000 = x1).</param>
public sealed record RunModifierRule(string Id, int Weight, int MultiplierBasisPoints);

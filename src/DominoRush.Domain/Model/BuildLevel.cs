namespace DominoRush.Domain;

/// <summary>Schema constants of the build/topple level format (master roadmap 5.1).</summary>
public static class BuildSchema
{
    /// <summary>The only level schema this build understands. A newer schema is rejected, never guessed.</summary>
    public const int Version = 1;
}

/// <summary>Node roles of a guided build path.</summary>
public static class BuildNodeKinds
{
    public const string Start = "Start";
    public const string Path = "Path";
    public const string Branch = "Branch";
    public const string Finish = "Finish";

    public static readonly IReadOnlyList<string> All = [Start, Path, Branch, Finish];

    public static bool IsKnown(string kind) => All.Contains(kind, StringComparer.Ordinal);
}

/// <summary>Goal kinds of a level's 1-3 star rules (master roadmap D15).</summary>
public static class BuildGoalKinds
{
    /// <summary>Every main-path placement topples and the finish is reached.</summary>
    public const string ToppleAll = "ToppleAll";

    public const string ScoreAtLeast = "ScoreAtLeast";

    public const string GemsAtLeast = "GemsAtLeast";

    public static readonly IReadOnlyList<string> All = [ToppleAll, ScoreAtLeast, GemsAtLeast];

    public static bool IsKnown(string kind) => All.Contains(kind, StringComparer.Ordinal);
}

/// <summary>One spatial node. Coordinates are presentation-only; the solver orders edges by slot.</summary>
public sealed record BuildNode(string Id, int X, int Y, int Z, string Kind);

/// <summary>
/// One placement slot: the directed edge a stone sits on. Slots are unique per level. A branch edge is only taken
/// when a Bouncer redirects the chain; gate and hazard edges stop a chain that has no Key or Shield.
/// </summary>
public sealed record BuildEdge(int Slot, string From, string To, bool Gate = false, bool Branch = false, bool Hazard = false);

/// <summary>A star threshold. Stars are counted in ascending order: a higher goal never pays without the lower ones.</summary>
public sealed record BuildStarGoal(int Stars, string Kind, int Target);

/// <summary>Deterministic solver caps so a hostile or corrupt level can never explode.</summary>
public sealed record BuildLimits(int MaxEvents = 512, int MaxActivations = 256, int MaxPlacements = 64)
{
    public static readonly BuildLimits Default = new();
}

/// <summary>
/// An immutable, versioned level. The same level id and version always resolve the same way; a balance or layout
/// change ships as a new <see cref="LevelVersion"/>.
/// </summary>
public sealed record BuildLevel(
    int SchemaVersion,
    string LevelId,
    string WorldId,
    int Chapter,
    int LevelVersion,
    string DisplayName,
    int StoneBudget,
    IReadOnlyDictionary<string, int> Inventory,
    IReadOnlyList<BuildNode> Nodes,
    IReadOnlyList<BuildEdge> Edges,
    IReadOnlyList<int> GemSlots,
    IReadOnlyList<BuildStarGoal> Goals,
    BuildLimits Limits)
{
    public BuildNode? FindNode(string id) =>
        Nodes.FirstOrDefault(n => string.Equals(n.Id, id, StringComparison.Ordinal));

    public BuildEdge? FindEdge(int slot) => Edges.FirstOrDefault(e => e.Slot == slot);

    public BuildNode? StartNode => Nodes.FirstOrDefault(n => string.Equals(n.Kind, BuildNodeKinds.Start, StringComparison.Ordinal));

    public bool IsGemSlot(int slot) => GemSlots.Contains(slot);
}

/// <summary>One committed stone: the slot, its stone type and the orientation the player chose.</summary>
public sealed record BuildPlacement(int Slot, string StoneId, string Orientation = "forward")
{
    public const string Forward = "forward";
    public const string Branch = "branch";

    public static readonly IReadOnlyList<string> Orientations = [Forward, Branch];

    public bool IsValidOrientation => Orientations.Contains(Orientation, StringComparer.Ordinal);
}

/// <summary>One reason a level or a run was rejected. Codes are stable for clients and tests.</summary>
public sealed record BuildError(string Code, string Message);

/// <summary>A rejected build never produces a partial timeline.</summary>
public sealed record BuildValidation(IReadOnlyList<BuildError> Errors)
{
    public bool IsValid => Errors.Count == 0;

    public static readonly BuildValidation Ok = new([]);
}

/// <summary>One ordered activation. <see cref="TimeMs"/> is relative to the commit.</summary>
public sealed record BuildTimelineEvent(
    int Sequence,
    string NodeId,
    int Slot,
    int TimeMs,
    string Direction,
    int Impulse,
    string Effect,
    int ScoreDelta);

/// <summary>A node where the chain stopped, and why. <see cref="Slot"/> is -1 when no edge was reached.</summary>
public sealed record BuildStall(string NodeId, int Slot, string Reason);

/// <summary>
/// The authoritative outcome of a run: the timeline Unity replays, the committed score and stars, and the replay
/// hash. <see cref="Status"/> is <c>toppled</c>, <c>stalled</c> or <c>rejected</c>.
/// </summary>
public sealed record BuildToppleResult(
    string Status,
    BuildValidation Validation,
    string RunId,
    string LevelId,
    int LevelVersion,
    string Seed,
    IReadOnlyList<BuildPlacement> Placements,
    IReadOnlyList<BuildTimelineEvent> Events,
    IReadOnlyList<BuildStall> Stalls,
    int Score,
    int Stars,
    int Gems,
    bool AllToppled,
    int BridgesUsed,
    int Replays,
    string Hash)
{
    public const string ToppledStatus = "toppled";
    public const string StalledStatus = "stalled";
    public const string RejectedStatus = "rejected";

    public bool IsSuccess => string.Equals(Status, ToppledStatus, StringComparison.Ordinal);
}

/// <summary>
/// The approved launch stones (master roadmap D16). A stone has a build role and a topple effect; the solver applies
/// the effect in a fixed rule order, so the number and order of events never depend on the seed.
/// </summary>
public sealed record BuildStoneDefinition(string Id, string BuildRole, string ToppleEffect);

public static class BuildStones
{
    public const string Gold = "Gold";
    public const string Gem = "Gem";
    public const string Wild = "Wild";
    public const string Fire = "Fire";
    public const string Chain = "Chain";
    public const string Key = "Key";
    public const string Shield = "Shield";
    public const string Heavy = "Heavy";
    public const string Bouncer = "Bouncer";
    public const string Mystery = "Mystery";

    public static readonly IReadOnlyList<BuildStoneDefinition> All =
    [
        new(Gold, "baseline connector", "+score per link"),
        new(Gem, "baseline connector", "drops a collectible gem"),
        new(Wild, "bridges one gap", "continues through one broken gap"),
        new(Fire, "standard", "ignites the next two stones"),
        new(Chain, "standard", "re-triggers the previous three stones"),
        new(Key, "unlocks a gate", "passes one gate without stopping"),
        new(Shield, "protects a node", "prevents one hazard stall"),
        new(Heavy, "heavier, shorter placement", "stronger impulse, reaches farther"),
        new(Bouncer, "allows a branch", "redirects the chain to a branch"),
        new(Mystery, "standard", "seeded bonus: score or gem, capped"),
    ];

    public static BuildStoneDefinition? Find(string id) =>
        All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));

    public static bool IsKnown(string id) => Find(id) is not null;
}

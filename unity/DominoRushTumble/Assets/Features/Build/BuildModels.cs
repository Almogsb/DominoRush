using System;
using System.Collections.Generic;

namespace DominoRush.Features.Build
{
    public static class BuildSchema
    {
        public const int Version = 1;
    }

    public static class BuildNodeKinds
    {
        public const string Start = "Start";
        public const string Path = "Path";
        public const string Branch = "Branch";
        public const string Finish = "Finish";
        public static readonly string[] All = { Start, Path, Branch, Finish };
        public static bool IsKnown(string kind) { return Array.IndexOf(All, kind) >= 0; }
    }

    public static class BuildGoalKinds
    {
        public const string ToppleAll = "ToppleAll";
        public const string ScoreAtLeast = "ScoreAtLeast";
        public const string GemsAtLeast = "GemsAtLeast";
        public static readonly string[] All = { ToppleAll, ScoreAtLeast, GemsAtLeast };
        public static bool IsKnown(string kind) { return Array.IndexOf(All, kind) >= 0; }
    }

    public sealed class BuildNode
    {
        public string Id;
        public int X;
        public int Y;
        public int Z;
        public string Kind;

        public BuildNode(string id, int x, int y, int z, string kind) { Id = id; X = x; Y = y; Z = z; Kind = kind; }
    }

    public sealed class BuildEdge
    {
        public int Slot;
        public string From;
        public string To;
        public bool Gate;
        public bool Branch;
        public bool Hazard;

        public BuildEdge(int slot, string from, string to, bool gate = false, bool branch = false, bool hazard = false)
        {
            Slot = slot; From = from; To = to; Gate = gate; Branch = branch; Hazard = hazard;
        }
    }

    public sealed class BuildStarGoal
    {
        public int Stars;
        public string Kind;
        public int Target;

        public BuildStarGoal(int stars, string kind, int target) { Stars = stars; Kind = kind; Target = target; }
    }

    public sealed class BuildLimits
    {
        public int MaxEvents = 512;
        public int MaxActivations = 256;
        public int MaxPlacements = 64;

        public static BuildLimits Default { get { return new BuildLimits(512, 256, 64); } }

        public BuildLimits(int maxEvents, int maxActivations, int maxPlacements)
        {
            MaxEvents = maxEvents; MaxActivations = maxActivations; MaxPlacements = maxPlacements;
        }
    }

    public sealed class BuildLevel
    {
        public int SchemaVersion;
        public string LevelId;
        public string WorldId;
        public int Chapter;
        public int LevelVersion;
        public string DisplayName;
        public int StoneBudget;
        public Dictionary<string, int> Inventory = new Dictionary<string, int>(StringComparer.Ordinal);
        public List<BuildNode> Nodes = new List<BuildNode>();
        public List<BuildEdge> Edges = new List<BuildEdge>();
        public List<int> GemSlots = new List<int>();
        public List<BuildStarGoal> Goals = new List<BuildStarGoal>();
        public List<BuildPlacement> Solution = new List<BuildPlacement>(); // a three-star board; hints come from it
        public BuildLimits Limits = BuildLimits.Default;

        public BuildNode FindNode(string id)
        {
            for (var i = 0; i < Nodes.Count; i++) if (string.Equals(Nodes[i].Id, id, StringComparison.Ordinal)) return Nodes[i];
            return null;
        }

        public BuildEdge FindEdge(int slot)
        {
            for (var i = 0; i < Edges.Count; i++) if (Edges[i].Slot == slot) return Edges[i];
            return null;
        }

        public BuildNode StartNode
        {
            get
            {
                for (var i = 0; i < Nodes.Count; i++) if (Nodes[i].Kind == BuildNodeKinds.Start) return Nodes[i];
                return null;
            }
        }

        public bool IsGemSlot(int slot) { return GemSlots.Contains(slot); }
    }

    public sealed class BuildStoneDefinition
    {
        public string Id;
        public string BuildRole;
        public string ToppleEffect;
        public BuildStoneDefinition(string id, string buildRole, string toppleEffect) { Id = id; BuildRole = buildRole; ToppleEffect = toppleEffect; }
    }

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

        public static readonly BuildStoneDefinition[] All =
        {
            new BuildStoneDefinition(Gold, "baseline connector", "+score per link"),
            new BuildStoneDefinition(Gem, "baseline connector", "drops a collectible gem"),
            new BuildStoneDefinition(Wild, "bridges one gap", "continues through one broken gap"),
            new BuildStoneDefinition(Fire, "standard", "ignites the next two stones"),
            new BuildStoneDefinition(Chain, "standard", "re-triggers the previous three stones"),
            new BuildStoneDefinition(Key, "unlocks a gate", "passes one gate without stopping"),
            new BuildStoneDefinition(Shield, "protects a node", "prevents one hazard stall"),
            new BuildStoneDefinition(Heavy, "heavier, shorter placement", "stronger impulse, reaches farther"),
            new BuildStoneDefinition(Bouncer, "allows a branch", "redirects the chain to a branch"),
            new BuildStoneDefinition(Mystery, "standard", "seeded bonus: score or gem, capped"),
        };

        public static BuildStoneDefinition Find(string id)
        {
            for (var i = 0; i < All.Length; i++) if (string.Equals(All[i].Id, id, StringComparison.Ordinal)) return All[i];
            return null;
        }

        public static bool IsKnown(string id) { return Find(id) != null; }
    }

    public sealed class BuildPlacement
    {
        public const string Forward = "forward";
        public const string Branch = "branch";

        public int Slot;
        public string StoneId;
        public string Orientation;

        public BuildPlacement(int slot, string stoneId, string orientation = Forward)
        {
            Slot = slot; StoneId = stoneId; Orientation = orientation ?? Forward;
        }

        public bool IsValidOrientation { get { return Orientation == Forward || Orientation == Branch; } }
    }

    public sealed class BuildError
    {
        public string Code;
        public string Message;
        public BuildError(string code, string message) { Code = code; Message = message; }
    }

    public sealed class BuildValidation
    {
        public List<BuildError> Errors;
        public bool IsValid { get { return Errors.Count == 0; } }
        public static BuildValidation Ok { get { return new BuildValidation(new List<BuildError>()); } }
        public BuildValidation(List<BuildError> errors) { Errors = errors ?? new List<BuildError>(); }
    }

    public sealed class BuildTimelineEvent
    {
        public int Sequence;
        public string NodeId;
        public int Slot;
        public int TimeMs;
        public string Direction;
        public int Impulse;
        public string Effect;
        public int ScoreDelta;

        public BuildTimelineEvent(int sequence, string nodeId, int slot, int timeMs, string direction, int impulse, string effect, int scoreDelta)
        {
            Sequence = sequence; NodeId = nodeId; Slot = slot; TimeMs = timeMs; Direction = direction; Impulse = impulse; Effect = effect; ScoreDelta = scoreDelta;
        }
    }

    public sealed class BuildStall
    {
        public string NodeId;
        public int Slot;
        public string Reason;
        public BuildStall(string nodeId, int slot, string reason) { NodeId = nodeId; Slot = slot; Reason = reason; }
    }

    public sealed class BuildToppleResult
    {
        public const string ToppledStatus = "toppled";
        public const string StalledStatus = "stalled";
        public const string RejectedStatus = "rejected";

        public string Status;
        public BuildValidation Validation;
        public string RunId;
        public string LevelId;
        public int LevelVersion;
        public string Seed;
        public List<BuildPlacement> Placements;
        public List<BuildTimelineEvent> Events;
        public List<BuildStall> Stalls;
        public int Score;
        public int Stars;
        public int Gems;
        public bool AllToppled;
        public int BridgesUsed;
        public int Replays;
        public string Hash;

        public bool IsSuccess { get { return Status == ToppledStatus; } }

        public BuildToppleResult(string status, BuildValidation validation, string runId, string levelId, int levelVersion, string seed,
            List<BuildPlacement> placements, List<BuildTimelineEvent> events, List<BuildStall> stalls,
            int score, int stars, int gems, bool allToppled, int bridgesUsed, int replays, string hash)
        {
            Status = status; Validation = validation; RunId = runId; LevelId = levelId; LevelVersion = levelVersion; Seed = seed;
            Placements = placements; Events = events; Stalls = stalls; Score = score; Stars = stars; Gems = gems;
            AllToppled = allToppled; BridgesUsed = bridgesUsed; Replays = replays; Hash = hash;
        }
    }

    public sealed class BuildGoldenVector
    {
        public string LevelId;
        public string WorldId;
        public int LevelVersion;
        public string Seed;
        public List<BuildPlacement> Placements = new List<BuildPlacement>();
        public string Status;
        public int Score;
        public int Stars;
        public int Gems;
        public bool AllToppled;
        public int BridgesUsed;
        public int Replays;
        public string Hash;
        public List<BuildTimelineEvent> Events = new List<BuildTimelineEvent>();
    }
}

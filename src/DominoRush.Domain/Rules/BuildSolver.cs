using System.Globalization;
using System.Text;

namespace DominoRush.Domain;

/// <summary>
/// The authoritative build/topple solver (master roadmap D7, 3.3, 5.1.1). It validates the placements against the
/// level, walks the guided path in a fixed rule order, applies the approved stone effects, and returns an ordered
/// timeline that Unity replays visually. Unity physics never changes the outcome.
/// <para>
/// Determinism: no clock and no ambient randomness. The only seed-dependent choice is a Mystery stone, and it is
/// resolved from the run seed and the activation index. Caps cut events at the same place for the same input, and the
/// hash binds the seed, level version, placements and committed outcome so a replay can be verified.
/// </para>
/// </summary>
public static class BuildSolver
{
    public const string GapReason = "gap";
    public const string GateReason = "gate-locked";
    public const string HazardReason = "hazard";
    public const string DeadEndReason = "dead-end";
    public const string CapReason = "cap";

    public const string BridgeEffect = "wild-bridge";
    public const string FireEffect = "fire-ignite";
    public const string FireFallEffect = "fire-fall";
    public const string ChainEffect = "chain-replay";
    public const string KeyEffect = "key-unlock";
    public const string ShieldEffect = "shield-absorb";
    public const string BranchEffect = "bouncer-branch";
    public const string MysteryScoreEffect = "mystery-score";
    public const string MysteryGemEffect = "mystery-gem";

    private const int StepMs = 220;
    private const int HeavyStepMs = 300;
    private const int IgniteDelayMs = 10;
    private const int ChainDelayMs = 20;

    /// <summary>Validates the level document itself; a corrupt level is a content bug, never a run outcome.</summary>
    public static BuildValidation ValidateLevel(BuildLevel level)
    {
        var errors = new List<BuildError>();
        if (level.SchemaVersion != BuildSchema.Version)
        {
            errors.Add(new BuildError("schema", string.Create(CultureInfo.InvariantCulture, $"schemaVersion {level.SchemaVersion} is not supported; this build reads {BuildSchema.Version}.")));
        }

        if (string.IsNullOrWhiteSpace(level.LevelId))
        {
            errors.Add(new BuildError("level-id", "levelId is required."));
        }

        if (string.IsNullOrWhiteSpace(level.WorldId))
        {
            errors.Add(new BuildError("world-id", "worldId is required."));
        }

        if (level.LevelVersion < 1)
        {
            errors.Add(new BuildError("level-version", "levelVersion must be at least 1."));
        }

        if (level.StoneBudget < 1)
        {
            errors.Add(new BuildError("budget", "stoneBudget must be at least 1."));
        }

        if (level.StoneBudget > level.Limits.MaxPlacements)
        {
            errors.Add(new BuildError("budget", string.Create(CultureInfo.InvariantCulture, $"stoneBudget {level.StoneBudget} exceeds the placement cap {level.Limits.MaxPlacements}.")));
        }

        if (level.Limits.MaxEvents < 1 || level.Limits.MaxActivations < 1 || level.Limits.MaxPlacements < 1)
        {
            errors.Add(new BuildError("limits", "limits must be positive."));
        }

        var nodeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in level.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id))
            {
                errors.Add(new BuildError("node-id", "Every node needs an id."));
                continue;
            }

            if (!nodeIds.Add(node.Id))
            {
                errors.Add(new BuildError("node-duplicate", string.Create(CultureInfo.InvariantCulture, $"Node '{node.Id}' is declared more than once.")));
            }

            if (!BuildNodeKinds.IsKnown(node.Kind))
            {
                errors.Add(new BuildError("node-kind", string.Create(CultureInfo.InvariantCulture, $"Node '{node.Id}' has unknown kind '{node.Kind}'.")));
            }
        }

        if (level.Nodes.Count(n => string.Equals(n.Kind, BuildNodeKinds.Start, StringComparison.Ordinal)) != 1)
        {
            errors.Add(new BuildError("start", "A level needs exactly one Start node."));
        }

        if (level.Nodes.Count(n => string.Equals(n.Kind, BuildNodeKinds.Finish, StringComparison.Ordinal)) < 1)
        {
            errors.Add(new BuildError("finish", "A level needs at least one Finish node."));
        }

        if (level.Edges.Count == 0)
        {
            errors.Add(new BuildError("edges", "A level needs at least one edge."));
        }

        var slots = new HashSet<int>();
        foreach (var edge in level.Edges)
        {
            if (edge.Slot < 0)
            {
                errors.Add(new BuildError("slot", string.Create(CultureInfo.InvariantCulture, $"Edge slot {edge.Slot} must not be negative.")));
            }

            if (edge.Slot >= level.Limits.MaxPlacements)
            {
                errors.Add(new BuildError("slot-cap", string.Create(CultureInfo.InvariantCulture, $"Edge slot {edge.Slot} exceeds the placement cap {level.Limits.MaxPlacements}.")));
            }

            if (!slots.Add(edge.Slot))
            {
                errors.Add(new BuildError("slot-duplicate", string.Create(CultureInfo.InvariantCulture, $"Edge slot {edge.Slot} is used more than once.")));
            }

            if (!nodeIds.Contains(edge.From) || !nodeIds.Contains(edge.To))
            {
                errors.Add(new BuildError("edge-node", string.Create(CultureInfo.InvariantCulture, $"Edge slot {edge.Slot} references an unknown node.")));
            }

            if (string.Equals(edge.From, edge.To, StringComparison.Ordinal))
            {
                errors.Add(new BuildError("edge-loop", string.Create(CultureInfo.InvariantCulture, $"Edge slot {edge.Slot} loops back to '{edge.From}'.")));
            }
        }

        foreach (int slot in level.GemSlots)
        {
            if (level.FindEdge(slot) is null)
            {
                errors.Add(new BuildError("gem-slot", string.Create(CultureInfo.InvariantCulture, $"Gem slot {slot} is not an edge slot.")));
            }
        }

        if (level.Goals.Count is < 1 or > 3)
        {
            errors.Add(new BuildError("goals", "A level needs one to three star goals."));
        }

        int expectedStar = 1;
        foreach (var goal in level.Goals.OrderBy(g => g.Stars))
        {
            if (goal.Stars != expectedStar)
            {
                errors.Add(new BuildError("goal-stars", string.Create(CultureInfo.InvariantCulture, $"Star goals must be 1, 2, 3 in order; found {goal.Stars} where {expectedStar} was expected.")));
            }

            expectedStar = goal.Stars + 1;
            if (!BuildGoalKinds.IsKnown(goal.Kind))
            {
                errors.Add(new BuildError("goal-kind", string.Create(CultureInfo.InvariantCulture, $"Goal '{goal.Kind}' is unknown.")));
            }

            if (goal.Kind != BuildGoalKinds.ToppleAll && goal.Target < 1)
            {
                errors.Add(new BuildError("goal-target", string.Create(CultureInfo.InvariantCulture, $"Goal '{goal.Kind}' needs a positive target.")));
            }
        }

        if (!Reachable(level, nodeIds))
        {
            errors.Add(new BuildError("connectivity", "Every node must be reachable from the Start node."));
        }

        return errors.Count == 0 ? BuildValidation.Ok : new BuildValidation(errors);
    }

    /// <summary>Validates a submitted run: budget, slot, stone inventory and orientation.</summary>
    public static BuildValidation ValidateRun(BuildLevel level, IReadOnlyList<BuildPlacement> placements)
    {
        var errors = new List<BuildError>();
        if (!ValidateLevel(level).IsValid)
        {
            errors.Add(new BuildError("level", "The level is invalid."));
            return new BuildValidation(errors);
        }

        if (placements.Count == 0)
        {
            errors.Add(new BuildError("empty", "At least one stone must be placed."));
        }

        if (placements.Count > level.StoneBudget)
        {
            errors.Add(new BuildError("budget", string.Create(CultureInfo.InvariantCulture, $"{placements.Count} placements exceed the stone budget {level.StoneBudget}.")));
        }

        if (placements.Count > level.Limits.MaxPlacements)
        {
            errors.Add(new BuildError("budget-cap", string.Create(CultureInfo.InvariantCulture, $"{placements.Count} placements exceed the placement cap {level.Limits.MaxPlacements}.")));
        }

        var usedSlots = new HashSet<int>();
        var usedStones = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var placement in placements)
        {
            if (level.FindEdge(placement.Slot) is null)
            {
                errors.Add(new BuildError("slot", string.Create(CultureInfo.InvariantCulture, $"Slot {placement.Slot} does not exist in this level.")));
            }

            if (!usedSlots.Add(placement.Slot))
            {
                errors.Add(new BuildError("slot-duplicate", string.Create(CultureInfo.InvariantCulture, $"Slot {placement.Slot} is placed more than once.")));
            }

            if (!BuildStones.IsKnown(placement.StoneId))
            {
                errors.Add(new BuildError("stone", string.Create(CultureInfo.InvariantCulture, $"Stone '{placement.StoneId}' is not one of the ten build stones.")));
            }
            else
            {
                usedStones.TryGetValue(placement.StoneId, out int used);
                usedStones[placement.StoneId] = used + 1;
            }

            if (!placement.IsValidOrientation)
            {
                errors.Add(new BuildError("orientation", string.Create(CultureInfo.InvariantCulture, $"Orientation '{placement.Orientation}' is not forward or branch.")));
            }
        }

        foreach (var (stoneId, used) in usedStones)
        {
            level.Inventory.TryGetValue(stoneId, out int available);
            if (used > available)
            {
                errors.Add(new BuildError("inventory", string.Create(CultureInfo.InvariantCulture, $"Stone '{stoneId}' is used {used} time(s) but the level grants {available}.")));
            }
        }

        return errors.Count == 0 ? BuildValidation.Ok : new BuildValidation(errors);
    }

    /// <summary>
    /// Resolves a run. An invalid level or run is rejected with errors and never produces a partial timeline. A valid
    /// run that stops early is <c>stalled</c>; a completed one is <c>toppled</c>.
    /// </summary>
    public static BuildToppleResult Resolve(BuildLevel level, IReadOnlyList<BuildPlacement> placements, string seed, string runId)
    {
        var validation = ValidateRun(level, placements);
        var ordered = placements.OrderBy(p => p.Slot).ToList();
        if (!validation.IsValid)
        {
            return new BuildToppleResult(
                BuildToppleResult.RejectedStatus, validation, runId, level.LevelId, level.LevelVersion, seed, ordered,
                [], [], 0, 0, 0, false, 0, 0, Hash(level, ordered, seed, 0, 0, BuildToppleResult.RejectedStatus));
        }

        var run = new Run(level, ordered, seed);
        run.Execute();
        return run.Result(runId);
    }

    /// <summary>
    /// The outcome fingerprint: seed, level identity, placements and committed result. A replay must reproduce it;
    /// a mismatch is a P0 parity break, not a balance change.
    /// </summary>
    public static string Hash(BuildLevel level, IReadOnlyList<BuildPlacement> placements, string seed, int score, int stars, string status)
    {
        var text = new StringBuilder();
        text.Append(seed).Append('|')
            .Append(level.LevelId).Append('|')
            .Append(level.LevelVersion.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(score.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(stars.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(status).Append('|');
        foreach (var placement in placements.OrderBy(p => p.Slot))
        {
            text.Append(placement.Slot.ToString(CultureInfo.InvariantCulture)).Append(':')
                .Append(placement.StoneId).Append(':')
                .Append(placement.Orientation).Append(';');
        }

        return Fnv(text.ToString());
    }

    private static bool Reachable(BuildLevel level, IReadOnlySet<string> nodeIds)
    {
        var start = level.StartNode;
        if (start is null)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal) { start.Id };
        var queue = new Queue<string>();
        queue.Enqueue(start.Id);
        while (queue.Count > 0)
        {
            string current = queue.Dequeue();
            foreach (var edge in level.Edges.Where(e => string.Equals(e.From, current, StringComparison.Ordinal)))
            {
                if (seen.Add(edge.To))
                {
                    queue.Enqueue(edge.To);
                }
            }
        }

        return nodeIds.All(seen.Contains);
    }

    private static string Fnv(string text)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in text)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        return hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static ulong Mix(string seed, int index)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in seed)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        ulong x = hash + (0x9E3779B97F4A7C15UL * (ulong)(uint)(index + 1));
        x ^= x >> 30;
        x *= 0xBF58476D1CE4E5B9UL;
        x ^= x >> 27;
        x *= 0x94D049BB133111EBUL;
        x ^= x >> 31;
        return x;
    }

    /// <summary>The stateful walk; everything it needs is the level, the ordered placements and the seed.</summary>
    private sealed class Run(BuildLevel level, IReadOnlyList<BuildPlacement> placements, string seed)
    {
        private readonly Dictionary<int, BuildPlacement> _bySlot = placements.ToDictionary(p => p.Slot, p => p, EqualityComparer<int>.Default);
        private readonly Dictionary<string, List<BuildEdge>> _outgoing = level.Nodes.ToDictionary(
            n => n.Id,
            n => level.Edges.Where(e => string.Equals(e.From, n.Id, StringComparison.Ordinal)).OrderBy(e => e.Branch).ThenBy(e => e.Slot).ToList(),
            StringComparer.Ordinal);
        private readonly List<BuildTimelineEvent> _events = [];
        private readonly List<BuildStall> _stalls = [];
        private readonly List<(int Slot, string StoneId)> _activated = [];
        private readonly HashSet<int> _visitedSlots = [];
        private readonly Dictionary<int, int> _ignited = [];

        private int _score;
        private int _gems;
        private int _bridges;
        private int _replays;
        private int _keys;
        private int _shields;
        private int _bridgesUsed;
        private int _timeMs;
        private bool _redirect;
        private bool _finished;
        private bool _stalled;

        public void Execute()
        {
            var start = level.StartNode!;
            string node = start.Id;
            if (string.Equals(start.Kind, BuildNodeKinds.Finish, StringComparison.Ordinal))
            {
                _finished = true;
                return;
            }

            while (!_finished && !_stalled)
            {
                var candidates = _outgoing.TryGetValue(node, out var outgoing)
                    ? outgoing.Where(e => !_visitedSlots.Contains(e.Slot)).ToList()
                    : [];
                if (candidates.Count == 0)
                {
                    if (string.Equals(level.FindNode(node)?.Kind, BuildNodeKinds.Finish, StringComparison.Ordinal))
                    {
                        _finished = true;
                    }
                    else
                    {
                        Stall(node, -1, DeadEndReason);
                    }

                    break;
                }

                var edge = Pick(candidates);
                _visitedSlots.Add(edge.Slot);
                string direction = edge.Branch ? BuildPlacement.Branch : BuildPlacement.Forward;

                if (!_bySlot.TryGetValue(edge.Slot, out var placement))
                {
                    if (_bridges > 0)
                    {
                        _bridges--;
                        _bridgesUsed++;
                        AddEvent(node, edge.Slot, direction, 1, BridgeEffect, 5);
                        _score += 5;
                        _timeMs += StepMs;
                        node = edge.To;
                        continue;
                    }

                    Stall(node, edge.Slot, GapReason);
                    break;
                }

                if (edge.Hazard)
                {
                    if (_shields > 0)
                    {
                        _shields--;
                        AddEvent(node, edge.Slot, direction, 1, ShieldEffect, 0);
                    }
                    else
                    {
                        Stall(node, edge.Slot, HazardReason);
                        break;
                    }
                }

                if (edge.Gate)
                {
                    if (_keys > 0)
                    {
                        _keys--;
                        AddEvent(node, edge.Slot, direction, 1, KeyEffect, 2);
                        _score += 2;
                    }
                    else
                    {
                        Stall(node, edge.Slot, GateReason);
                        break;
                    }
                }

                Activate(node, edge, placement, direction);
                if (_stalled)
                {
                    break;
                }

                node = edge.To;
                if (string.Equals(level.FindNode(node)?.Kind, BuildNodeKinds.Finish, StringComparison.Ordinal))
                {
                    _finished = true;
                }
            }
        }

        public BuildToppleResult Result(string runId)
        {
            string status = _finished && _stalls.Count == 0 ? BuildToppleResult.ToppledStatus : BuildToppleResult.StalledStatus;
            bool allToppled = _finished && _stalls.Count == 0;
            int stars = Stars(allToppled);
            return new BuildToppleResult(
                status,
                BuildValidation.Ok,
                runId,
                level.LevelId,
                level.LevelVersion,
                seed,
                placements,
                _events,
                _stalls,
                _score,
                stars,
                _gems,
                allToppled,
                _bridgesUsed,
                _replays,
                Hash(level, placements, seed, _score, stars, status));
        }

        private BuildEdge Pick(IReadOnlyList<BuildEdge> candidates)
        {
            if (_redirect)
            {
                _redirect = false;
                var branch = candidates.FirstOrDefault(e => e.Branch);
                if (branch is not null)
                {
                    return branch;
                }
            }

            return candidates.FirstOrDefault(e => !e.Branch) ?? candidates[0];
        }

        private void Activate(string node, BuildEdge edge, BuildPlacement placement, string direction)
        {
            if (_events.Count >= level.Limits.MaxEvents || _activated.Count >= level.Limits.MaxActivations)
            {
                Stall(node, edge.Slot, CapReason);
                return;
            }

            var stone = BuildStones.Find(placement.StoneId)!;
            bool ignited = _ignited.Remove(edge.Slot, out int igniteTime);
            int time = ignited ? Math.Max(_timeMs, igniteTime) : _timeMs + StepMs;
            _timeMs = time;
            int impulse = string.Equals(stone.Id, BuildStones.Heavy, StringComparison.Ordinal) ? 3 : 1;
            _activated.Add((edge.Slot, stone.Id));
            _score += 10;
            AddEventAt(time, node, edge.Slot, direction, impulse, "ability:" + stone.Id, 10);

            if (level.IsGemSlot(edge.Slot))
            {
                _gems++;
                _score += 20;
            }

            switch (stone.Id)
            {
                case BuildStones.Gem:
                    _gems++;
                    _score += 15;
                    break;
                case BuildStones.Wild:
                    _bridges++;
                    break;
                case BuildStones.Fire:
                    Ignite(node, edge, direction);
                    break;
                case BuildStones.Chain:
                    Replay(node, edge, direction);
                    break;
                case BuildStones.Key:
                    _keys++;
                    break;
                case BuildStones.Shield:
                    _shields++;
                    break;
                case BuildStones.Heavy:
                    _score += 10;
                    _timeMs += HeavyStepMs - StepMs;
                    break;
                case BuildStones.Bouncer:
                    _redirect = true;
                    break;
                case BuildStones.Mystery:
                    Mystery(node, edge.Slot, direction);
                    break;
                default:
                    break;
            }
        }

        /// <summary>Fire: the next two placed stones on the main path fall at the same beat, one level deep only.</summary>
        private void Ignite(string node, BuildEdge fired, string direction)
        {
            var targets = new List<BuildEdge>();
            string current = fired.To;
            while (targets.Count < 2 && _outgoing.TryGetValue(current, out var outgoing))
            {
                var next = outgoing.FirstOrDefault(e => !e.Branch && !_visitedSlots.Contains(e.Slot) && _bySlot.ContainsKey(e.Slot));
                if (next is null)
                {
                    break;
                }

                targets.Add(next);
                current = next.To;
            }

            foreach (var target in targets)
            {
                _ignited[target.Slot] = _timeMs + IgniteDelayMs;
                AddEventAt(_timeMs + IgniteDelayMs, target.From, target.Slot, direction, 1, FireEffect, 8);
                _score += 8;
            }

            if (targets.Count > 0)
            {
                AddEventAt(_timeMs, node, fired.Slot, direction, 1, "fire-burst", 0);
            }
        }

        /// <summary>Chain: re-triggers the previous three activated stones for a fixed combo bonus; never re-fires them.</summary>
        private void Replay(string node, BuildEdge edge, string direction)
        {
            int count = Math.Min(3, _activated.Count - 1);
            for (int i = 1; i <= count; i++)
            {
                var previous = _activated[_activated.Count - 1 - i];
                AddEventAt(_timeMs + (ChainDelayMs * i), node, previous.Slot, direction, 1, ChainEffect, 6);
                _score += 6;
                _replays++;
            }
        }

        /// <summary>Mystery: one seeded bonus, capped at one per run, drawn from the activation index.</summary>
        private void Mystery(string node, int slot, string direction)
        {
            ulong roll = Mix(seed, _activated.Count) % 100;
            if (roll < 50)
            {
                _score += 15;
                AddEventAt(_timeMs, node, slot, direction, 1, MysteryScoreEffect, 15);
            }
            else if (roll < 80)
            {
                _gems++;
                _score += 10;
                AddEventAt(_timeMs, node, slot, direction, 1, MysteryGemEffect, 10);
            }
            else
            {
                _score += 30;
                AddEventAt(_timeMs, node, slot, direction, 1, MysteryScoreEffect, 30);
            }
        }

        private int Stars(bool allToppled)
        {
            int stars = 0;
            foreach (var goal in level.Goals.OrderBy(g => g.Stars))
            {
                bool satisfied = goal.Kind switch
                {
                    BuildGoalKinds.ToppleAll => allToppled,
                    BuildGoalKinds.ScoreAtLeast => _score >= goal.Target,
                    BuildGoalKinds.GemsAtLeast => _gems >= goal.Target,
                    _ => false,
                };
                if (!satisfied)
                {
                    break;
                }

                stars = goal.Stars;
            }

            return stars;
        }

        private void Stall(string node, int slot, string reason)
        {
            _stalls.Add(new BuildStall(node, slot, reason));
            _stalled = true;
        }

        private void AddEvent(string node, int slot, string direction, int impulse, string effect, int delta) =>
            AddEventAt(_timeMs, node, slot, direction, impulse, effect, delta);

        private void AddEventAt(int time, string node, int slot, string direction, int impulse, string effect, int delta)
        {
            if (_events.Count >= level.Limits.MaxEvents)
            {
                return;
            }

            _events.Add(new BuildTimelineEvent(_events.Count, node, slot, time, direction, impulse, effect, delta));
        }
    }
}

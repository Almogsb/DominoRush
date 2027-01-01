using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DominoRush.Features.Build
{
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

        public static BuildValidation ValidateLevel(BuildLevel level)
        {
            var errors = new List<BuildError>();
            if (level == null)
            {
                errors.Add(new BuildError("level", "The level is missing."));
                return new BuildValidation(errors);
            }

            if (level.SchemaVersion != BuildSchema.Version) errors.Add(new BuildError("schema", "schemaVersion " + level.SchemaVersion + " is not supported; this build reads " + BuildSchema.Version + "."));
            if (string.IsNullOrEmpty(level.LevelId) || level.LevelId.Trim().Length == 0) errors.Add(new BuildError("level-id", "levelId is required."));
            if (string.IsNullOrEmpty(level.WorldId) || level.WorldId.Trim().Length == 0) errors.Add(new BuildError("world-id", "worldId is required."));
            if (level.LevelVersion < 1) errors.Add(new BuildError("level-version", "levelVersion must be at least 1."));
            if (level.StoneBudget < 1) errors.Add(new BuildError("budget", "stoneBudget must be at least 1."));
            if (level.Limits == null || level.Limits.MaxEvents < 1 || level.Limits.MaxActivations < 1 || level.Limits.MaxPlacements < 1) errors.Add(new BuildError("limits", "limits must be positive."));
            else if (level.StoneBudget > level.Limits.MaxPlacements) errors.Add(new BuildError("budget", "stoneBudget " + level.StoneBudget + " exceeds the placement cap " + level.Limits.MaxPlacements + "."));

            var nodeIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in level.Nodes)
            {
                if (string.IsNullOrEmpty(node.Id) || node.Id.Trim().Length == 0) { errors.Add(new BuildError("node-id", "Every node needs an id.")); continue; }
                if (!nodeIds.Add(node.Id)) errors.Add(new BuildError("node-duplicate", "Node '" + node.Id + "' is declared more than once."));
                if (!BuildNodeKinds.IsKnown(node.Kind)) errors.Add(new BuildError("node-kind", "Node '" + node.Id + "' has unknown kind '" + node.Kind + "'."));
            }

            var starts = 0;
            var finishes = 0;
            foreach (var node in level.Nodes)
            {
                if (node.Kind == BuildNodeKinds.Start) starts++;
                if (node.Kind == BuildNodeKinds.Finish) finishes++;
            }

            if (starts != 1) errors.Add(new BuildError("start", "A level needs exactly one Start node."));
            if (finishes < 1) errors.Add(new BuildError("finish", "A level needs at least one Finish node."));
            if (level.Edges.Count == 0) errors.Add(new BuildError("edges", "A level needs at least one edge."));

            var slots = new HashSet<int>();
            foreach (var edge in level.Edges)
            {
                if (edge.Slot < 0) errors.Add(new BuildError("slot", "Edge slot " + edge.Slot + " must not be negative."));
                if (level.Limits != null && edge.Slot >= level.Limits.MaxPlacements) errors.Add(new BuildError("slot-cap", "Edge slot " + edge.Slot + " exceeds the placement cap " + level.Limits.MaxPlacements + "."));
                if (!slots.Add(edge.Slot)) errors.Add(new BuildError("slot-duplicate", "Edge slot " + edge.Slot + " is used more than once."));
                if (!nodeIds.Contains(edge.From) || !nodeIds.Contains(edge.To)) errors.Add(new BuildError("edge-node", "Edge slot " + edge.Slot + " references an unknown node."));
                if (string.Equals(edge.From, edge.To, StringComparison.Ordinal)) errors.Add(new BuildError("edge-loop", "Edge slot " + edge.Slot + " loops back to '" + edge.From + "'."));
            }

            foreach (var slot in level.GemSlots)
            {
                if (level.FindEdge(slot) == null) errors.Add(new BuildError("gem-slot", "Gem slot " + slot + " is not an edge slot."));
            }

            if (level.Goals.Count < 1 || level.Goals.Count > 3) errors.Add(new BuildError("goals", "A level needs one to three star goals."));
            var orderedGoals = new List<BuildStarGoal>(level.Goals);
            orderedGoals.Sort((a, b) => a.Stars.CompareTo(b.Stars));
            var expectedStar = 1;
            foreach (var goal in orderedGoals)
            {
                if (goal.Stars != expectedStar) errors.Add(new BuildError("goal-stars", "Star goals must be 1, 2, 3 in order; found " + goal.Stars + " where " + expectedStar + " was expected."));
                expectedStar = goal.Stars + 1;
                if (!BuildGoalKinds.IsKnown(goal.Kind)) errors.Add(new BuildError("goal-kind", "Goal '" + goal.Kind + "' is unknown."));
                if (goal.Kind != BuildGoalKinds.ToppleAll && goal.Target < 1) errors.Add(new BuildError("goal-target", "Goal '" + goal.Kind + "' needs a positive target."));
            }

            if (!Reachable(level, nodeIds)) errors.Add(new BuildError("connectivity", "Every node must be reachable from the Start node."));
            return errors.Count == 0 ? BuildValidation.Ok : new BuildValidation(errors);
        }

        public static BuildValidation ValidateRun(BuildLevel level, IList<BuildPlacement> placements)
        {
            var errors = new List<BuildError>();
            if (!ValidateLevel(level).IsValid)
            {
                errors.Add(new BuildError("level", "The level is invalid."));
                return new BuildValidation(errors);
            }

            if (placements == null || placements.Count == 0) errors.Add(new BuildError("empty", "At least one stone must be placed."));
            if (placements != null && placements.Count > level.StoneBudget) errors.Add(new BuildError("budget", placements.Count + " placements exceed the stone budget " + level.StoneBudget + "."));
            if (placements != null && placements.Count > level.Limits.MaxPlacements) errors.Add(new BuildError("budget-cap", placements.Count + " placements exceed the placement cap " + level.Limits.MaxPlacements + "."));

            var usedSlots = new HashSet<int>();
            var usedStones = new Dictionary<string, int>(StringComparer.Ordinal);
            if (placements != null)
            {
                foreach (var placement in placements)
                {
                    if (placement == null) continue;
                    if (level.FindEdge(placement.Slot) == null) errors.Add(new BuildError("slot", "Slot " + placement.Slot + " does not exist in this level."));
                    if (!usedSlots.Add(placement.Slot)) errors.Add(new BuildError("slot-duplicate", "Slot " + placement.Slot + " is placed more than once."));
                    if (!BuildStones.IsKnown(placement.StoneId)) errors.Add(new BuildError("stone", "Stone '" + placement.StoneId + "' is not one of the ten build stones."));
                    else
                    {
                        int used;
                        usedStones.TryGetValue(placement.StoneId, out used);
                        usedStones[placement.StoneId] = used + 1;
                    }

                    if (!placement.IsValidOrientation) errors.Add(new BuildError("orientation", "Orientation '" + placement.Orientation + "' is not forward or branch."));
                }

                foreach (var pair in usedStones)
                {
                    int available;
                    if (!level.Inventory.TryGetValue(pair.Key, out available)) available = 0;
                    if (pair.Value > available) errors.Add(new BuildError("inventory", "Stone '" + pair.Key + "' is used " + pair.Value + " time(s) but the level grants " + available + "."));
                }
            }

            return errors.Count == 0 ? BuildValidation.Ok : new BuildValidation(errors);
        }

        public static BuildToppleResult Resolve(BuildLevel level, IList<BuildPlacement> placements, string seed, string runId)
        {
            var validation = ValidateRun(level, placements);
            var ordered = new List<BuildPlacement>();
            if (placements != null) foreach (var p in placements) if (p != null) ordered.Add(p);
            ordered.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            if (!validation.IsValid)
            {
                return new BuildToppleResult(BuildToppleResult.RejectedStatus, validation, runId, level.LevelId, level.LevelVersion, seed, ordered,
                    new List<BuildTimelineEvent>(), new List<BuildStall>(), 0, 0, 0, false, 0, 0, Hash(level, ordered, seed, 0, 0, BuildToppleResult.RejectedStatus));
            }

            var run = new Run(level, ordered, seed ?? string.Empty);
            run.Execute();
            return run.Result(runId);
        }

        // What one replay event adds to the score and gem counters. The event itself carries only the base score
        // (shared with the server); gem spots, Gem and Heavy stones add their bonus here, so the live counters end at the result.
        public static void LiveGain(BuildLevel level, BuildTimelineEvent ev, out int score, out int gems)
        {
            score = ev.ScoreDelta;
            gems = ev.Effect == MysteryGemEffect ? 1 : 0;
            if (ev.Effect == null || !ev.Effect.StartsWith("ability:", StringComparison.Ordinal)) return;
            if (level.IsGemSlot(ev.Slot)) { score += 20; gems++; }
            if (ev.Effect == "ability:" + BuildStones.Gem) { score += 15; gems++; }
            if (ev.Effect == "ability:" + BuildStones.Heavy) score += 10;
        }

        public static string Hash(BuildLevel level, IList<BuildPlacement> placements, string seed, int score, int stars, string status)
        {
            var ordered = new List<BuildPlacement>();
            if (placements != null) foreach (var p in placements) if (p != null) ordered.Add(p);
            ordered.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            var text = new StringBuilder();
            text.Append(seed ?? string.Empty).Append('|')
                .Append(level.LevelId).Append('|')
                .Append(level.LevelVersion.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(score.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(stars.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(status).Append('|');
            foreach (var placement in ordered)
            {
                text.Append(placement.Slot.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(placement.StoneId).Append(':')
                    .Append(placement.Orientation).Append(';');
            }

            return Fnv(text.ToString());
        }

        private static bool Reachable(BuildLevel level, HashSet<string> nodeIds)
        {
            var start = level.StartNode;
            if (start == null) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal) { start.Id };
            var queue = new Queue<string>();
            queue.Enqueue(start.Id);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var edge in level.Edges)
                {
                    if (edge.From == current && seen.Add(edge.To)) queue.Enqueue(edge.To);
                }
            }

            foreach (var id in nodeIds) if (!seen.Contains(id)) return false;
            return true;
        }

        private static string Fnv(string text)
        {
            ulong hash = 14695981039346656037UL;
            for (var i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 1099511628211UL;
            }

            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        private static ulong Mix(string seed, int index)
        {
            ulong hash = 14695981039346656037UL;
            if (seed != null)
            {
                for (var i = 0; i < seed.Length; i++)
                {
                    hash ^= seed[i];
                    hash *= 1099511628211UL;
                }
            }

            ulong x = unchecked(hash + (0x9E3779B97F4A7C15UL * (ulong)(uint)(index + 1)));
            x ^= x >> 30;
            x = unchecked(x * 0xBF58476D1CE4E5B9UL);
            x ^= x >> 27;
            x = unchecked(x * 0x94D049BB133111EBUL);
            x ^= x >> 31;
            return x;
        }

        private sealed class Run
        {
            private readonly BuildLevel level;
            private readonly List<BuildPlacement> placements;
            private readonly string seed;
            private readonly Dictionary<int, BuildPlacement> bySlot = new Dictionary<int, BuildPlacement>();
            private readonly Dictionary<string, List<BuildEdge>> outgoing = new Dictionary<string, List<BuildEdge>>(StringComparer.Ordinal);
            private readonly List<BuildTimelineEvent> events = new List<BuildTimelineEvent>();
            private readonly List<BuildStall> stalls = new List<BuildStall>();
            private readonly List<BuildPlacement> activated = new List<BuildPlacement>();
            private readonly HashSet<int> visitedSlots = new HashSet<int>();
            private readonly Dictionary<int, int> ignited = new Dictionary<int, int>();

            private int score;
            private int gems;
            private int bridges;
            private int replays;
            private int keys;
            private int shields;
            private int bridgesUsed;
            private int timeMs;
            private bool redirect;
            private bool finished;
            private bool stalled;

            public Run(BuildLevel level, List<BuildPlacement> placements, string seed)
            {
                this.level = level;
                this.placements = placements;
                this.seed = seed ?? string.Empty;
                foreach (var p in placements) bySlot[p.Slot] = p;
                foreach (var node in level.Nodes)
                {
                    var list = new List<BuildEdge>();
                    foreach (var edge in level.Edges) if (edge.From == node.Id) list.Add(edge);
                    list.Sort((a, b) =>
                    {
                        var cmp = a.Branch.CompareTo(b.Branch);
                        return cmp != 0 ? cmp : a.Slot.CompareTo(b.Slot);
                    });
                    outgoing[node.Id] = list;
                }
            }

            public void Execute()
            {
                var start = level.StartNode;
                var node = start.Id;
                if (start.Kind == BuildNodeKinds.Finish) { finished = true; return; }

                while (!finished && !stalled)
                {
                    var candidates = new List<BuildEdge>();
                    List<BuildEdge> list;
                    if (outgoing.TryGetValue(node, out list))
                    {
                        foreach (var e in list) if (!visitedSlots.Contains(e.Slot)) candidates.Add(e);
                    }

                    if (candidates.Count == 0)
                    {
                        var kind = level.FindNode(node);
                        if (kind != null && kind.Kind == BuildNodeKinds.Finish) finished = true;
                        else Stall(node, -1, DeadEndReason);
                        break;
                    }

                    var edge = Pick(candidates);
                    visitedSlots.Add(edge.Slot);
                    var direction = edge.Branch ? BuildPlacement.Branch : BuildPlacement.Forward;

                    BuildPlacement placement;
                    if (!bySlot.TryGetValue(edge.Slot, out placement) || placement == null)
                    {
                        if (bridges > 0)
                        {
                            bridges--;
                            bridgesUsed++;
                            AddEvent(node, edge.Slot, direction, 1, BridgeEffect, 5);
                            score += 5;
                            timeMs += StepMs;
                            node = edge.To;
                            continue;
                        }

                        Stall(node, edge.Slot, GapReason);
                        break;
                    }

                    if (edge.Hazard)
                    {
                        if (shields > 0)
                        {
                            shields--;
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
                        if (keys > 0)
                        {
                            keys--;
                            AddEvent(node, edge.Slot, direction, 1, KeyEffect, 2);
                            score += 2;
                        }
                        else
                        {
                            Stall(node, edge.Slot, GateReason);
                            break;
                        }
                    }

                    Activate(node, edge, placement, direction);
                    if (stalled) break;
                    node = edge.To;
                    var nodeDef = level.FindNode(node);
                    if (nodeDef != null && nodeDef.Kind == BuildNodeKinds.Finish) finished = true;
                }
            }

            public BuildToppleResult Result(string runId)
            {
                var status = finished && stalls.Count == 0 ? BuildToppleResult.ToppledStatus : BuildToppleResult.StalledStatus;
                var allToppled = finished && stalls.Count == 0;
                var stars = Stars(allToppled);
                return new BuildToppleResult(status, BuildValidation.Ok, runId, level.LevelId, level.LevelVersion, seed, placements,
                    events, stalls, score, stars, gems, allToppled, bridgesUsed, replays, Hash(level, placements, seed, score, stars, status));
            }

            private BuildEdge Pick(List<BuildEdge> candidates)
            {
                if (redirect)
                {
                    redirect = false;
                    foreach (var e in candidates) if (e.Branch) return e;
                }

                foreach (var e in candidates) if (!e.Branch) return e;
                return candidates[0];
            }

            private void Activate(string node, BuildEdge edge, BuildPlacement placement, string direction)
            {
                if (events.Count >= level.Limits.MaxEvents || activated.Count >= level.Limits.MaxActivations)
                {
                    Stall(node, edge.Slot, CapReason);
                    return;
                }

                var stone = BuildStones.Find(placement.StoneId);
                int igniteTime;
                var ignitedNow = ignited.TryGetValue(edge.Slot, out igniteTime);
                if (ignitedNow) ignited.Remove(edge.Slot);
                var time = ignitedNow ? Math.Max(timeMs, igniteTime) : timeMs + StepMs;
                timeMs = time;
                var impulse = stone.Id == BuildStones.Heavy ? 3 : 1;
                activated.Add(new BuildPlacement(edge.Slot, stone.Id, placement.Orientation));
                score += 10;
                AddEventAt(time, node, edge.Slot, direction, impulse, "ability:" + stone.Id, 10);

                if (level.IsGemSlot(edge.Slot))
                {
                    gems++;
                    score += 20;
                }

                switch (stone.Id)
                {
                    case BuildStones.Gem:
                        gems++;
                        score += 15;
                        break;
                    case BuildStones.Wild:
                        bridges++;
                        break;
                    case BuildStones.Fire:
                        Ignite(node, edge, direction);
                        break;
                    case BuildStones.Chain:
                        Replay(node, edge, direction);
                        break;
                    case BuildStones.Key:
                        keys++;
                        break;
                    case BuildStones.Shield:
                        shields++;
                        break;
                    case BuildStones.Heavy:
                        score += 10;
                        timeMs += HeavyStepMs - StepMs;
                        break;
                    case BuildStones.Bouncer:
                        redirect = true;
                        break;
                    case BuildStones.Mystery:
                        Mystery(node, edge.Slot, direction);
                        break;
                }
            }

            private void Ignite(string node, BuildEdge fired, string direction)
            {
                var targets = new List<BuildEdge>();
                var current = fired.To;
                while (targets.Count < 2)
                {
                    List<BuildEdge> list;
                    if (!outgoing.TryGetValue(current, out list)) break;
                    BuildEdge next = null;
                    foreach (var e in list)
                    {
                        if (!e.Branch && !visitedSlots.Contains(e.Slot) && bySlot.ContainsKey(e.Slot)) { next = e; break; }
                    }

                    if (next == null) break;
                    targets.Add(next);
                    current = next.To;
                }

                foreach (var target in targets)
                {
                    ignited[target.Slot] = timeMs + IgniteDelayMs;
                    AddEventAt(timeMs + IgniteDelayMs, target.From, target.Slot, direction, 1, FireEffect, 8);
                    score += 8;
                }

                if (targets.Count > 0) AddEventAt(timeMs, node, fired.Slot, direction, 1, "fire-burst", 0);
            }

            private void Replay(string node, BuildEdge edge, string direction)
            {
                var count = Math.Min(3, activated.Count - 1);
                for (var i = 1; i <= count; i++)
                {
                    var previous = activated[activated.Count - 1 - i];
                    AddEventAt(timeMs + (ChainDelayMs * i), node, previous.Slot, direction, 1, ChainEffect, 6);
                    score += 6;
                    replays++;
                }
            }

            private void Mystery(string node, int slot, string direction)
            {
                var roll = Mix(seed, activated.Count) % 100;
                if (roll < 50)
                {
                    score += 15;
                    AddEventAt(timeMs, node, slot, direction, 1, MysteryScoreEffect, 15);
                }
                else if (roll < 80)
                {
                    gems++;
                    score += 10;
                    AddEventAt(timeMs, node, slot, direction, 1, MysteryGemEffect, 10);
                }
                else
                {
                    score += 30;
                    AddEventAt(timeMs, node, slot, direction, 1, MysteryScoreEffect, 30);
                }
            }

            private int Stars(bool allToppled)
            {
                var stars = 0;
                var ordered = new List<BuildStarGoal>(level.Goals);
                ordered.Sort((a, b) => a.Stars.CompareTo(b.Stars));
                foreach (var goal in ordered)
                {
                    bool satisfied;
                    if (goal.Kind == BuildGoalKinds.ToppleAll) satisfied = allToppled;
                    else if (goal.Kind == BuildGoalKinds.ScoreAtLeast) satisfied = score >= goal.Target;
                    else if (goal.Kind == BuildGoalKinds.GemsAtLeast) satisfied = gems >= goal.Target;
                    else satisfied = false;
                    if (!satisfied) break;
                    stars = goal.Stars;
                }

                return stars;
            }

            private void Stall(string node, int slot, string reason)
            {
                stalls.Add(new BuildStall(node, slot, reason));
                stalled = true;
            }

            private void AddEvent(string node, int slot, string direction, int impulse, string effect, int delta)
            {
                AddEventAt(timeMs, node, slot, direction, impulse, effect, delta);
            }

            private void AddEventAt(int time, string node, int slot, string direction, int impulse, string effect, int delta)
            {
                if (events.Count >= level.Limits.MaxEvents) return;
                events.Add(new BuildTimelineEvent(events.Count, node, slot, time, direction, impulse, effect, delta));
            }
        }
    }
}

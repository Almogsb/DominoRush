using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DominoRush.Features.Build
{
    public sealed class BuildCampaign
    {
        public static readonly string[] WorldOrder =
        {
            "sunny-valley", "candy-harbor", "crystal-cavern", "sky-garden", "toy-factory", "moon-festival",
        };

        public readonly List<BuildLevel> Levels;

        public BuildCampaign(IEnumerable<BuildLevel> levels)
        {
            Levels = new List<BuildLevel>();
            if (levels != null) foreach (var level in levels) if (level != null) Levels.Add(level);
        }

        public static BuildCampaign FromCatalogJson(string json)
        {
            return new BuildCampaign(BuildLevelCodec.ParseCatalog(json));
        }

        public BuildLevel Find(string levelId)
        {
            for (var i = 0; i < Levels.Count; i++) if (Levels[i].LevelId == levelId) return Levels[i];
            return null;
        }

        public List<BuildLevel> LevelsForWorld(string worldId)
        {
            var list = new List<BuildLevel>();
            var worldIdx = WorldIndex(worldId);
            for (var i = 0; i < Levels.Count; i++)
            {
                if (Levels[i].WorldId == worldId) list.Add(Levels[i]);
            }

            list.Sort((a, b) =>
            {
                var cmp = a.Chapter.CompareTo(b.Chapter);
                if (cmp != 0) return cmp;
                cmp = worldIdx.CompareTo(WorldIndex(a.WorldId));
                return cmp != 0 ? cmp : string.CompareOrdinal(a.LevelId, b.LevelId);
            });
            return list;
        }

        public static int WorldIndex(string worldId)
        {
            for (var i = 0; i < WorldOrder.Length; i++) if (WorldOrder[i] == worldId) return i;
            return WorldOrder.Length;
        }

        public static string WorldName(string worldId)
        {
            switch (worldId)
            {
                case "sunny-valley": return "Sunny Valley";
                case "candy-harbor": return "Candy Harbor";
                case "crystal-cavern": return "Crystal Cavern";
                case "sky-garden": return "Sky Garden";
                case "toy-factory": return "Toy Factory";
                case "moon-festival": return "Moon Festival";
                default: return string.IsNullOrEmpty(worldId) ? "World" : char.ToUpperInvariant(worldId[0]) + worldId.Substring(1);
            }
        }

        public bool IsWorldUnlocked(string worldId, Dictionary<string, int> stars)
        {
            var index = WorldIndex(worldId);
            if (index <= 0) return true;
            var previous = LevelsForWorld(WorldOrder[index - 1]);
            if (previous.Count == 0) return true;
            var finale = previous[previous.Count - 1];
            return GetStars(stars, finale.LevelId) >= 1;
        }

        public bool IsLevelUnlocked(string worldId, string levelId, Dictionary<string, int> stars)
        {
            if (!IsWorldUnlocked(worldId, stars)) return false;
            var list = LevelsForWorld(worldId);
            if (list.Count == 0) return false;
            if (list[0].LevelId == levelId) return true;
            for (var i = 1; i < list.Count; i++)
            {
                if (list[i].LevelId == levelId) return GetStars(stars, list[i - 1].LevelId) >= 1;
            }

            return false;
        }

        public BuildLevel NextLevel(BuildLevel level)
        {
            if (level == null) return null;
            var list = LevelsForWorld(level.WorldId);
            for (var i = 0; i < list.Count - 1; i++) if (list[i].LevelId == level.LevelId) return list[i + 1];
            var nextWorld = WorldIndex(level.WorldId) + 1;
            if (nextWorld < WorldOrder.Length)
            {
                var next = LevelsForWorld(WorldOrder[nextWorld]);
                if (next.Count > 0) return next[0];
            }

            return null;
        }

        public int TotalStars(Dictionary<string, int> stars)
        {
            var total = 0;
            if (stars == null) return 0;
            foreach (var pair in stars) total += Math.Max(0, Math.Min(3, pair.Value));
            return total;
        }

        public static int GetStars(Dictionary<string, int> stars, string levelId)
        {
            int value;
            if (stars != null && stars.TryGetValue(levelId, out value)) return Math.Max(0, Math.Min(3, value));
            return 0;
        }

        public static Dictionary<string, int> ParseStars(string encoded)
        {
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(encoded)) return map;
            foreach (var part in encoded.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var split = part.IndexOf(':');
                if (split <= 0) continue;
                int value;
                if (int.TryParse(part.Substring(split + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                {
                    map[part.Substring(0, split)] = Math.Max(0, Math.Min(3, value));
                }
            }

            return map;
        }

        public static string EncodeStars(Dictionary<string, int> stars)
        {
            if (stars == null || stars.Count == 0) return string.Empty;
            var keys = new List<string>(stars.Keys);
            keys.Sort(StringComparer.Ordinal);
            var builder = new StringBuilder();
            foreach (var key in keys)
            {
                var value = Math.Max(0, Math.Min(3, stars[key]));
                if (value <= 0) continue;
                if (builder.Length > 0) builder.Append(';');
                builder.Append(key).Append(':').Append(value.ToString(CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }

        public static Dictionary<string, int> MergeBest(Dictionary<string, int> stars, string levelId, int starsEarned)
        {
            var copy = new Dictionary<string, int>(StringComparer.Ordinal);
            if (stars != null) foreach (var pair in stars) copy[pair.Key] = pair.Value;
            var previous = GetStars(copy, levelId);
            if (starsEarned > previous) copy[levelId] = Math.Max(0, Math.Min(3, starsEarned));
            return copy;
        }
    }

    public static class BuildAutoPlanner
    {
        public static List<BuildEdge> MainPathEdges(BuildLevel level)
        {
            var path = new List<BuildEdge>();
            var start = level.StartNode;
            if (start == null) return path;
            var node = start.Id;
            var visited = new HashSet<int>();
            for (var guard = 0; guard < 128; guard++)
            {
                var current = level.FindNode(node);
                if (current != null && current.Kind == BuildNodeKinds.Finish) break;
                BuildEdge chosen = null;
                foreach (var edge in level.Edges)
                {
                    if (edge.From != node || edge.Branch || visited.Contains(edge.Slot)) continue;
                    if (chosen == null || edge.Slot < chosen.Slot) chosen = edge;
                }

                if (chosen == null) break;
                visited.Add(chosen.Slot);
                path.Add(chosen);
                node = chosen.To;
            }

            return path;
        }

        public static List<BuildPlacement> Plan(BuildLevel level)
        {
            var placements = new List<BuildPlacement>();
            if (level == null) return placements;
            var path = MainPathEdges(level);
            var maxSlots = Math.Min(path.Count, Math.Min(level.StoneBudget, level.Limits.MaxPlacements));
            if (maxSlots <= 0) return placements;

            var inventory = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in level.Inventory) inventory[pair.Key] = Math.Max(0, pair.Value);
            var assigned = new string[maxSlots];

            Action<string> take = stone =>
            {
                int left;
                if (inventory.TryGetValue(stone, out left) && left > 0) inventory[stone] = left - 1;
            };
            Func<string, bool> has = stone =>
            {
                int left;
                return inventory.TryGetValue(stone, out left) && left > 0;
            };

            // 1) Gate and hazard requirements: a Key or Shield stone must be activated strictly before the edge.
            for (var i = 0; i < maxSlots; i++)
            {
                var edge = path[i];
                string need = edge.Gate ? BuildStones.Key : (edge.Hazard ? BuildStones.Shield : null);
                if (need == null || !has(need)) continue;
                var target = -1;
                for (var j = i - 1; j >= 0; j--)
                {
                    if (assigned[j] != null) continue;
                    if (level.IsGemSlot(path[j].Slot)) continue;
                    target = j;
                    break;
                }

                if (target < 0)
                {
                    for (var j = i - 1; j >= 0; j--)
                    {
                        if (assigned[j] == null) { target = j; break; }
                    }
                }

                if (target >= 0)
                {
                    assigned[target] = need;
                    take(need);
                }
            }

            // 1b) When the budget is shorter than the main path, skip suffix slots and bridge each gap with a Wild.
            var requiredBridges = Math.Max(0, path.Count - maxSlots);
            for (var i = 0; i < maxSlots && requiredBridges > 0; i++)
            {
                if (assigned[i] != null || !has(BuildStones.Wild)) continue;
                assigned[i] = BuildStones.Wild;
                take(BuildStones.Wild);
                requiredBridges--;
            }

            // 2) Gem stones on gem slots (a Gem stone + gem slot yields two gems).
            for (var i = 0; i < maxSlots; i++)
            {
                if (assigned[i] != null) continue;
                if (level.IsGemSlot(path[i].Slot) && has(BuildStones.Gem))
                {
                    assigned[i] = BuildStones.Gem;
                    take(BuildStones.Gem);
                }
            }

            // 3) Fire early so the next two placed stones get the fire bonus.
            if (has(BuildStones.Fire))
            {
                for (var i = 0; i < maxSlots - 2; i++)
                {
                    if (assigned[i] != null) continue;
                    assigned[i] = BuildStones.Fire;
                    take(BuildStones.Fire);
                    break;
                }
            }

            // 4) Chain near the end so it replays three previous stones.
            if (has(BuildStones.Chain))
            {
                for (var i = maxSlots - 1; i >= 3; i--)
                {
                    if (assigned[i] != null) continue;
                    assigned[i] = BuildStones.Chain;
                    take(BuildStones.Chain);
                    break;
                }
            }

            // 5) Fill remaining slots with the best remaining stones.
            var preference = new[]
            {
                BuildStones.Heavy, BuildStones.Mystery, BuildStones.Fire, BuildStones.Chain, BuildStones.Gem,
                BuildStones.Gold, BuildStones.Wild, BuildStones.Bouncer, BuildStones.Shield, BuildStones.Key,
            };
            for (var i = 0; i < maxSlots; i++)
            {
                if (assigned[i] != null) continue;
                string pick = null;
                for (var p = 0; p < preference.Length; p++)
                {
                    if (has(preference[p])) { pick = preference[p]; break; }
                }

                if (pick == null)
                {
                    foreach (var pair in inventory)
                    {
                        if (pair.Value > 0) { pick = pair.Key; break; }
                    }
                }

                if (pick == null) break;
                assigned[i] = pick;
                take(pick);
            }

            for (var i = 0; i < maxSlots; i++)
            {
                if (assigned[i] == null) continue;
                var edge = path[i];
                placements.Add(new BuildPlacement(edge.Slot, assigned[i], edge.Branch ? BuildPlacement.Branch : BuildPlacement.Forward));
            }

            placements.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            return placements;
        }

        public static BuildToppleResult PlanAndResolve(BuildLevel level, string seed = "seed-build-prototype")
        {
            var placements = Plan(level);
            return BuildSolver.Resolve(level, placements, seed ?? "seed-build-prototype", "auto-plan");
        }
    }
}

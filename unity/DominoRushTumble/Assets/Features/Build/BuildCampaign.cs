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
}

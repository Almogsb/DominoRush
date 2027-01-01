using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DominoRush.Features.Build
{
    public static class BuildJson
    {
        public static object Parse(string text)
        {
            if (text == null) throw new FormatException("JSON document is empty.");
            var index = 0;
            var value = ParseValue(text, ref index);
            SkipWhitespace(text, ref index);
            if (index < text.Length) throw new FormatException("Unexpected trailing JSON content.");
            return value;
        }

        public static Dictionary<string, object> AsObject(object value)
        {
            var obj = value as Dictionary<string, object>;
            if (obj == null) throw new FormatException("Expected a JSON object.");
            return obj;
        }

        public static List<object> AsArray(object value)
        {
            var list = value as List<object>;
            if (list == null) throw new FormatException("Expected a JSON array.");
            return list;
        }

        public static string GetString(Dictionary<string, object> obj, string key, string owner)
        {
            object value;
            if (!obj.TryGetValue(key, out value) || !(value is string)) throw new FormatException(owner + "." + key + " must be a string.");
            return (string)value;
        }

        public static int GetInt(Dictionary<string, object> obj, string key, string owner)
        {
            object value;
            if (!obj.TryGetValue(key, out value)) throw new FormatException(owner + "." + key + " must be an integer.");
            var number = value as long?;
            if (number.HasValue) return (int)number.Value;
            var dbl = value as double?;
            if (dbl.HasValue && Math.Abs(dbl.Value - Math.Round(dbl.Value)) < 0.0000001) return (int)dbl.Value;
            throw new FormatException(owner + "." + key + " must be an integer.");
        }

        public static int GetOptionalInt(Dictionary<string, object> obj, string key, int fallback)
        {
            object value;
            if (!obj.TryGetValue(key, out value)) return fallback;
            if (value is long) return (int)(long)value;
            if (value is double) return (int)(double)value;
            return fallback;
        }

        public static bool GetBool(Dictionary<string, object> obj, string key)
        {
            object value;
            return obj.TryGetValue(key, out value) && value is bool && (bool)value;
        }

        public static bool TryGet(Dictionary<string, object> obj, string key, out object value)
        {
            return obj.TryGetValue(key, out value);
        }

        private static void SkipWhitespace(string text, ref int index)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index])) index++;
        }

        private static object ParseValue(string text, ref int index)
        {
            SkipWhitespace(text, ref index);
            if (index >= text.Length) throw new FormatException("Unexpected end of JSON.");
            var ch = text[index];
            if (ch == '{') return ParseObject(text, ref index);
            if (ch == '[') return ParseArray(text, ref index);
            if (ch == '"') return ParseString(text, ref index);
            if (ch == 't' && Match(text, ref index, "true")) return true;
            if (ch == 'f' && Match(text, ref index, "false")) return false;
            if (ch == 'n' && Match(text, ref index, "null")) return null;
            if (ch == '-' || (ch >= '0' && ch <= '9')) return ParseNumber(text, ref index);
            throw new FormatException("Unexpected JSON character '" + ch + "'.");
        }

        private static bool Match(string text, ref int index, string word)
        {
            if (index + word.Length > text.Length || string.CompareOrdinal(text, index, word, 0, word.Length) != 0) throw new FormatException("Invalid JSON literal.");
            index += word.Length;
            return true;
        }

        private static Dictionary<string, object> ParseObject(string text, ref int index)
        {
            var result = new Dictionary<string, object>(StringComparer.Ordinal);
            index++;
            SkipWhitespace(text, ref index);
            if (index < text.Length && text[index] == '}') { index++; return result; }
            while (true)
            {
                SkipWhitespace(text, ref index);
                if (index >= text.Length || text[index] != '"') throw new FormatException("Expected a JSON object key.");
                var key = ParseString(text, ref index);
                SkipWhitespace(text, ref index);
                if (index >= text.Length || text[index] != ':') throw new FormatException("Expected ':' in JSON object.");
                index++;
                result[key] = ParseValue(text, ref index);
                SkipWhitespace(text, ref index);
                if (index >= text.Length) throw new FormatException("Unterminated JSON object.");
                if (text[index] == ',') { index++; continue; }
                if (text[index] == '}') { index++; return result; }
                throw new FormatException("Expected ',' or '}' in JSON object.");
            }
        }

        private static List<object> ParseArray(string text, ref int index)
        {
            var result = new List<object>();
            index++;
            SkipWhitespace(text, ref index);
            if (index < text.Length && text[index] == ']') { index++; return result; }
            while (true)
            {
                result.Add(ParseValue(text, ref index));
                SkipWhitespace(text, ref index);
                if (index >= text.Length) throw new FormatException("Unterminated JSON array.");
                if (text[index] == ',') { index++; continue; }
                if (text[index] == ']') { index++; return result; }
                throw new FormatException("Expected ',' or ']' in JSON array.");
            }
        }

        private static string ParseString(string text, ref int index)
        {
            index++;
            var builder = new StringBuilder();
            while (index < text.Length)
            {
                var ch = text[index++];
                if (ch == '"') return builder.ToString();
                if (ch != '\\') { builder.Append(ch); continue; }
                if (index >= text.Length) throw new FormatException("Unterminated JSON escape.");
                var esc = text[index++];
                switch (esc)
                {
                    case '"': builder.Append('"'); break;
                    case '\\': builder.Append('\\'); break;
                    case '/': builder.Append('/'); break;
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        if (index + 4 > text.Length) throw new FormatException("Invalid JSON unicode escape.");
                        var hex = text.Substring(index, 4);
                        int code;
                        if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) throw new FormatException("Invalid JSON unicode escape.");
                        builder.Append((char)code);
                        index += 4;
                        break;
                    default: throw new FormatException("Invalid JSON escape.");
                }
            }

            throw new FormatException("Unterminated JSON string.");
        }

        private static object ParseNumber(string text, ref int index)
        {
            var start = index;
            var isFloat = false;
            if (text[index] == '-') index++;
            while (index < text.Length && char.IsDigit(text[index])) index++;
            if (index < text.Length && text[index] == '.') { isFloat = true; index++; while (index < text.Length && char.IsDigit(text[index])) index++; }
            if (index < text.Length && (text[index] == 'e' || text[index] == 'E'))
            {
                isFloat = true;
                index++;
                if (index < text.Length && (text[index] == '+' || text[index] == '-')) index++;
                while (index < text.Length && char.IsDigit(text[index])) index++;
            }

            var slice = text.Substring(start, index - start);
            if (!isFloat)
            {
                long integer;
                if (long.TryParse(slice, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer)) return integer;
            }

            double number;
            if (double.TryParse(slice, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return number;
            throw new FormatException("Invalid JSON number.");
        }
    }

    public static class BuildLevelCodec
    {
        public static BuildLevel Parse(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Trim().Length == 0) throw new FormatException("The level document is empty.");
            object parsed;
            try { parsed = BuildJson.Parse(json); }
            catch (FormatException error) { throw new FormatException("The level document is not valid JSON: " + error.Message); }
            return FromObject(BuildJson.AsObject(parsed));
        }

        public static List<BuildLevel> ParseCatalog(string json)
        {
            var root = BuildJson.AsObject(BuildJson.Parse(json));
            object levelsValue;
            var levels = new List<BuildLevel>();
            if (root.TryGetValue("levels", out levelsValue))
            {
                foreach (var item in BuildJson.AsArray(levelsValue)) levels.Add(FromObject(BuildJson.AsObject(item)));
                return levels;
            }

            foreach (var item in BuildJson.AsArray(BuildJson.Parse(json))) levels.Add(FromObject(BuildJson.AsObject(item)));
            return levels;
        }

        public static BuildLevel FromObject(Dictionary<string, object> root)
        {
            var level = new BuildLevel();
            level.SchemaVersion = BuildJson.GetInt(root, "schemaVersion", "the level");
            level.LevelId = BuildJson.GetString(root, "levelId", "the level");
            level.WorldId = BuildJson.GetString(root, "worldId", "the level");
            level.Chapter = BuildJson.GetInt(root, "chapter", "the level");
            level.LevelVersion = BuildJson.GetInt(root, "levelVersion", "the level");
            level.DisplayName = BuildJson.GetString(root, "displayName", "the level");
            level.StoneBudget = BuildJson.GetInt(root, "stoneBudget", "the level");

            object nodesValue;
            if (!root.TryGetValue("nodes", out nodesValue)) throw new FormatException("The level document needs a 'nodes' array.");
            foreach (var item in BuildJson.AsArray(nodesValue))
            {
                var node = BuildJson.AsObject(item);
                level.Nodes.Add(new BuildNode(
                    BuildJson.GetString(node, "id", "nodes"),
                    BuildJson.GetInt(node, "x", "nodes"),
                    BuildJson.GetInt(node, "y", "nodes"),
                    BuildJson.GetInt(node, "z", "nodes"),
                    BuildJson.GetString(node, "kind", "nodes")));
            }

            object edgesValue;
            if (!root.TryGetValue("edges", out edgesValue)) throw new FormatException("The level document needs a 'edges' array.");
            foreach (var item in BuildJson.AsArray(edgesValue))
            {
                var edge = BuildJson.AsObject(item);
                level.Edges.Add(new BuildEdge(
                    BuildJson.GetInt(edge, "slot", "edges"),
                    BuildJson.GetString(edge, "from", "edges"),
                    BuildJson.GetString(edge, "to", "edges"),
                    BuildJson.GetBool(edge, "gate"),
                    BuildJson.GetBool(edge, "branch"),
                    BuildJson.GetBool(edge, "hazard")));
            }

            object gemsValue;
            if (!root.TryGetValue("gemSlots", out gemsValue)) throw new FormatException("The level document needs a 'gemSlots' array.");
            foreach (var item in BuildJson.AsArray(gemsValue))
            {
                if (!(item is long)) throw new FormatException("gemSlots must contain integers.");
                level.GemSlots.Add((int)(long)item);
            }

            object goalsValue;
            if (!root.TryGetValue("goals", out goalsValue)) throw new FormatException("The level document needs a 'goals' array.");
            foreach (var item in BuildJson.AsArray(goalsValue))
            {
                var goal = BuildJson.AsObject(item);
                level.Goals.Add(new BuildStarGoal(
                    BuildJson.GetInt(goal, "stars", "goals"),
                    BuildJson.GetString(goal, "kind", "goals"),
                    BuildJson.GetInt(goal, "target", "goals")));
            }

            object solutionValue;
            if (root.TryGetValue("solution", out solutionValue))
            {
                foreach (var item in BuildJson.AsArray(solutionValue))
                {
                    var stone = BuildJson.AsObject(item);
                    var slot = BuildJson.GetInt(stone, "slot", "solution");
                    var edge = level.FindEdge(slot);
                    level.Solution.Add(new BuildPlacement(slot, BuildJson.GetString(stone, "stone", "solution"), edge != null && edge.Branch ? BuildPlacement.Branch : BuildPlacement.Forward));
                }
            }

            object inventoryValue;
            if (!root.TryGetValue("inventory", out inventoryValue)) throw new FormatException("The level document needs an inventory object.");
            foreach (var pair in BuildJson.AsObject(inventoryValue))
            {
                if (!(pair.Value is long)) throw new FormatException("inventory." + pair.Key + " must be an integer.");
                level.Inventory[pair.Key] = (int)(long)pair.Value;
            }

            object limitsValue;
            if (root.TryGetValue("limits", out limitsValue) && limitsValue != null)
            {
                var limits = BuildJson.AsObject(limitsValue);
                level.Limits = new BuildLimits(
                    BuildJson.GetOptionalInt(limits, "maxEvents", BuildLimits.Default.MaxEvents),
                    BuildJson.GetOptionalInt(limits, "maxActivations", BuildLimits.Default.MaxActivations),
                    BuildJson.GetOptionalInt(limits, "maxPlacements", BuildLimits.Default.MaxPlacements));
            }

            return level;
        }
    }

    public static class BuildGoldenCodec
    {
        public static List<BuildGoldenVector> Parse(string json)
        {
            var root = BuildJson.AsObject(BuildJson.Parse(json));
            var defaultSeed = root.ContainsKey("seed") && root["seed"] is string ? (string)root["seed"] : "seed-build-prototype";
            var vectors = new List<BuildGoldenVector>();
            object vectorsValue;
            if (!root.TryGetValue("vectors", out vectorsValue)) return vectors;
            foreach (var item in BuildJson.AsArray(vectorsValue))
            {
                var obj = BuildJson.AsObject(item);
                var vector = new BuildGoldenVector();
                vector.LevelId = BuildJson.GetString(obj, "levelId", "vector");
                vector.WorldId = obj.ContainsKey("worldId") && obj["worldId"] is string ? (string)obj["worldId"] : string.Empty;
                vector.LevelVersion = BuildJson.GetOptionalInt(obj, "levelVersion", 1);
                vector.Seed = obj.ContainsKey("seed") && obj["seed"] is string ? (string)obj["seed"] : defaultSeed;
                object placementsValue;
                if (obj.TryGetValue("placements", out placementsValue))
                {
                    foreach (var p in BuildJson.AsArray(placementsValue))
                    {
                        var placement = BuildJson.AsObject(p);
                        var stone = placement.ContainsKey("stone") ? BuildJson.GetString(placement, "stone", "placement") : BuildJson.GetString(placement, "stoneId", "placement");
                        var orientation = placement.ContainsKey("orientation") ? BuildJson.GetString(placement, "orientation", "placement") : BuildPlacement.Forward;
                        vector.Placements.Add(new BuildPlacement(BuildJson.GetInt(placement, "slot", "placement"), stone, orientation));
                    }
                }

                object expectedValue;
                if (obj.TryGetValue("expected", out expectedValue))
                {
                    var expected = BuildJson.AsObject(expectedValue);
                    vector.Status = BuildJson.GetString(expected, "status", "expected");
                    vector.Score = BuildJson.GetInt(expected, "score", "expected");
                    vector.Stars = BuildJson.GetInt(expected, "stars", "expected");
                    vector.Gems = BuildJson.GetInt(expected, "gems", "expected");
                    vector.AllToppled = BuildJson.GetBool(expected, "allToppled");
                    vector.BridgesUsed = BuildJson.GetInt(expected, "bridgesUsed", "expected");
                    vector.Replays = BuildJson.GetInt(expected, "replays", "expected");
                    vector.Hash = BuildJson.GetString(expected, "hash", "expected");
                    object eventsValue;
                    if (expected.TryGetValue("events", out eventsValue))
                    {
                        foreach (var e in BuildJson.AsArray(eventsValue))
                        {
                            var ev = BuildJson.AsObject(e);
                            vector.Events.Add(new BuildTimelineEvent(
                                BuildJson.GetInt(ev, "sequence", "event"),
                                BuildJson.GetString(ev, "nodeId", "event"),
                                BuildJson.GetInt(ev, "slot", "event"),
                                BuildJson.GetInt(ev, "timeMs", "event"),
                                BuildJson.GetString(ev, "direction", "event"),
                                BuildJson.GetInt(ev, "impulse", "event"),
                                BuildJson.GetString(ev, "effect", "event"),
                                BuildJson.GetInt(ev, "scoreDelta", "event")));
                        }
                    }
                }

                vectors.Add(vector);
            }

            return vectors;
        }
    }
}

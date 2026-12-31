using System.Globalization;
using System.Text.Json;

namespace DominoRush.Domain;

/// <summary>
/// Reads the JSON level format (schema 1) into a <see cref="BuildLevel"/>. The codec only checks shape: a missing
/// field or a wrong type is a <see cref="FormatException"/>. Semantic rules (dangling edges, duplicate slots, an
/// unknown goal) belong to <see cref="BuildSolver.ValidateLevel"/> so a bad level is reported as validation errors.
/// </summary>
public static class BuildLevelCodec
{
    public static BuildLevel Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException("The level document is empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new FormatException("The level document is not valid JSON: " + ex.Message, ex);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("A level document must be a JSON object.");
            }

            var nodes = new List<BuildNode>();
            foreach (var node in Array(root, "nodes"))
            {
                nodes.Add(new BuildNode(
                    String(node, "id", "nodes"),
                    Int(node, "x", "nodes"),
                    Int(node, "y", "nodes"),
                    Int(node, "z", "nodes"),
                    String(node, "kind", "nodes")));
            }

            var edges = new List<BuildEdge>();
            foreach (var edge in Array(root, "edges"))
            {
                edges.Add(new BuildEdge(
                    Int(edge, "slot", "edges"),
                    String(edge, "from", "edges"),
                    String(edge, "to", "edges"),
                    Bool(edge, "gate"),
                    Bool(edge, "branch"),
                    Bool(edge, "hazard")));
            }

            var gems = new List<int>();
            foreach (var gem in Array(root, "gemSlots"))
            {
                if (gem.ValueKind != JsonValueKind.Number || !gem.TryGetInt32(out int slot))
                {
                    throw new FormatException("gemSlots must contain integers.");
                }

                gems.Add(slot);
            }

            var goals = new List<BuildStarGoal>();
            foreach (var goal in Array(root, "goals"))
            {
                goals.Add(new BuildStarGoal(
                    Int(goal, "stars", "goals"),
                    String(goal, "kind", "goals"),
                    Int(goal, "target", "goals")));
            }

            var inventory = new Dictionary<string, int>(StringComparer.Ordinal);
            if (!root.TryGetProperty("inventory", out var inventoryElement) || inventoryElement.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("The level document needs an inventory object.");
            }

            foreach (var entry in inventoryElement.EnumerateObject())
            {
                if (entry.Value.ValueKind != JsonValueKind.Number || !entry.Value.TryGetInt32(out int count))
                {
                    throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"inventory.{entry.Name} must be an integer."));
                }

                inventory[entry.Name] = count;
            }

            return new BuildLevel(
                Int(root, "schemaVersion", "the level"),
                String(root, "levelId", "the level"),
                String(root, "worldId", "the level"),
                Int(root, "chapter", "the level"),
                Int(root, "levelVersion", "the level"),
                String(root, "displayName", "the level"),
                Int(root, "stoneBudget", "the level"),
                inventory,
                nodes,
                edges,
                gems,
                goals,
                Limits(root));
        }
    }

    private static BuildLimits Limits(JsonElement root)
    {
        if (!root.TryGetProperty("limits", out var limits) || limits.ValueKind == JsonValueKind.Null)
        {
            return BuildLimits.Default;
        }

        if (limits.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("limits must be an object.");
        }

        return new BuildLimits(
            OptionalInt(limits, "maxEvents", BuildLimits.Default.MaxEvents),
            OptionalInt(limits, "maxActivations", BuildLimits.Default.MaxActivations),
            OptionalInt(limits, "maxPlacements", BuildLimits.Default.MaxPlacements));
    }

    private static IReadOnlyList<JsonElement> Array(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"The level document needs a '{name}' array."));
        }

        return value.EnumerateArray().ToList();
    }

    private static string String(JsonElement parent, string name, string owner)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{owner}.{name} must be a string."));
        }

        return value.GetString()!;
    }

    private static int Int(JsonElement parent, string name, string owner)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number))
        {
            throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{owner}.{name} must be an integer."));
        }

        return number;
    }

    private static int OptionalInt(JsonElement parent, string name, int fallback) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
            ? number
            : fallback;

    private static bool Bool(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

/// <summary>
/// Built-in evaluator for the JSON Schema keywords used by <c>config/game-config.schema.json</c>.
/// It replaces an unapproved schema library. Unsupported keywords and non-local <c>$ref</c>s are
/// reported as issues instead of being silently ignored.
/// </summary>
public sealed class JsonSchemaSubsetValidator
{
    private const int MaxDepth = 64;

    private static readonly HashSet<string> Annotations = new(StringComparer.Ordinal) { "title", "description", "$comment", "default", "examples" };

    private static readonly HashSet<string> Supported = new(StringComparer.Ordinal)
    {
        "$defs", "$ref", "type", "properties", "required", "additionalProperties", "items", "minItems", "maxItems",
        "minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum", "minLength", "maxLength", "pattern", "enum", "const",
    };

    private readonly JsonElement _root;

    public JsonSchemaSubsetValidator(JsonElement schemaRoot) => _root = schemaRoot.Clone();

    public IReadOnlyList<ConfigIssue> Validate(JsonElement instance)
    {
        var issues = new List<ConfigIssue>();
        Evaluate(_root, instance, "$", issues, 0);
        return issues;
    }

    private void Evaluate(JsonElement schema, JsonElement instance, string path, List<ConfigIssue> issues, int depth)
    {
        if (depth > MaxDepth)
        {
            issues.Add(new ConfigIssue(path, "schema nesting is too deep."));
            return;
        }

        if (schema.ValueKind == JsonValueKind.True)
        {
            return;
        }

        if (schema.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new ConfigIssue(path, "is not allowed by the schema."));
            return;
        }

        foreach (var keyword in schema.EnumerateObject())
        {
            if (!Supported.Contains(keyword.Name) && !Annotations.Contains(keyword.Name))
            {
                issues.Add(new ConfigIssue(path, $"schema keyword '{keyword.Name}' is not supported by the built-in validator."));
            }
        }

        if (schema.TryGetProperty("$ref", out var reference))
        {
            if (TryResolve(reference.GetString(), out var target))
            {
                Evaluate(target, instance, path, issues, depth + 1);
            }
            else
            {
                issues.Add(new ConfigIssue(path, $"schema reference '{reference.GetString()}' must be a local '#/...' pointer that exists."));
            }
        }

        if (schema.TryGetProperty("type", out var type) && !MatchesType(type, instance))
        {
            issues.Add(new ConfigIssue(path, $"must be of type {type.GetRawText()}."));
            return;
        }

        if (schema.TryGetProperty("const", out var constant) && !JsonElement.DeepEquals(constant, instance))
        {
            issues.Add(new ConfigIssue(path, $"must equal {constant.GetRawText()}."));
        }

        if (schema.TryGetProperty("enum", out var options) && !options.EnumerateArray().Any(o => JsonElement.DeepEquals(o, instance)))
        {
            issues.Add(new ConfigIssue(path, $"must be one of {options.GetRawText()}."));
        }

        switch (instance.ValueKind)
        {
            case JsonValueKind.Object:
                EvaluateObject(schema, instance, path, issues, depth);
                break;
            case JsonValueKind.Array:
                EvaluateArray(schema, instance, path, issues, depth);
                break;
            case JsonValueKind.String:
                EvaluateString(schema, instance.GetString() ?? string.Empty, path, issues);
                break;
            case JsonValueKind.Number:
                EvaluateNumber(schema, instance, path, issues);
                break;
        }
    }

    private void EvaluateObject(JsonElement schema, JsonElement instance, string path, List<ConfigIssue> issues, int depth)
    {
        if (schema.TryGetProperty("required", out var required))
        {
            foreach (var name in required.EnumerateArray())
            {
                string property = name.GetString() ?? string.Empty;
                if (!instance.TryGetProperty(property, out _))
                {
                    issues.Add(new ConfigIssue($"{path}.{property}", "is required."));
                }
            }
        }

        schema.TryGetProperty("properties", out var properties);
        bool hasAdditional = schema.TryGetProperty("additionalProperties", out var additional);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in instance.EnumerateObject())
        {
            string childPath = $"{path}.{property.Name}";
            if (!seen.Add(property.Name))
            {
                issues.Add(new ConfigIssue(childPath, "is duplicated."));
                continue;
            }

            if (properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(property.Name, out var propertySchema))
            {
                Evaluate(propertySchema, property.Value, childPath, issues, depth + 1);
            }
            else if (hasAdditional)
            {
                if (additional.ValueKind == JsonValueKind.False)
                {
                    issues.Add(new ConfigIssue(childPath, "is not an allowed property."));
                }
                else
                {
                    Evaluate(additional, property.Value, childPath, issues, depth + 1);
                }
            }
        }
    }

    private void EvaluateArray(JsonElement schema, JsonElement instance, string path, List<ConfigIssue> issues, int depth)
    {
        int count = instance.GetArrayLength();
        if (schema.TryGetProperty("minItems", out var minItems) && count < minItems.GetInt32())
        {
            issues.Add(new ConfigIssue(path, $"must contain at least {minItems.GetInt32()} item(s)."));
        }

        if (schema.TryGetProperty("maxItems", out var maxItems) && count > maxItems.GetInt32())
        {
            issues.Add(new ConfigIssue(path, $"must contain at most {maxItems.GetInt32()} item(s)."));
        }

        if (schema.TryGetProperty("items", out var items))
        {
            int index = 0;
            foreach (var element in instance.EnumerateArray())
            {
                Evaluate(items, element, string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]"), issues, depth + 1);
                index++;
            }
        }
    }

    private static void EvaluateString(JsonElement schema, string value, string path, List<ConfigIssue> issues)
    {
        if (schema.TryGetProperty("minLength", out var minLength) && value.Length < minLength.GetInt32())
        {
            issues.Add(new ConfigIssue(path, $"must be at least {minLength.GetInt32()} character(s)."));
        }

        if (schema.TryGetProperty("maxLength", out var maxLength) && value.Length > maxLength.GetInt32())
        {
            issues.Add(new ConfigIssue(path, $"must be at most {maxLength.GetInt32()} character(s)."));
        }

        if (schema.TryGetProperty("pattern", out var pattern)
            && !Regex.IsMatch(value, pattern.GetString() ?? string.Empty, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)))
        {
            issues.Add(new ConfigIssue(path, $"must match the pattern {pattern.GetString()}."));
        }
    }

    private static void EvaluateNumber(JsonElement schema, JsonElement instance, string path, List<ConfigIssue> issues)
    {
        if (!instance.TryGetDecimal(out decimal value))
        {
            issues.Add(new ConfigIssue(path, "is outside the supported numeric range."));
            return;
        }

        if (schema.TryGetProperty("minimum", out var minimum) && value < minimum.GetDecimal())
        {
            issues.Add(new ConfigIssue(path, $"must be at least {minimum.GetRawText()}."));
        }

        if (schema.TryGetProperty("maximum", out var maximum) && value > maximum.GetDecimal())
        {
            issues.Add(new ConfigIssue(path, $"must be at most {maximum.GetRawText()}."));
        }

        if (schema.TryGetProperty("exclusiveMinimum", out var exclusiveMinimum) && value <= exclusiveMinimum.GetDecimal())
        {
            issues.Add(new ConfigIssue(path, $"must be greater than {exclusiveMinimum.GetRawText()}."));
        }

        if (schema.TryGetProperty("exclusiveMaximum", out var exclusiveMaximum) && value >= exclusiveMaximum.GetDecimal())
        {
            issues.Add(new ConfigIssue(path, $"must be less than {exclusiveMaximum.GetRawText()}."));
        }
    }

    private static bool MatchesType(JsonElement type, JsonElement instance) =>
        type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Any(t => MatchesSingleType(t.GetString(), instance))
            : MatchesSingleType(type.GetString(), instance);

    private static bool MatchesSingleType(string? type, JsonElement instance) => type switch
    {
        "object" => instance.ValueKind == JsonValueKind.Object,
        "array" => instance.ValueKind == JsonValueKind.Array,
        "string" => instance.ValueKind == JsonValueKind.String,
        "boolean" => instance.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => instance.ValueKind == JsonValueKind.Null,
        "number" => instance.ValueKind == JsonValueKind.Number,
        "integer" => instance.ValueKind == JsonValueKind.Number && instance.TryGetDecimal(out decimal d) && d == decimal.Truncate(d),
        _ => false,
    };

    private bool TryResolve(string? reference, out JsonElement target)
    {
        target = default;
        if (reference is null || !reference.StartsWith("#/", StringComparison.Ordinal))
        {
            return false;
        }

        var current = _root;
        foreach (string segment in reference[2..].Split('/'))
        {
            string name = segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out var next))
            {
                return false;
            }

            current = next;
        }

        target = current;
        return true;
    }
}

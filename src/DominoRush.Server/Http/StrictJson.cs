using System.Text.Json;
using System.Text.Json.Serialization;
using DominoRush.Application;
using DominoRush.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace DominoRush.Server.Http;


/// Request bodies are small allowlisted JSON objects. The browser sends intents only: a field such as
/// a stone type, reward or outcome is rejected instead of ignored.
/// </summary>
public static class StrictJson
{
    public static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var parsed)
        && parsed.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
        && (!parsed.Charset.HasValue || parsed.Charset.Equals("utf-8", StringComparison.OrdinalIgnoreCase));

    public static async Task<(byte[]? Bytes, GameError? Error)> ReadBodyAsync(HttpRequest request, int maxBytes, CancellationToken cancellationToken)
    {
        if (!IsJson(request.ContentType))
        {
            return (null, new GameError(GameErrorCode.UnsupportedMediaType, "Content-Type must be application/json."));
        }

        if (request.ContentLength > maxBytes)
        {
            return (null, GameErrors.Validation("The request body is too large."));
        }

        byte[] buffer = new byte[maxBytes + 1];
        int total = 0;
        try
        {
            while (total < buffer.Length)
            {
                int read = await request.Body.ReadAsync(buffer.AsMemory(total), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }
        }
        catch (BadHttpRequestException)
        {
            // Kestrel's own body limits (size, minimum data rate) are client errors, not server failures.
            return (null, GameErrors.Validation("The request body is too large or arrived too slowly."));
        }

        return total > maxBytes
            ? (null, GameErrors.Validation("The request body is too large."))
            : (buffer[..total], null);
    }

    /// <param name="maxDepth">Intents are flat; only the dev sandbox posts whole config documents.</param>
    public static async Task<(JsonElement Body, GameError? Error)> ReadObjectAsync(
        HttpRequest request,
        IReadOnlySet<string> allowedFields,
        int maxBytes,
        CancellationToken cancellationToken,
        int maxDepth = 4)
    {
        var (bytes, error) = await ReadBodyAsync(request, maxBytes, cancellationToken);
        if (error is not null || bytes is null)
        {
            return (default, error ?? GameErrors.Validation("The request body is missing."));
        }

        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = maxDepth });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (default, GameErrors.Validation("The request body must be a JSON object."));
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
            {
                string name = property.Name.Length > 40 ? property.Name[..40] : property.Name;
                if (!allowedFields.Contains(property.Name))
                {
                    return (default, GameErrors.Validation($"Unknown field '{name}'. Only intents are accepted."));
                }

                if (!seen.Add(property.Name))
                {
                    return (default, GameErrors.Validation($"Duplicate field '{name}'."));
                }
            }

            return (root.Clone(), null);
        }
        catch (JsonException)
        {
            return (default, GameErrors.Validation("The request body is not valid JSON."));
        }
    }

    public static bool TryGetInt64(JsonElement body, string name, out long value)
    {
        value = 0;
        return body.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out value);
    }

    public static bool TryGetBool(JsonElement body, string name, out bool value)
    {
        value = false;
        if (body.TryGetProperty(name, out var element) && element.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            value = element.GetBoolean();
            return true;
        }

        return false;
    }

    public static bool TryGetString(JsonElement body, string name, out string value)
    {
        value = string.Empty;
        if (body.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString() ?? string.Empty;
            return true;
        }

        return false;
    }

    /// <summary>An array of at most <paramref name="maxItems"/> strings; any other shape is rejected.</summary>
    public static bool TryGetStringArray(JsonElement body, string name, int maxItems, out IReadOnlyList<string> values)
    {
        values = [];
        if (!body.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Array || element.GetArrayLength() > maxItems)
        {
            return false;
        }

        var list = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            list.Add(item.GetString() ?? string.Empty);
        }

        values = list;
        return true;
    }
}

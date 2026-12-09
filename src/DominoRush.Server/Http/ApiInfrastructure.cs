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

public static class ApiJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
}

public sealed record ErrorBody(string Code, string Message, string CorrelationId, IReadOnlyDictionary<string, object?>? Details);

public sealed record ErrorEnvelope(ErrorBody Error);

public sealed record ConfigValidationResponse(bool IsValid, IReadOnlyList<ConfigValidationReport> Reports);

public static class ApiResults
{
    public static IResult From<T>(GameResult<T> result, HttpContext http) =>
        result.IsSuccess ? Results.Json(result.Value, ApiJson.Options) : Error(result.Error, http);

    public static IResult Error(GameError error, HttpContext http) =>
        Results.Json(
            new ErrorEnvelope(new ErrorBody(error.Code.ToString(), error.Message, http.TraceIdentifier, error.Details)),
            ApiJson.Options,
            statusCode: StatusFor(error.Code));

    public static int StatusFor(GameErrorCode code) => code switch
    {
        GameErrorCode.ValidationFailed => StatusCodes.Status400BadRequest,
        GameErrorCode.UnsupportedMediaType => StatusCodes.Status415UnsupportedMediaType,
        GameErrorCode.NotFound => StatusCodes.Status404NotFound,
        GameErrorCode.RevisionConflict or GameErrorCode.IdempotencyKeyConflict or GameErrorCode.SequenceConflict => StatusCodes.Status409Conflict,
        GameErrorCode.NoTurnsAvailable or GameErrorCode.SequenceEmpty or GameErrorCode.SequenceFull
            or GameErrorCode.NoEligibleStone or GameErrorCode.ConfigVersionUnavailable
            or GameErrorCode.NotEnoughCharge or GameErrorCode.CapacityAtMaximum
            or GameErrorCode.SequenceNotEmpty or GameErrorCode.FeatureUnavailable
            or GameErrorCode.NotEnoughCurrency or GameErrorCode.AlreadyClaimed or GameErrorCode.NotReady
            or GameErrorCode.LimitReached or GameErrorCode.NoAttackCharge or GameErrorCode.NoEligibleTarget
            or GameErrorCode.SessionClosed or GameErrorCode.InvalidTiming => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status500InternalServerError,
    };

    /// <summary>405 for a mapped API path used with another method; the Allow header lists the accepted ones.</summary>
    public static IResult MethodNotAllowed(HttpContext http, IReadOnlyList<string> allowed)
    {
        string methods = string.Join(", ", allowed);
        http.Response.Headers.Allow = methods;
        return Results.Json(
            new ErrorEnvelope(new ErrorBody("MethodNotAllowed", $"This endpoint accepts {methods} only.", http.TraceIdentifier, null)),
            ApiJson.Options,
            statusCode: StatusCodes.Status405MethodNotAllowed);
    }

    /// <summary>Generic 500: the exception is logged server-side only, the client gets a correlation id.</summary>
    public static async Task WriteUnhandledAsync(HttpContext http)
    {
        var error = http.Features.Get<IExceptionHandlerFeature>()?.Error;
        http.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("DominoRush.Server")
            .LogError(error, "Unhandled error, correlation id {CorrelationId}", http.TraceIdentifier);

        http.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await http.Response.WriteAsJsonAsync(
            new ErrorEnvelope(new ErrorBody("InternalError", "An unexpected error occurred. Quote the correlation id when reporting it.", http.TraceIdentifier, null)),
            ApiJson.Options);
    }
}

public static class SecurityHeaders
{
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self'; font-src 'none'; connect-src 'self'; " +
        "object-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <summary>InternalShared over HTTPS (ADR-0013): one year, this host only (no subdomains, no preload list).</summary>
    public const string StrictTransportSecurity = "max-age=31536000";

    /// <summary>Registered through OnStarting so that error and static responses carry the headers too.</summary>
    public static Task ApplyAsync(HttpContext context, Func<Task> next) => ApplyAsync(context, next, hsts: false);

    /// <param name="hsts">Adds <see cref="StrictTransportSecurity"/> to every response whose request arrived over HTTPS (directly or through the trusted proxy).</param>
    public static Task ApplyAsync(HttpContext context, Func<Task> next, bool hsts)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers["Permissions-Policy"] = "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";
            headers["X-Correlation-Id"] = context.TraceIdentifier;
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.Ordinal))
            {
                headers.CacheControl = "no-store";
            }

            if (hsts && context.Request.IsHttps)
            {
                headers.StrictTransportSecurity = StrictTransportSecurity;
            }

            return Task.CompletedTask;
        });
        return next();
    }
}

/// <summary>
/// Runs <see cref="SecurityHeaders.ApplyAsync(HttpContext, Func{Task}, bool)"/> before every other middleware, including the
/// host filtering that ASP.NET Core inserts through its own startup filter, so a rejected Host header gets the headers too.
/// Register it first: startup filters registered earlier wrap the ones registered later.
/// </summary>
/// <param name="hsts">InternalShared: also send Strict-Transport-Security on HTTPS responses.</param>
public sealed class SecurityHeadersStartupFilter(bool hsts = false) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((HttpContext context, Func<Task> nextMiddleware) => SecurityHeaders.ApplyAsync(context, nextMiddleware, hsts));
        next(app);
    };
}

/// <summary>Methods accepted by the mapped API endpoints for a request path, for 405 answers.</summary>
public static class ApiMethods
{
    public static IReadOnlyList<string> AllowedFor(HttpContext http)
    {
        var allowed = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var endpoint in http.RequestServices.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            // Fallback endpoints carry no method metadata: they accept every method and say nothing about the path.
            if (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>() is not { HttpMethods.Count: > 0 } metadata)
            {
                continue;
            }

            var matcher = new TemplateMatcher(new RouteTemplate(endpoint.RoutePattern), []);
            if (matcher.TryMatch(http.Request.Path, []))
            {
                allowed.UnionWith(metadata.HttpMethods);
            }
        }

        return [.. allowed];
    }
}

/// <summary>
/// Static files without one directory. The check runs on the resolved physical path, not on the URL, so no
/// spelling of the path (double slashes, backslashes, trailing dots, letter case) can reach the directory.
/// </summary>
public sealed class HiddenDirectoryFileProvider(PhysicalFileProvider inner, string hiddenDirectory) : IFileProvider
{
    private readonly string _hidden = Path.TrimEndingDirectorySeparator(Path.GetFullPath(hiddenDirectory));

    public IFileInfo GetFileInfo(string subpath)
    {
        var info = inner.GetFileInfo(subpath);
        return IsHidden(info.PhysicalPath) ? new NotFoundFileInfo(subpath) : info;
    }

    public IDirectoryContents GetDirectoryContents(string subpath)
    {
        var contents = inner.GetDirectoryContents(subpath);
        if (!contents.Exists || IsHidden(Path.Combine(inner.Root, subpath.TrimStart('/', '\\'))))
        {
            return NotFoundDirectoryContents.Singleton;
        }

        return new FilteredContents(contents.Where(entry => !IsHidden(entry.PhysicalPath)).ToList());
    }

    public IChangeToken Watch(string filter) => inner.Watch(filter);

    private bool IsHidden(string? physicalPath)
    {
        if (string.IsNullOrEmpty(physicalPath))
        {
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(physicalPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;
        }

        return string.Equals(Path.TrimEndingDirectorySeparator(full), _hidden, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(_hidden + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FilteredContents(IReadOnlyList<IFileInfo> entries) : IDirectoryContents
    {
        public bool Exists => true;

        public IEnumerator<IFileInfo> GetEnumerator() => entries.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

/// <summary>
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

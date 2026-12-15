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

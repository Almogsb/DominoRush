using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using Microsoft.AspNetCore.Diagnostics;

namespace DominoRush.Server.Http;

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
            or GameErrorCode.SessionClosed or GameErrorCode.InvalidTiming
            or GameErrorCode.NoRivals or GameErrorCode.ConsentRequired => StatusCodes.Status422UnprocessableEntity,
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

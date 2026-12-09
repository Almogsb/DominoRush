using System.Net;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Http;

namespace DominoRush.Server.Auth;

public static class AuthReasons
{
    public const string Ok = "ok";
    public const string Missing = "missing";
    public const string Invalid = "invalid";
    public const string Expired = "expired";
}

/// <summary>The outcome of authenticating one API request, kept as a request feature for the rate limiter and the endpoints.</summary>
public sealed class RequestIdentity(PlayerIdentity? identity, string reason)
{
    public PlayerIdentity? Identity { get; } = identity;

    /// <summary><see cref="AuthReasons"/>: ok, missing, invalid or expired.</summary>
    public string Reason { get; } = reason;
}

/// <summary>
/// Authenticates API requests in the shared authentication modes (ADR-0013). <c>dev-users</c>: the <c>X-Dev-User</c>
/// header names the player, from loopback only, without any proof (local pilots and load tests). <c>jwt</c>: an
/// <c>Authorization: Bearer</c> access token checked by <see cref="JwtValidator"/>. Tokens and subjects are never logged;
/// only the failure reason and the correlation id are. The health endpoint needs no identity.
/// </summary>
public sealed class RequestAuthenticator(AuthMode mode, JwtValidator? jwt, ILogger logger)
{
    public const string DevUserHeader = "X-Dev-User";
    public const string DevProvider = "dev";
    public const string Realm = "domino-rush";
    public const int MaxDevUserLength = 32;

    public AuthMode Mode { get; } = mode;

    public static bool AppliesTo(PathString path) =>
        path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWithSegments(HealthEndpoint.Path, StringComparison.OrdinalIgnoreCase);

    /// <summary>1-32 letters, digits, '-' or '_'; names are case-insensitive (stored lower-case).</summary>
    public static bool IsValidDevUser(string? name) =>
        name is { Length: >= 1 and <= MaxDevUserLength } && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>Middleware: authenticates every API request up front, so that the rate limiter can count per identity.</summary>
    public Task InvokeAsync(HttpContext http, Func<Task> next)
    {
        if (AppliesTo(http.Request.Path))
        {
            Authenticate(http);
        }

        return next();
    }

    public RequestIdentity Authenticate(HttpContext http)
    {
        if (http.Features.Get<RequestIdentity>() is { } known)
        {
            return known;
        }

        var result = Mode switch
        {
            AuthMode.DevUsers => DevUser(http),
            AuthMode.Jwt => Bearer(http),
            _ => new RequestIdentity(null, AuthReasons.Ok),
        };
        http.Features.Set(result);
        return result;
    }

    private static RequestIdentity DevUser(HttpContext http)
    {
        var values = http.Request.Headers[DevUserHeader];
        if (values.Count == 0)
        {
            return new RequestIdentity(null, AuthReasons.Missing);
        }

        // The header proves nothing, so it is honoured only from this machine (LocalPrototype listens on loopback only).
        var peer = http.Connection.RemoteIpAddress;
        bool loopback = peer is not null && IPAddress.IsLoopback(peer.IsIPv4MappedToIPv6 ? peer.MapToIPv4() : peer);
        if (values.Count != 1 || !IsValidDevUser(values[0]) || !loopback)
        {
            return new RequestIdentity(null, AuthReasons.Invalid);
        }

        return new RequestIdentity(new PlayerIdentity(DevProvider, values[0]!.ToLowerInvariant()), AuthReasons.Ok);
    }

    private RequestIdentity Bearer(HttpContext http)
    {
        var values = http.Request.Headers.Authorization;
        if (values.Count == 0)
        {
            return new RequestIdentity(null, AuthReasons.Missing);
        }

        // Exactly one header with the Bearer scheme (case-insensitive) and one space; a token in the URL is never read.
        string? header = values.Count == 1 ? values[0] : null;
        if (header is null || header.Length <= 7 || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogInformation("Request refused: Authorization is not one Bearer token (correlation id {CorrelationId}).", http.TraceIdentifier);
            return new RequestIdentity(null, AuthReasons.Invalid);
        }

        var result = jwt!.Validate(header[7..]);
        if (!result.IsValid)
        {
            logger.LogInformation("Bearer token refused: {Failure} (correlation id {CorrelationId}).", result.Failure, http.TraceIdentifier);
            return new RequestIdentity(null, result.Failure == JwtFailure.Expired ? AuthReasons.Expired : AuthReasons.Invalid);
        }

        return new RequestIdentity(new PlayerIdentity(jwt.Provider, result.Subject!), AuthReasons.Ok);
    }
}

/// <summary>The player a request acts on, or the answer that refuses it.</summary>
public readonly record struct PlayerResolution(string PlayerId, SessionView? Session, IResult? Denied);

/// <summary>
/// Resolves the player of every request on the server side: the single local player in <c>local</c> mode, otherwise the
/// player bound to the authenticated identity. A player id is never taken from the request, so a player can read and
/// change only its own state and runs.
/// </summary>
public sealed class PlayerResolver(LocalGameHost host, string? localPlayerId, RequestAuthenticator? authenticator)
{
    public AuthMode Mode => authenticator?.Mode ?? AuthMode.Local;

    /// <param name="create">Bootstrap creates the player on first use; every other endpoint answers 404 until then.</param>
    public async Task<PlayerResolution> ResolveAsync(HttpContext http, bool create)
    {
        if (authenticator is null)
        {
            return new PlayerResolution(localPlayerId!, null, null);
        }

        var request = authenticator.Authenticate(http);
        if (request.Identity is not { } identity)
        {
            return new PlayerResolution(string.Empty, null, AuthResults.Unauthenticated(http, Mode, request.Reason));
        }

        string? playerId = create
            ? await host.EnsurePlayer.ExecuteAsync(identity, http.RequestAborted)
            : await host.PlayerDirectory.FindPlayerAsync(identity, http.RequestAborted);
        if (playerId is null)
        {
            return new PlayerResolution(string.Empty, null, ApiResults.Error(new GameError(GameErrorCode.NotFound, "No player exists for this identity yet; load /api/v1/bootstrap first."), http));
        }

        return new PlayerResolution(playerId, new SessionView(AuthModes.Name(Mode), DisplayName(identity, playerId)), null);
    }

    /// <summary>For endpoints that need an identity but no player (the dev sandbox analysis); null when the request may go on.</summary>
    public IResult? RequireIdentity(HttpContext http)
    {
        if (authenticator is null)
        {
            return null;
        }

        var request = authenticator.Authenticate(http);
        return request.Identity is null ? AuthResults.Unauthenticated(http, Mode, request.Reason) : null;
    }

    /// <summary>Never a token claim: the dev user name the person chose, or a label derived from the random player id.</summary>
    private string DisplayName(PlayerIdentity identity, string playerId) =>
        Mode == AuthMode.DevUsers ? identity.Subject : "Player " + (playerId.Length > 6 ? playerId[^6..] : playerId);
}

public static class AuthResults
{
    /// <summary>401 with a <c>WWW-Authenticate</c> challenge (RFC 6750 for Bearer) and the structured error body.</summary>
    public static IResult Unauthenticated(HttpContext http, AuthMode mode, string reason)
    {
        string realm = $"realm=\"{RequestAuthenticator.Realm}\"";
        http.Response.Headers.WWWAuthenticate = mode == AuthMode.DevUsers
            ? $"DevUser {realm}"
            : reason switch
            {
                AuthReasons.Missing => $"Bearer {realm}",
                AuthReasons.Expired => $"Bearer {realm}, error=\"invalid_token\", error_description=\"The access token expired\"",
                _ => $"Bearer {realm}, error=\"invalid_token\"",
            };

        string message = mode == AuthMode.DevUsers
            ? reason == AuthReasons.Missing
                ? "Choose a dev player: send the X-Dev-User header with 1-32 letters, digits, '-' or '_'."
                : "X-Dev-User must be one header of 1-32 letters, digits, '-' or '_', sent from this machine."
            : reason switch
            {
                AuthReasons.Missing => "Sign-in required: send an access token of the configured identity provider as a Bearer token.",
                AuthReasons.Expired => "The access token expired; sign in again.",
                _ => "The access token was refused.",
            };

        return Results.Json(
            new ErrorEnvelope(new ErrorBody("Unauthenticated", message, http.TraceIdentifier, new Dictionary<string, object?>
            {
                ["authMode"] = AuthModes.Name(mode),
                ["reason"] = reason,
            })),
            ApiJson.Options,
            statusCode: StatusCodes.Status401Unauthorized);
    }
}

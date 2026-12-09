using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using DominoRush.Server.Auth;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

namespace DominoRush.Server.Http;

/// <summary>
/// InternalShared behind a TLS-terminating proxy or gateway (ADR-0013): a request must arrive from one of the configured
/// proxy addresses, forwarded headers are read from that proxy only (client address and scheme, never the host), and the
/// client must have reached the proxy over HTTPS. Anything else is refused with 403, so a client that bypasses the proxy
/// or an edge that accepted plain HTTP never reaches the game.
/// </summary>
public sealed class ProxyGuard(IReadOnlyList<IPAddress> trustedProxies)
{
    private readonly HashSet<IPAddress> _trusted = [.. trustedProxies.Select(Normalize)];

    /// <summary>Runs before the forwarded headers are applied: the connection itself must come from a trusted proxy.</summary>
    public Task RequireTrustedPeerAsync(HttpContext http, Func<Task> next) =>
        http.Connection.RemoteIpAddress is { } peer && _trusted.Contains(Normalize(peer)) ? next() : RefuseAsync(http);

    /// <summary>Runs after the forwarded headers: the proxy must report that the client used HTTPS.</summary>
    public static Task RequireHttpsAsync(HttpContext http, Func<Task> next) => http.Request.IsHttps ? next() : RefuseAsync(http);

    /// <summary>
    /// X-Forwarded-For and X-Forwarded-Proto from the trusted proxies only, the last hop only and both together.
    /// X-Forwarded-Host is not accepted: host filtering checks the Host header the proxy preserved.
    /// </summary>
    public ForwardedHeadersOptions ForwardedHeaders()
    {
        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1,
            RequireHeaderSymmetry = true,
        };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var proxy in _trusted)
        {
            options.KnownProxies.Add(proxy);
        }

        return options;
    }

    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static Task RefuseAsync(HttpContext http)
    {
        http.Response.StatusCode = StatusCodes.Status403Forbidden;
        return http.Response.WriteAsJsonAsync(
            new ErrorEnvelope(new ErrorBody("Forbidden", "Requests must reach this server through its trusted proxy over HTTPS.", http.TraceIdentifier, null)),
            ApiJson.Options);
    }
}

/// <summary>
/// Per-identity rate limiting with the framework's RateLimiting middleware (ADR-0013): a token bucket per authenticated
/// identity, a smaller one per client address for API requests without an identity, nothing for static files and the
/// health endpoint. A refused request gets 429 with <c>Retry-After</c>, the structured error and the security headers.
/// </summary>
public static class RateLimits
{
    public const string ErrorCode = "RateLimited";

    public static void Configure(RateLimiterOptions options, int perSecond, int burst)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http => PartitionFor(http, perSecond, burst));
        options.OnRejected = WriteRejectedAsync;
    }

    private static RateLimitPartition<string> PartitionFor(HttpContext http, int perSecond, int burst)
    {
        if (!RequestAuthenticator.AppliesTo(http.Request.Path))
        {
            return RateLimitPartition.GetNoLimiter("unlimited");
        }

        // No feature: the single-player local mode, one bucket for its one player.
        var request = http.Features.Get<RequestIdentity>();
        if (request is null)
        {
            return Bucket("local", perSecond, burst);
        }

        if (request.Identity is { } identity)
        {
            return Bucket($"id:{identity.Provider}/{identity.SubjectHash}", perSecond, burst);
        }

        // Unauthenticated API requests (401, 404, 405) share a smaller bucket per client address (the forwarded one behind a proxy).
        string address = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return Bucket("anonymous:" + address, Math.Max(1, perSecond / 2), Math.Max(5, burst / 2));
    }

    private static RateLimitPartition<string> Bucket(string key, int perSecond, int burst) =>
        RateLimitPartition.GetTokenBucketLimiter(key, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = burst,
            TokensPerPeriod = perSecond,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        });

    private static async ValueTask WriteRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        int seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter)
            ? (int)Math.Clamp(Math.Ceiling(retryAfter.TotalSeconds), 1, 3600)
            : 1;
        http.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        await http.Response.WriteAsJsonAsync(
            new ErrorEnvelope(new ErrorBody(ErrorCode, "Too many requests; wait before trying again.", http.TraceIdentifier, new Dictionary<string, object?>
            {
                ["retryAfterSeconds"] = seconds,
            })),
            ApiJson.Options,
            cancellationToken);
    }
}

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


public static class SecurityHeaders
{
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; worker-src 'self'; manifest-src 'self'; style-src 'self'; img-src 'self'; " +
        "font-src 'none'; connect-src 'self'; media-src 'self'; object-src 'none'; base-uri 'none'; form-action 'none'; " +
        "frame-ancestors 'none'";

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

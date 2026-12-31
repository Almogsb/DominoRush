using System.Reflection;
using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.Server.Http;

/// <summary>Body of <c>GET /api/v1/health</c>: liveness and build identity only, never player data.</summary>
/// <param name="StartedAt">When this server process started, in UTC (the server clock).</param>
public sealed record HealthResponse(string Status, string Version, string ConfigVersion, DateTimeOffset StartedAt);

/// <param name="Name">A bounded check label: config, store or disk.</param>
/// <param name="Ok">Whether the check passed; the endpoint answers 503 when any check fails.</param>
/// <param name="Detail">A bounded detail string: a version, a store kind or a free-space figure. Never a path or identity.</param>
public sealed record HealthCheckView(string Name, bool Ok, string Detail);

/// <summary>Body of <c>GET /api/v1/health/ready</c>: deep readiness without player, subject or path data.</summary>
public sealed record ReadyResponse(
    string Status,
    string Version,
    string ConfigVersion,
    string Store,
    long FreeDiskMb,
    DateTimeOffset CheckedAt,
    IReadOnlyList<HealthCheckView> Checks);

/// <summary>Printed by <c>DominoRush.Server --version</c>: the build and the newest data formats it reads and writes.</summary>
public sealed record ServerVersionInfo(string Product, string Version, int PlayerSchemaVersion, int RunSchemaVersion);

public static class ServerInfo
{
    public const string Product = "DominoRush";

    /// <summary>
    /// The product version: <c>Version</c> in Directory.Build.props, or <c>-p:Version=</c> from
    /// scripts\package-release.ps1. The deployment scripts require it to equal the package version after every start.
    /// </summary>
    public static string Version { get; } =
        typeof(ServerInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>
    /// The data formats let the deployment scripts refuse a rollback or a downgrade onto player files that a newer
    /// build has already migrated: migrations are one-way and an older build refuses newer files.
    /// </summary>
    public static string DescribeJson() => JsonSerializer.Serialize(
        new ServerVersionInfo(Product, Version, PlayerDocument.CurrentSchemaVersion, ToppleRun.CurrentSchemaVersion),
        ApiJson.Options);
}

public static class HealthEndpoint
{
    public const string Path = "/api/v1/health";

    public const string ReadyPath = "/api/v1/health/ready";

    /// <summary>Operator-tunable free-space floor in MB; defaults to 50 and is read per probe.</summary>
    public const string MinFreeDiskVariable = "DOMINORUSH_READY_MIN_FREE_MB";

    /// <summary>
    /// Mapped in every host mode. It reads no player file, so it answers even while a player is locked; any other
    /// method gets 405 with <c>Allow: GET</c> through the API fallback, and the API's <c>no-store</c> and security
    /// headers apply like everywhere else.
    /// </summary>
    public static void Map(WebApplication app, LocalGameHost host, ServerOptions options, RequestMetrics metrics, DateTimeOffset startedAt)
    {
        var started = startedAt.ToUniversalTime();
        app.MapGet(Path, IResult () => Results.Json(
            new HealthResponse("ok", ServerInfo.Version, host.GameConfigs.Active.ConfigVersion, started),
            ApiJson.Options));

        // OPS-01: deep readiness for the release/ops drill. It probes the config, the player store and disk space and
        // answers 503 when any check fails. The payload is bounded: no path, player, subject or request data.
        app.MapGet(ReadyPath, async (CancellationToken cancellationToken) =>
        {
            var checks = new List<HealthCheckView>();
            string configVersion = string.Empty;
            try
            {
                configVersion = host.GameConfigs.Active.ConfigVersion;
                checks.Add(new HealthCheckView("config", !string.IsNullOrWhiteSpace(configVersion), configVersion));
            }
            catch (Exception exception)
            {
                checks.Add(new HealthCheckView("config", false, exception.GetType().Name));
            }

            bool storeOk;
            try
            {
                // A missing document is a healthy answer; a store exception is not. No player data is returned.
                await host.Repository.LoadAsync("health_probe", cancellationToken);
                storeOk = true;
            }
            catch (Exception exception)
            {
                storeOk = false;
                checks.Add(new HealthCheckView("store", false, exception.GetType().Name));
            }

            if (storeOk)
            {
                checks.Add(new HealthCheckView("store", true, options.Store.ToString().ToLowerInvariant()));
            }

            long freeMb = 0;
            bool diskOk;
            try
            {
                string dataPath = System.IO.Path.GetFullPath(options.DataDirectory);
                string root = System.IO.Path.GetPathRoot(dataPath) ?? dataPath;
                freeMb = new DriveInfo(root).AvailableFreeSpace / (1024 * 1024);
                diskOk = freeMb >= MinFreeDiskMb();
                checks.Add(new HealthCheckView("disk", diskOk, $"{freeMb} MB free"));
            }
            catch (Exception exception)
            {
                diskOk = false;
                checks.Add(new HealthCheckView("disk", false, exception.GetType().Name));
            }

            bool ready = checks.All(check => check.Ok);
            metrics.SetReady(ready);
            var response = new ReadyResponse(
                ready ? "ready" : "degraded",
                ServerInfo.Version,
                configVersion,
                options.Store.ToString().ToLowerInvariant(),
                freeMb,
                host.Context.Clock.UtcNow,
                checks);
            return Results.Json(response, ApiJson.Options, statusCode: ready ? 200 : 503);
        });
    }

    private static long MinFreeDiskMb()
    {
        string? raw = Environment.GetEnvironmentVariable(MinFreeDiskVariable);
        return long.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long value) && value >= 0
            ? value
            : 50;
    }
}

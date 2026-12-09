using System.Reflection;
using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.Server.Http;

/// <summary>Body of <c>GET /api/v1/health</c>: liveness and build identity only, never player data.</summary>
/// <param name="StartedAt">When this server process started, in UTC (the server clock).</param>
public sealed record HealthResponse(string Status, string Version, string ConfigVersion, DateTimeOffset StartedAt);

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

    /// <summary>
    /// Mapped in every host mode. It reads no player file, so it answers even while a player is locked; any other
    /// method gets 405 with <c>Allow: GET</c> through the API fallback, and the API's <c>no-store</c> and security
    /// headers apply like everywhere else.
    /// </summary>
    public static void Map(WebApplication app, LocalGameHost host, DateTimeOffset startedAt)
    {
        var started = startedAt.ToUniversalTime();
        app.MapGet(Path, IResult () => Results.Json(
            new HealthResponse("ok", ServerInfo.Version, host.GameConfigs.Active.ConfigVersion, started),
            ApiJson.Options));
    }
}

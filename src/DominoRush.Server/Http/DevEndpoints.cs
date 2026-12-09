using System.Text.Json;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Auth;

namespace DominoRush.Server.Http;

public sealed record DevStateResponse(
    string ConfigFile,
    JsonElement Config,
    DevFileStatus FileStatus,
    JsonElement? FileConfig,
    IReadOnlyList<ConfigIssue> FileIssues,
    string ProductionVersion,
    JsonElement Production,
    DevConfigAnalysis Analysis,
    DevPlayerView Player);

public sealed record DevAnalyzeResponse(bool IsValid, IReadOnlyList<ConfigIssue> Issues, DevConfigAnalysis? Analysis);

public sealed record DevSimulateResponse(bool IsValid, IReadOnlyList<ConfigIssue> Issues, DevSimulationResult? Result);

public sealed record DevIncentiveResponse(bool IsValid, IReadOnlyList<ConfigIssue> Issues, IncentiveResult? Result);

public sealed record DevApplyResponse(DevPlayerView Player, DevConfigAnalysis Analysis);

/// <summary>
/// Dev sandbox API, mapped only by a server started with <c>--dev</c>. Analyze and simulate are read-only
/// and never touch the player; every mutation is revision checked, so a repeated request cannot apply twice.
/// </summary>
public static class DevEndpoints
{
    public const string PanelPath = "/dev";
    private const int MaxBodyBytes = 256 * 1024;
    private const int ConfigDepth = 32;

    private static readonly HashSet<string> ConfigFields = new(StringComparer.Ordinal) { "config" };
    private static readonly HashSet<string> SimulateFields = new(StringComparer.Ordinal) { "config", "topples", "stonesPerTopple", "seed", "level" };
    private static readonly HashSet<string> IncentiveFields = new(StringComparer.Ordinal) { "config", "cycles", "seed", "level" };
    private static readonly HashSet<string> ApplyFields = new(StringComparer.Ordinal) { "expectedRevision", "config" };
    private static readonly HashSet<string> RevisionFields = new(StringComparer.Ordinal) { "expectedRevision" };
    private static readonly HashSet<string> PlaceManyFields = new(StringComparer.Ordinal) { "expectedRevision", "count" };
    private static readonly HashSet<string> ChargeFields = new(StringComparer.Ordinal) { "expectedRevision", "amount" };
    private static readonly HashSet<string> TurnsFields = new(StringComparer.Ordinal) { "expectedRevision", "amount" };
    private static readonly HashSet<string> LevelFields = new(StringComparer.Ordinal) { "expectedRevision", "level" };
    private static readonly HashSet<string> LegacyFields = new(StringComparer.Ordinal) { "expectedRevision", "itemId" };

    /// <summary>The panel's incentive simulation stays interactive; the full 100,000-cycle run uses the spec runner.</summary>
    public const int MaxPanelIncentiveCycles = 5_000;

    /// <summary>A normal server answers 404 for the dev panel, exactly as if it did not exist.</summary>
    public static Task HideDevPanelAsync(HttpContext context, Func<Task> next)
    {
        if (context.Request.Path.StartsWithSegments(PanelPath, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return next();
    }

    /// <param name="players">
    /// The requesting player (ADR-0013): the sandbox's own player in the local mode, the requesting dev user's player with
    /// <c>--auth dev-users</c>; analysis and simulation need an identity but no player.
    /// </param>
    public static void Map(WebApplication app, DevSandbox sandbox, PlayerResolver players)
    {
        var dev = app.MapGroup("/api/v1/dev");

        dev.MapGet("/state", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: true);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var player = await sandbox.Tools.GetAsync(requester.PlayerId, http.RequestAborted);
            if (!player.IsSuccess)
            {
                return ApiResults.Error(player.Error, http);
            }

            var file = sandbox.ReadFileState();
            var response = new DevStateResponse(
                sandbox.ConfigFile,
                Parse(sandbox.RunningJson),
                file.Status,
                file.Json is { } text && TryParse(text, out var fileConfig) ? fileConfig : null,
                file.Issues,
                sandbox.Production.ConfigVersion,
                Parse(sandbox.ProductionJson),
                DevEndpoints.Analyze(sandbox.Running),
                player.Value);
            return Results.Json(response, ApiJson.Options);
        });

        dev.MapPost("/analyze", async Task<IResult> (HttpContext http) =>
        {
            if (players.RequireIdentity(http) is { } denied)
            {
                return denied;
            }

            var (body, error) = await ReadAsync(http, ConfigFields);
            if (error is not null)
            {
                return ApiResults.Error(error, http);
            }

            if (!TryGetConfig(body, out string json))
            {
                return ApiResults.Error(GameErrors.Validation("config (object) is required."), http);
            }

            var check = sandbox.Check(json, "request");
            var analysis = check.Config is { } config ? Analyze(config) : null;
            return Results.Json(new DevAnalyzeResponse(check.IsValid, check.Issues, analysis), ApiJson.Options);
        });

        dev.MapPost("/simulate", async Task<IResult> (HttpContext http) =>
        {
            if (players.RequireIdentity(http) is { } denied)
            {
                return denied;
            }

            var (body, error) = await ReadAsync(http, SimulateFields);
            if (error is not null)
            {
                return ApiResults.Error(error, http);
            }

            if (!TryGetConfig(body, out string json)
                || !StrictJson.TryGetInt64(body, "topples", out long topples)
                || !StrictJson.TryGetInt64(body, "stonesPerTopple", out long stonesPerTopple)
                || !StrictJson.TryGetInt64(body, "seed", out long seed))
            {
                return ApiResults.Error(GameErrors.Validation("config (object), topples, stonesPerTopple and seed (integers) are required."), http);
            }

            var check = sandbox.Check(json, "request");
            if (check.Config is not { } config)
            {
                return Results.Json(new DevSimulateResponse(false, check.Issues, null), ApiJson.Options);
            }

            var request = new DevSimulationRequest(ToInt(topples), ToInt(stonesPerTopple), seed)
            {
                Level = StrictJson.TryGetInt64(body, "level", out long level) ? ToInt(level) : null,
            };
            if (DevSimulator.CheckRequest(config, request) is { } invalid)
            {
                return ApiResults.Error(invalid, http);
            }

            var result = DevSimulator.Run(config, request, DevRandom.ForSeed(seed));
            return Results.Json(new DevSimulateResponse(true, [], result), ApiJson.Options);
        });

        // Phase 4: the incentive simulation of spec 13.6 for a draft config (read-only, seeded, bounded).
        dev.MapPost("/incentive", async Task<IResult> (HttpContext http) =>
        {
            if (players.RequireIdentity(http) is { } denied)
            {
                return denied;
            }

            var (body, error) = await ReadAsync(http, IncentiveFields);
            if (error is not null)
            {
                return ApiResults.Error(error, http);
            }

            if (!TryGetConfig(body, out string json)
                || !StrictJson.TryGetInt64(body, "cycles", out long cycles)
                || !StrictJson.TryGetInt64(body, "seed", out long seed))
            {
                return ApiResults.Error(GameErrors.Validation("config (object), cycles and seed (integers) are required."), http);
            }

            var check = sandbox.Check(json, "request");
            if (check.Config is not { } config)
            {
                return Results.Json(new DevIncentiveResponse(false, check.Issues, null), ApiJson.Options);
            }

            var request = new IncentiveRequest(ToInt(cycles), seed, StrictJson.TryGetInt64(body, "level", out long level) ? ToInt(level) : null);
            if (IncentiveSimulator.CheckRequest(config, request, MaxPanelIncentiveCycles) is { } invalid)
            {
                return ApiResults.Error(invalid, http);
            }

            var result = IncentiveSimulator.Run(config, request, DevRandom.ForSeed(seed));
            return Results.Json(new DevIncentiveResponse(true, [], result), ApiJson.Options);
        });

        dev.MapPut("/config", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: false);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var (body, error) = await ReadAsync(http, ApplyFields);
            if (error is not null)
            {
                return ApiResults.Error(error, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision) || !TryGetConfig(body, out string json))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision (integer) and config (object) are required."), http);
            }

            // The requesting player is restarted with the new values; other dev users keep their state (ADR-0013).
            var result = await sandbox.ApplyAsync(json, expectedRevision, requester.PlayerId, http.RequestAborted);
            return result.IsSuccess
                ? Results.Json(new DevApplyResponse(result.Value, Analyze(sandbox.Running)), ApiJson.Options)
                : ApiResults.Error(result.Error, http);
        });

        dev.MapPost("/player/refill", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: false);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var (expectedRevision, error) = await ReadRevisionAsync(http, RevisionFields);
            return error is not null
                ? ApiResults.Error(error, http)
                : ApiResults.From(await sandbox.Tools.RefillTurnsAsync(requester.PlayerId, expectedRevision, http.RequestAborted), http);
        });

        dev.MapPost("/player/grant-turns", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: false);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var (body, error) = await ReadAsync(http, TurnsFields);
            if (error is not null)
            {
                return ApiResults.Error(error, http);
            }

            return !StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision) || !StrictJson.TryGetInt64(body, "amount", out long amount)
                ? ApiResults.Error(GameErrors.Validation("expectedRevision and amount (integers) are required."), http)
                : ApiResults.From(await sandbox.Tools.GrantTurnsAsync(requester.PlayerId, expectedRevision, ToInt(amount), http.RequestAborted), http);
        });
        dev.MapPost("/player/reset", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: false);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var (expectedRevision, error) = await ReadRevisionAsync(http, RevisionFields);
            return error is not null
                ? ApiResults.Error(error, http)
                : ApiResults.From(await sandbox.Tools.ResetAsync(requester.PlayerId, expectedRevision, http.RequestAborted), http);
        });

        dev.MapPost("/player/place-many", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: false);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var (body, error) = await ReadAsync(http, PlaceManyFields);
            if (error is not null)
            {
                return ApiResults.Error(error, http);
            }

            if (!StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision) || !StrictJson.TryGetInt64(body, "count", out long count))
            {
                return ApiResults.Error(GameErrors.Validation("expectedRevision and count (integers) are required."), http);
            }

            return ApiResults.From(await sandbox.Tools.PlaceManyAsync(requester.PlayerId, expectedRevision, ToInt(count), http.RequestAborted), http);
        });

        // Phase 4 dev shortcuts: dev-only tools on the dev player, revision checked and audited as kind Other.
        dev.MapPost("/player/grant-charge", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: false);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var (body, error) = await ReadAsync(http, ChargeFields);
            if (error is not null)
            {
                return ApiResults.Error(error, http);
            }

            return !StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision) || !StrictJson.TryGetInt64(body, "amount", out long amount)
                ? ApiResults.Error(GameErrors.Validation("expectedRevision and amount (integers) are required."), http)
                : ApiResults.From(await sandbox.Tools.GrantChargeAsync(requester.PlayerId, expectedRevision, amount, http.RequestAborted), http);
        });

        dev.MapPost("/player/set-level", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: false);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var (body, error) = await ReadAsync(http, LevelFields);
            if (error is not null)
            {
                return ApiResults.Error(error, http);
            }

            return !StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision) || !StrictJson.TryGetInt64(body, "level", out long level)
                ? ApiResults.Error(GameErrors.Validation("expectedRevision and level (integers) are required."), http)
                : ApiResults.From(await sandbox.Tools.SetLevelAsync(requester.PlayerId, expectedRevision, ToInt(level), http.RequestAborted), http);
        });

        dev.MapPost("/player/give-legacy", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: false);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var (body, error) = await ReadAsync(http, LegacyFields);
            if (error is not null)
            {
                return ApiResults.Error(error, http);
            }

            return !StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision) || !StrictJson.TryGetString(body, "itemId", out string itemId)
                ? ApiResults.Error(GameErrors.Validation("expectedRevision (integer) and itemId (string) are required."), http)
                : ApiResults.From(await sandbox.Tools.GiveLegacyItemAsync(requester.PlayerId, expectedRevision, itemId, http.RequestAborted), http);
        });

        dev.MapPost("/player/new-perfect-target", async Task<IResult> (HttpContext http) =>
        {
            var requester = await players.ResolveAsync(http, create: false);
            if (requester.Denied is { } denied)
            {
                return denied;
            }

            var (expectedRevision, error) = await ReadRevisionAsync(http, RevisionFields);
            return error is not null
                ? ApiResults.Error(error, http)
                : ApiResults.From(await sandbox.Tools.NewPerfectTargetAsync(requester.PlayerId, expectedRevision, http.RequestAborted), http);
        });
    }

    private static Task<(JsonElement Body, GameError? Error)> ReadAsync(HttpContext http, IReadOnlySet<string> fields) =>
        StrictJson.ReadObjectAsync(http.Request, fields, MaxBodyBytes, http.RequestAborted, ConfigDepth);

    /// <summary>Exact odds plus the combo outlook, which is measured with a fixed seed so it is stable while editing.</summary>
    public static DevConfigAnalysis Analyze(GameConfig config) =>
        DevOddsAnalyzer.Analyze(config) with
        {
            ComboOutlook = DevOddsAnalyzer.ComboOutlook(config, DevRandom.ForSeed(OutlookSeed), OutlookSeed),
        };

    private const long OutlookSeed = 0;

    private static async Task<(long ExpectedRevision, GameError? Error)> ReadRevisionAsync(HttpContext http, IReadOnlySet<string> fields)
    {
        var (body, error) = await ReadAsync(http, fields);
        if (error is not null)
        {
            return (0, error);
        }

        return StrictJson.TryGetInt64(body, "expectedRevision", out long expectedRevision)
            ? (expectedRevision, null)
            : (0, GameErrors.Validation("expectedRevision (integer) is required."));
    }

    private static bool TryGetConfig(JsonElement body, out string json)
    {
        json = string.Empty;
        if (!body.TryGetProperty("config", out var config) || config.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        json = config.GetRawText();
        return true;
    }

    // Out-of-range values become values the range checks reject, never a wrapped number.
    private static int ToInt(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static bool TryParse(string json, out JsonElement element)
    {
        try
        {
            element = Parse(json);
            return true;
        }
        catch (JsonException)
        {
            element = default;
            return false;
        }
    }
}


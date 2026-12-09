using System.Globalization;
using System.Text.Json.Nodes;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

internal static class ApiSpecs
{
    private static string PlaceBody(long revision) =>
        string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{revision}}}");

    private static string ErrorCode(string body) => JsonNode.Parse(body)!["error"]!["code"]!.GetValue<string>();

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;

    [Spec("API-01", "Bootstrap returns server time, regenerated turns, sequence, preview, progression and flags")]
    public static async Task Bootstrap()
    {
        using var world = TestWorld.Create(c => c["turns"]!["startingTurns"] = 20, start: false);
        await using var server = await TestServer.StartAsync(world);
        world.Clock.Advance(TimeSpan.FromSeconds(400));
        var boot = await server.BootstrapAsync();
        Check.Equal(world.Clock.UtcNow, DateTimeOffset.Parse(boot["serverTime"]!.GetValue<string>(), CultureInfo.InvariantCulture), "server time comes from IClock");
        Check.Equal(1L, boot["revision"]!.GetValue<long>(), "revision");
        Check.Equal("v1", boot["configVersion"]!.GetValue<string>(), "config version");
        var turns = boot["turnWallet"]!;
        Check.Equal(22, turns["current"]!.GetValue<int>(), "two turns regenerated");
        Check.Equal(30, turns["capacity"]!.GetValue<int>(), "capacity");
        Check.Equal(TestWorld.Epoch.AddSeconds(540), DateTimeOffset.Parse(turns["nextTurnAt"]!.GetValue<string>(), CultureInfo.InvariantCulture), "next turn");
        Check.Equal(0, boot["activeSequence"]!["stones"]!.AsArray().Count, "empty sequence");
        Check.True(boot["activeSequence"]!["preview"] is JsonObject, "preview present");
        Check.Equal(1, boot["progression"]!["level"]!.GetValue<int>(), "progression");
        Check.False(boot["featureFlags"]!["combos"]!.GetValue<bool>(), "combos are off in Phase 1");
        Check.True(boot["featureFlags"]!["fastAnimationUi"]!.GetValue<bool>(), "the UI offers Fast");
        Check.Equal("Normal,Fast,Skip", string.Join(",", boot["animation"]!["uiModes"]!.AsArray().Select(m => m!.GetValue<string>())), "UI animation modes");
        Check.Equal(3, boot["stoneCatalog"]!.AsArray().Count, "Gold, Gem and Mystery in the catalog");
        Check.True(boot["lastRun"] is null, "no run yet");

        var page = await server.Client.GetAsync("/");
        string html = await page.Content.ReadAsStringAsync();
        Check.Equal(200, (int)page.StatusCode, "index status");
        Check.True(html.Contains("id=\"place-button\"", StringComparison.Ordinal) && html.Contains("id=\"topple-button\"", StringComparison.Ordinal), "PLACE and TOPPLE buttons");
        foreach (string asset in new[]
        {
            "/js/app.js", "/js/api.js", "/js/presentation/director.js", "/js/render/canvas2d-renderer.js",
            "/js/render/sequence-strip.js", "/js/ui/sequence-panel.js",
            "/visual/theme.default.json", "/css/app.css",
        })
        {
            Check.Equal(200, (int)(await server.Client.GetAsync(asset)).StatusCode, asset);
        }
    }

    [Spec("API-02", "Mutations require a valid Idempotency-Key header")]
    public static async Task IdempotencyKeyRequired()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        foreach (string? key in new[] { null, "short", "has spaces in it", new string('k', 129), "bad/slash-key" })
        {
            var (status, body, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", PlaceBody(1), key));
            Check.Equal(400, status, $"key '{key}'");
            Check.Equal("ValidationFailed", ErrorCode(body), $"key '{key}' error code");
        }

        var (toppleStatus, _, _) = await server.SendAsync(() => server.PostAsync("/api/v1/topple", "{}", null));
        Check.Equal(400, toppleStatus, "topple without a key");
        Check.Equal(0, (await server.BootstrapAsync())["activeSequence"]!["stones"]!.AsArray().Count, "nothing was placed");
    }

    [Spec("API-03", "Clients send intents only: extra fields, wrong types and non-JSON are rejected")]
    public static async Task IntentsOnly()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        string[] invalid =
        [
            """{"expectedRevision":1,"definitionId":"Gem"}""",
            """{"expectedRevision":1,"reward":{"Coins":1000}}""",
            """{"expectedRevision":"1"}""",
            """{"expectedRevision":1,"expectedRevision":1}""",
            "[1]",
            "{not json",
            string.Empty,
        ];
        int index = 0;
        foreach (string body in invalid)
        {
            var (status, response, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", body, $"api03-key-{index++:D2}"));
            Check.Equal(400, status, $"body {body}: {response}");
        }

        var (mediaStatus, _, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", PlaceBody(1), "api03-text-plain", "text/plain"));
        Check.Equal(415, mediaStatus, "text/plain body");
        var boot = await server.BootstrapAsync();
        string topple = new JsonObject
        {
            ["expectedRevision"] = 1,
            ["sequenceId"] = boot["activeSequence"]!["sequenceId"]!.GetValue<string>(),
            ["animationMode"] = "Normal",
            ["outcomeHash"] = "forged",
        }.ToJsonString();
        var (toppleStatus, _, _) = await server.SendAsync(() => server.PostAsync("/api/v1/topple", topple, "api03-topple"));
        Check.Equal(400, toppleStatus, "topple with a client-supplied outcome");
        Check.Equal(0, (await server.BootstrapAsync())["activeSequence"]!["stones"]!.AsArray().Count, "nothing was placed");
    }

    [Spec("API-04", "Errors are structured with a correlation id; 500 hides internals")]
    public static async Task StructuredErrors()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        var (conflict, conflictBody, conflictResponse) = await server.SendAsync(() => server.PostAsync("/api/v1/place", PlaceBody(5), "api04-conflict"));
        Check.Equal(409, conflict, "stale revision");
        var error = JsonNode.Parse(conflictBody)!["error"]!;
        Check.Equal("RevisionConflict", error["code"]!.GetValue<string>(), "code");
        Check.Equal(1L, error["details"]!["currentRevision"]!.GetValue<long>(), "current revision in details");
        Check.Equal(Header(conflictResponse, "X-Correlation-Id"), error["correlationId"]!.GetValue<string>(), "correlation id matches the header");

        var boot = await server.BootstrapAsync();
        string topple = new JsonObject
        {
            ["expectedRevision"] = 1,
            ["sequenceId"] = boot["activeSequence"]!["sequenceId"]!.GetValue<string>(),
            ["animationMode"] = "Skip",
        }.ToJsonString();
        var (empty, emptyBody, _) = await server.SendAsync(() => server.PostAsync("/api/v1/topple", topple, "api04-empty"));
        Check.Equal(422, empty, "empty topple");
        Check.Equal("SequenceEmpty", ErrorCode(emptyBody), "empty topple code");

        var unknown = await server.Client.GetAsync("/api/v1/does-not-exist");
        Check.Equal(404, (int)unknown.StatusCode, "unknown endpoint");
        Check.Equal("NotFound", ErrorCode(await unknown.Content.ReadAsStringAsync()), "unknown endpoint code");

        world.CrashOnce("state.json", AtomicWritePhase.BeforeTempWrite);
        var (failure, failureBody, failureResponse) = await server.SendAsync(() => server.PostAsync("/api/v1/place", PlaceBody(1), "api04-crash"));
        Check.Equal(500, failure, "unexpected failure");
        var failureError = JsonNode.Parse(failureBody)!["error"]!;
        Check.Equal("InternalError", failureError["code"]!.GetValue<string>(), "generic code");
        Check.Equal(Header(failureResponse, "X-Correlation-Id"), failureError["correlationId"]!.GetValue<string>(), "500 correlation id");
        foreach (string leak in new[] { "Exception", "SimulatedCrash", "   at ", "state.json", world.DataDirectory })
        {
            Check.False(failureBody.Contains(leak, StringComparison.Ordinal), $"the 500 body must not contain '{leak}'");
        }

        Check.Equal(0, (await server.BootstrapAsync())["activeSequence"]!["stones"]!.AsArray().Count, "the failed PLACE changed nothing");
    }

    [Spec("API-05", "Security headers: self-only CSP, nosniff, no framing, no-store on the API")]
    public static async Task SecurityHeadersPresent()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        foreach (string path in new[] { "/", "/js/app.js", "/api/v1/bootstrap", "/api/v1/does-not-exist" })
        {
            var response = await server.Client.GetAsync(path);
            string csp = Header(response, "Content-Security-Policy") ?? string.Empty;
            foreach (string directive in new[] { "default-src 'self'", "connect-src 'self'", "script-src 'self'", "font-src 'none'", "frame-ancestors 'none'", "object-src 'none'" })
            {
                Check.True(csp.Contains(directive, StringComparison.Ordinal), $"{path}: CSP lacks {directive}: '{csp}'");
            }

            Check.False(csp.Contains("unsafe-inline", StringComparison.Ordinal) || csp.Contains("unsafe-eval", StringComparison.Ordinal), $"{path}: CSP allows unsafe code");
            Check.Equal("nosniff", Header(response, "X-Content-Type-Options"), $"{path}: nosniff");
            Check.Equal("DENY", Header(response, "X-Frame-Options"), $"{path}: framing");
            Check.Equal("no-referrer", Header(response, "Referrer-Policy"), $"{path}: referrer policy");
            Check.False(response.Headers.Contains("Server"), $"{path}: no Server header");
            if (path.StartsWith("/api", StringComparison.Ordinal))
            {
                Check.Equal("no-store", response.Headers.CacheControl?.ToString(), $"{path}: cache control");
            }
        }
    }

    [Spec("API-06", "Unknown or malformed run ids give 404 or 400, never 500")]
    public static async Task UnknownRun()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        var missing = await server.Client.GetAsync("/api/v1/topples/run_999999");
        Check.Equal(404, (int)missing.StatusCode, "unknown run");
        Check.Equal("NotFound", ErrorCode(await missing.Content.ReadAsStringAsync()), "unknown run code");
        foreach (string path in new[] { "/api/v1/topples/..%2Fstate", "/api/v1/topples/a.b", "/api/v1/topples/run%3A1" })
        {
            int status = (int)(await server.Client.GetAsync(path)).StatusCode;
            Check.True(status is 400 or 404, $"{path}: status {status}");
        }
    }

    [Spec("API-07", "Config validation endpoint exists only for local development and reports Mystery positivity")]
    public static async Task AdminValidate()
    {
        using (var world = TestWorld.Create(start: false))
        {
            await using var server = await TestServer.StartAsync(world);
            var (status, _, _) = await server.SendAsync(() => server.PostAsync("/api/v1/admin/config/validate", null, null));
            Check.Equal(404, status, "disabled unless dev admin is enabled");
        }

        using var devWorld = TestWorld.Create(start: false);
        await using var devServer = await TestServer.StartAsync(devWorld, devAdmin: true);
        var (installedStatus, installedBody, _) = await devServer.SendAsync(() => devServer.PostAsync("/api/v1/admin/config/validate", null, null));
        Check.Equal(200, installedStatus, "validate installed configs");
        Check.True(JsonNode.Parse(installedBody)!["isValid"]!.GetValue<bool>(), "installed configs are valid: " + installedBody);

        var invalid = SpecJson.LoadRepoConfig();
        ConfigEdit.FirstOutcome(invalid)["minimumValue"] = 0;
        var (invalidStatus, invalidBody, _) = await devServer.SendAsync(() => devServer.PostAsync("/api/v1/admin/config/validate", invalid.ToJsonString(), null));
        Check.Equal(200, invalidStatus, "validate a posted config");
        var report = JsonNode.Parse(invalidBody)!;
        Check.False(report["isValid"]!.GetValue<bool>(), "a zero Mystery outcome is invalid");
        var paths = report["reports"]![0]!["issues"]!.AsArray().Select(i => i!["path"]!.GetValue<string>()).ToList();
        Check.True(paths.Any(p => p.Contains("outcomes[0].minimumValue", StringComparison.Ordinal)), "the issue points at the Mystery minimum: " + string.Join(", ", paths));

        var (mediaStatus, _, _) = await devServer.SendAsync(() => devServer.PostAsync("/api/v1/admin/config/validate", invalid.ToJsonString(), null, "text/plain"));
        Check.Equal(415, mediaStatus, "non-JSON config");
    }

    [Spec("API-08", "Only loopback Host headers are accepted")]
    public static async Task HostFiltering()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        foreach (var (host, expected) in new[] { ("evil.example", 400), ("localhost", 200), ("127.0.0.1", 200) })
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/bootstrap");
            request.Headers.Host = host;
            int status = (int)(await server.Client.SendAsync(request)).StatusCode;
            Check.Equal(expected, status, $"Host '{host}'");
        }
    }
}

using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

internal static class ScenarioSpecs
{
    [Spec("SCN-01", "Build, restart, continue, topple, grant once, reset and replay")]
    public static Task VerticalSlice() => ScenarioRunner.RunAsync("phase1-vertical-slice.json");

    [Spec("SCN-02", "Double click and lost-response retry produce exactly one effect")]
    public static Task RetryAndDoubleClick() => ScenarioRunner.RunAsync("phase1-retry-double-click.json");
}

/// <summary>
/// Executes <c>tests/scenarios/*.json</c> against the real HTTP server. "restart" stops the server and
/// starts a new one on the same data directory, which is the real close-and-reopen path.
/// </summary>
internal static class ScenarioRunner
{
    public static async Task RunAsync(string fileName)
    {
        var scenario = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "scenarios", fileName)))!.AsObject();
        using var world = TestWorld.Create(start: false);
        var server = await TestServer.StartAsync(world);
        var sent = new Dictionary<string, SentIntent>(StringComparer.Ordinal);
        int number = 0;
        try
        {
            foreach (var node in scenario["steps"]!.AsArray())
            {
                number++;
                var step = node!.AsObject();
                string action = step["do"]!.GetValue<string>();
                string where = $"{scenario["id"]} step {number} ({action})";
                var walletBefore = Wallet(await server.BootstrapAsync());
                var responses = new List<(int Status, string Body)>();
                string? key = step["key"]?.GetValue<string>() ?? step["of"]?.GetValue<string>();

                switch (action)
                {
                    case "bootstrap":
                        break;
                    case "restart":
                        await server.DisposeAsync();
                        server = await TestServer.StartAsync(world);
                        break;
                    case "advanceSeconds":
                        world.Clock.Advance(TimeSpan.FromSeconds(step["seconds"]!.GetValue<int>()));
                        break;
                    case "place":
                    case "topple":
                        responses = await SendIntentAsync(server, world, step, action == "place", key!, walletBefore, sent);
                        break;
                    case "retry":
                        var original = sent[key!];
                        ArmFault(world, step["fault"]?.GetValue<string>());
                        var retried = await server.SendAsync(() => server.PostAsync(original.Path, original.Body, original.Key));
                        world.FaultHook = null;
                        responses.Add((retried.Status, retried.Body));
                        if (retried.Status == 200)
                        {
                            original.SuccessBody ??= retried.Body;
                        }

                        break;
                    case "replay":
                        string runId = JsonNode.Parse(sent[key!].SuccessBody!)!["runId"]!.GetValue<string>();
                        var replay = await server.Client.GetAsync($"/api/v1/topples/{runId}");
                        responses.Add(((int)replay.StatusCode, await replay.Content.ReadAsStringAsync()));
                        break;
                    default:
                        throw new SpecFailedException($"{where}: unknown action '{action}'.");
                }

                if (step["expect"] is JsonObject expect)
                {
                    await VerifyAsync(server, expect, responses, walletBefore, key, sent, where);
                }
            }
        }
        finally
        {
            world.FaultHook = null;
            await server.DisposeAsync();
        }
    }

    private static async Task<List<(int Status, string Body)>> SendIntentAsync(
        TestServer server,
        TestWorld world,
        JsonObject step,
        bool isPlace,
        string key,
        Dictionary<string, long> walletBefore,
        Dictionary<string, SentIntent> sent)
    {
        var boot = await server.BootstrapAsync();
        long revision = boot["revision"]!.GetValue<long>();
        long expectedRevision = step["expectedRevision"] switch
        {
            null => revision,
            JsonValue value when value.TryGetValue(out string? text) && text == "stale" => revision - 1,
            JsonValue value => value.GetValue<long>(),
            _ => throw new SpecFailedException("expectedRevision must be a number or \"stale\"."),
        };

        var body = new JsonObject { ["expectedRevision"] = expectedRevision };
        if (!isPlace)
        {
            body["sequenceId"] = boot["activeSequence"]!["sequenceId"]!.GetValue<string>();
            body["animationMode"] = step["mode"]?.GetValue<string>() ?? AnimationModes.Normal;
        }

        string path = isPlace ? "/api/v1/place" : "/api/v1/topple";
        string json = body.ToJsonString();
        int count = step["count"]?.GetValue<int>() ?? 1;
        ArmFault(world, step["fault"]?.GetValue<string>());
        var results = await Task.WhenAll(Enumerable.Range(0, count).Select(_ => server.SendAsync(() => server.PostAsync(path, json, key))));
        world.FaultHook = null;

        // The first use of a key is the original intent; later reuse (conflict checks) never replaces it.
        if (!sent.ContainsKey(key))
        {
            sent[key] = new SentIntent(path, json, key, walletBefore)
            {
                SuccessBody = results.FirstOrDefault(r => r.Status == 200).Body,
            };
        }

        return results.Select(r => (r.Status, r.Body)).ToList();
    }

    private static void ArmFault(TestWorld world, string? fault)
    {
        switch (fault)
        {
            case null:
                break;
            case "afterCommit":
                world.CrashOnce("state.json", AtomicWritePhase.Replaced);
                break;
            case "beforeCommit":
                world.CrashOnce("state.json", AtomicWritePhase.TempWritten);
                break;
            default:
                throw new SpecFailedException($"Unknown fault '{fault}'.");
        }
    }

    private static async Task VerifyAsync(
        TestServer server,
        JsonObject expect,
        List<(int Status, string Body)> responses,
        Dictionary<string, long> walletBefore,
        string? key,
        Dictionary<string, SentIntent> sent,
        string where)
    {
        var boot = await server.BootstrapAsync();
        var walletAfter = Wallet(boot);
        foreach (var (name, value) in expect)
        {
            switch (name)
            {
                case "status":
                    foreach (var response in responses)
                    {
                        Check.Equal(value!.GetValue<int>(), response.Status, $"{where}: status ({response.Body})");
                    }

                    break;
                case "errorCode":
                    foreach (var response in responses)
                    {
                        Check.Equal(value!.GetValue<string>(), JsonNode.Parse(response.Body)!["error"]!["code"]!.GetValue<string>(), $"{where}: error code");
                    }

                    break;
                case "allBodiesEqual":
                    Check.Equal(1, responses.Select(r => r.Body).Distinct().Count(), $"{where}: all response bodies are identical");
                    break;
                case "sameBodyAs":
                    Check.Equal(sent[value!.GetValue<string>()].SuccessBody, responses[0].Body, $"{where}: same body as the original success");
                    break;
                case "turns":
                    Check.Equal(value!.GetValue<int>(), boot["turnWallet"]!["current"]!.GetValue<int>(), $"{where}: turns");
                    break;
                case "length":
                    Check.Equal(value!.GetValue<int>(), boot["activeSequence"]!["stones"]!.AsArray().Count, $"{where}: sequence length");
                    break;
                case "revision":
                    Check.Equal(value!.GetValue<long>(), boot["revision"]!.GetValue<long>(), $"{where}: revision");
                    break;
                case "coins":
                    Check.Equal(value!.GetValue<long>(), walletAfter.GetValueOrDefault("Coins"), $"{where}: coins");
                    break;
                case "gems":
                    Check.Equal(value!.GetValue<long>(), walletAfter.GetValueOrDefault("Gems"), $"{where}: gems");
                    break;
                case "walletUnchanged":
                    Check.True(SameWallet(walletBefore, walletAfter), $"{where}: wallet unchanged");
                    break;
                case "walletDeltaEqualsLedger":
                    // Relative to the wallet before the original intent, so a retry proves "granted exactly once".
                    var origin = sent[key!];
                    var totals = JsonNode.Parse(origin.SuccessBody!)!["ledgerSummary"]!["totals"]!.AsArray();
                    foreach (string type in walletAfter.Keys.Union(origin.WalletBefore.Keys))
                    {
                        long granted = totals.Where(t => t!["rewardType"]!.GetValue<string>() == type).Sum(t => t!["amount"]!.GetValue<long>());
                        Check.Equal(granted, walletAfter.GetValueOrDefault(type) - origin.WalletBefore.GetValueOrDefault(type), $"{where}: {type} delta equals the ledger");
                    }

                    break;
                case "lastRunIs":
                    string expectedRun = JsonNode.Parse(sent[value!.GetValue<string>()].SuccessBody!)!["runId"]!.GetValue<string>();
                    Check.Equal(expectedRun, boot["lastRun"]?["runId"]?.GetValue<string>(), $"{where}: last run");
                    break;
                default:
                    throw new SpecFailedException($"{where}: unknown expectation '{name}'.");
            }
        }
    }

    private static Dictionary<string, long> Wallet(JsonObject boot) =>
        boot["wallet"]!.AsArray().ToDictionary(b => b!["rewardType"]!.GetValue<string>(), b => b!["amount"]!.GetValue<long>());

    private static bool SameWallet(Dictionary<string, long> a, Dictionary<string, long> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out long amount) && amount == pair.Value);

    private sealed class SentIntent(string path, string body, string key, Dictionary<string, long> walletBefore)
    {
        public string Path { get; } = path;

        public string Body { get; } = body;

        public string Key { get; } = key;

        public Dictionary<string, long> WalletBefore { get; } = walletBefore;

        public string? SuccessBody { get; set; }
    }
}

internal static class PerformanceSpecs
{
    [Spec("PERF-01", "Local bootstrap stays under 500 ms")]
    public static async Task BootstrapLatency()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world);
        for (int i = 0; i < 5; i++)
        {
            await server.BootstrapAsync();
        }

        var samples = new List<double>();
        for (int i = 0; i < 50; i++)
        {
            var watch = Stopwatch.StartNew();
            await server.BootstrapAsync();
            samples.Add(watch.Elapsed.TotalMilliseconds);
        }

        Report("PERF-01", "bootstrap over HTTP", samples, 500);
    }

    [Spec("PERF-02", "Local PLACE p95 stays under 200 ms")]
    public static async Task PlaceLatency()
    {
        // A shared CI runner is slower than a developer machine; the correctness checks stay strict and only the
        // ceiling is relaxed (the same rule as LOAD-01), never below the product budget on a normal machine.
        double limit = double.TryParse(Environment.GetEnvironmentVariable("DOMINORUSH_PERF_P95_MS"), NumberStyles.Float, CultureInfo.InvariantCulture, out double configured) ? configured : 200;
        await Measurements.CheckLatencyAsync("PLACE over HTTP", limit, () => PlaceP95Async(limit));
    }

    private static async Task<double> PlaceP95Async(double limit)
    {
        using var world = TestWorld.Create(
            c =>
            {
                c["turns"]!["startingCapacity"] = 100;
                c["turns"]!["startingTurns"] = 100;
            },
            start: false);
        await using var server = await TestServer.StartAsync(world);
        long revision = 1;
        var samples = new List<double>();
        for (int i = 0; i < 65; i++)
        {
            string body = string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{revision}}}");
            var watch = Stopwatch.StartNew();
            var (status, response, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", body, string.Create(CultureInfo.InvariantCulture, $"perf-place-{i:D3}")));
            watch.Stop();
            Check.Equal(200, status, "place " + response);
            revision++;
            if (i >= 5)
            {
                samples.Add(watch.Elapsed.TotalMilliseconds);
            }
        }

        return Record("PERF-02", "PLACE over HTTP", samples, limit);
    }

    [Spec("PERF-03", "TOPPLE of 500 stones resolves under 1 s p95 without rendering")]
    public static void ToppleResolveLatency()
    {
        var config = ConfigCases.Shipped;
        var snapshot = SpecData.Snapshot(config, SpecData.Mixed(500));
        var factory = new HmacRandomStreamFactory(TestWorld.DefaultKey);
        ToppleResolver.Resolve(snapshot, config, "run_warmup", factory);
        var samples = new List<double>();
        for (int i = 0; i < 25; i++)
        {
            var watch = Stopwatch.StartNew();
            var outcome = ToppleResolver.Resolve(snapshot, config, string.Create(CultureInfo.InvariantCulture, $"run_perf{i:D2}"), factory);
            samples.Add(watch.Elapsed.TotalMilliseconds);
            Check.Equal(500, outcome.AbilityEvents.Count, "every stone executed");
        }

        Report("PERF-03", "500-stone TOPPLE resolution", samples, 1000);
    }

    private static void Report(string id, string what, List<double> samples, double limitMs)
    {
        double p95 = Record(id, what, samples, limitMs);
        Check.True(p95 < limitMs, $"{what}: p95 {Measurements.Ms(p95)} exceeds {Measurements.Ms(limitMs)}");
    }

    private static double Record(string id, string what, List<double> samples, double limitMs)
    {
        double p50 = Measurements.Percentile(samples, 50);
        double p95 = Measurements.Percentile(samples, 95);
        Measurements.Record(id, $"{what}: p50 {Measurements.Ms(p50)}, p95 {Measurements.Ms(p95)}, max {Measurements.Ms(samples.Max())} over {samples.Count} samples (limit {Measurements.Ms(limitMs)})");
        return p95;
    }
}

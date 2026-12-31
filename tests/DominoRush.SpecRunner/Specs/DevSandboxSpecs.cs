using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server;

namespace DominoRush.SpecRunner;

/// <summary>Dev sandbox (server started with --dev): odds, simulation, isolation and config changes.</summary>
internal static class DevSandboxSpecs
{
    private static string RepoDevConfig => Path.Combine(RepoPaths.ConfigDirectory, "dev", DevSandbox.ConfigFileName);

    [Spec("DEV-01", "The dev config is valid, versioned 'dev', never installed as a game config; --dev has its own data and port")]
    public static void DevConfigAndOptions()
    {
        var report = ConfigCases.Repo.ValidateDocument(File.ReadAllText(RepoDevConfig), "config/dev/game-config.dev.json", out var config);
        Check.True(report.IsValid, "config/dev/game-config.dev.json: " + ConfigCases.Format(report.Issues));
        Check.Equal(DevSandbox.ConfigVersion, config!.ConfigVersion, "dev config version");
        Check.Equal("1,2,3,5,8,10", string.Join(",", config.Line?.Bets ?? []), "dev bet ladder: multipliers grow with turns");
        Check.True(config.Line?.BetGrowth == true, "the dev ladder grows past its base levels with turns");
        Check.False(ConfigCases.Repo.Versions.Contains(DevSandbox.ConfigVersion), "the normal server never installs the dev config");
        Check.Equal("v18", ConfigCases.Repo.Active.ConfigVersion, "active game config");

        var normal = ServerOptions.FromArgs([]);
        var dev = ServerOptions.FromArgs(["--dev"]);
        Check.False(normal.DevMode || normal.EnableDevAdmin, "normal mode by default");
        Check.Equal(ServerOptions.DefaultPort, normal.Port, "normal port");
        Check.True(dev.DevMode && dev.EnableDevAdmin, "--dev enables the sandbox and dev admin");
        Check.Equal(ServerOptions.DefaultDevPort, dev.Port, "dev port");
        Check.Equal(Path.Combine(normal.DataDirectory, "dev"), dev.DataDirectory, "the sandbox never shares the real player's data");
        Check.Throws<ArgumentException>(() => ServerOptions.FromArgs(["--dev-config", "x.json"]), "--dev-config without --dev");
    }

    [Spec("DEV-02", "Odds analysis gives the exact chances of the real draw, expected rewards and the real TOPPLE pacing")]
    public static void OddsAnalysis()
    {
        var config = ConfigCases.Repo.Find("v1")!;
        var analysis = DevOddsAnalyzer.Analyze(config);
        Near(0.7, Chance(analysis, "Gold"), "Gold chance");
        Near(0.2, Chance(analysis, "Gem"), "Gem chance");
        Near(0.1, Chance(analysis, "Mystery"), "Mystery chance");
        Near(1.0, analysis.PlaceOutcomes.Sum(o => o.Probability), "every possible PLACE result together");
        Near(0.1 * 0.65, analysis.PlaceOutcomes.Single(o => o.MysteryOutcomeId == "coins-bonus").Probability, "Mystery Coins result");

        // Hand computed for v1: 0.7 x 10 + 0.1 x 0.65 x (15 + 40) / 2 Coins and 0.2 x 1 + 0.1 x 0.35 x (1 + 3) / 2 Gems.
        Near(8.7875, analysis.ExpectedPerPlace.Single(e => e.RewardType == "Coins").Total, "Coins per PLACE");
        Near(0.27, analysis.ExpectedPerPlace.Single(e => e.RewardType == "Gems").Total, "Gems per PLACE");
        Near(20, analysis.Turns.TurnsPerHour, "turns per hour at 180 s");
        Check.Equal(30L * 180, analysis.Turns.SecondsToRefillFromEmpty, "refill time");

        // Disabled and locked stones are excluded exactly as the draw excludes them.
        var narrowed = DevOddsAnalyzer.Analyze(config with
        {
            Stones = [.. config.Stones.Select(s => s.Id switch
            {
                "Gem" => s with { Enabled = false },
                "Mystery" => s with { UnlockLevel = 2 },
                _ => s,
            })],
        });
        Near(1.0, Chance(narrowed, "Gold"), "only Gold can be drawn");
        Near(0.0, Chance(narrowed, "Mystery"), "a locked stone has no chance");
        Check.Equal("Disabled", narrowed.Stones.Single(s => s.Id == "Gem").IneligibleReason, "disabled reason");
        Check.Equal("Unlocks at level 2", narrowed.Stones.Single(s => s.Id == "Mystery").IneligibleReason, "locked reason");

        // The pacing shown per length is that of a real TOPPLE of that length.
        var random = new HmacRandomStreamFactory(TestWorld.DefaultKey);
        foreach (var row in analysis.Lengths)
        {
            var timeline = ToppleResolver.Resolve(SpecData.Snapshot(config, SpecData.Mixed(row.Length)), config, "run_dev_timing", random).AnimationTimeline;
            Check.Equal(timeline.StoneIntervalMs, row.StoneIntervalMs, $"{row.Length} stones: stone interval");
            Check.Equal(timeline.NormalDurationMs, row.TimelineNormalMs, $"{row.Length} stones: timeline length");
        }
    }

    [Spec("DEV-03", "Simulation runs the real draw and resolver, converges to the analysis and is reproduced by its seed")]
    public static void Simulation()
    {
        var config = ConfigCases.Repo.Find("v1")!;
        var request = new DevSimulationRequest(400, 25, 1);
        var first = DevSimulator.Run(config, request, DevRandom.ForSeed(1));
        var again = DevSimulator.Run(config, request, DevRandom.ForSeed(1));
        var other = DevSimulator.Run(config, request with { Seed = 2 }, DevRandom.ForSeed(2));
        Check.Equal(SpecJson.Serialize(first), SpecJson.Serialize(again), "the same seed gives the same report");
        Check.NotEqual(SpecJson.Serialize(first with { Seed = 2 }), SpecJson.Serialize(other), "another seed draws other stones");
        Check.Equal(10_000L, first.StonesPlaced, "stones placed");
        Check.Equal(400, first.QualifyingTopples, "25-stone topples qualify");

        foreach (var stone in first.Stones)
        {
            Check.True(Math.Abs(stone.Observed - stone.Expected) < 0.02, $"{stone.StoneId}: observed {stone.Observed} vs configured {stone.Expected}");
        }

        var pool = config.MysteryPools.Single();
        foreach (var mystery in first.MysteryOutcomes)
        {
            var outcome = pool.Outcomes.Single(o => o.Id == mystery.OutcomeId);
            Check.True(
                mystery.Count > 0 && mystery.MinimumSeen >= outcome.MinimumValue && mystery.MaximumSeen <= outcome.MaximumValue,
                $"{mystery.OutcomeId}: every amount inside [{outcome.MinimumValue}, {outcome.MaximumValue}]");
        }

        var coins = first.RewardsPerTopple.Single(r => r.RewardType == "Coins");
        Check.True(Math.Abs(coins.Average - coins.ExpectedAverage) < coins.ExpectedAverage * 0.03, $"Coins per topple {coins.Average} vs expected {coins.ExpectedAverage}");
        Check.True(DevSimulator.CheckRequest(config, new DevSimulationRequest(1, config.Sequence.MaxTechnicalLength + 1, 1)) is not null, "longer than maxTechnicalLength is refused");
        Check.True(DevSimulator.CheckRequest(config, new DevSimulationRequest(10_000, 500, 1)) is not null, "unbounded work is refused");

        // With combos (v2) the exact analysis still covers the base part; combos come on top and are all reported.
        var v2 = ConfigCases.Repo.Find("v2")!;
        var combos = DevSimulator.Run(v2, request, DevRandom.ForSeed(1));
        var v2Coins = combos.RewardsPerTopple.Single(r => r.RewardType == "Coins");
        double comboCoins = combos.ComboRewardsPerTopple.Single(r => r.RewardType == "Coins").Average;
        Check.True(comboCoins > 0, "25-stone topples earn combo Coins");
        Check.True(Math.Abs(v2Coins.Average - comboCoins - v2Coins.ExpectedAverage) < v2Coins.ExpectedAverage * 0.03, $"v2 base Coins per topple {v2Coins.Average - comboCoins} vs expected {v2Coins.ExpectedAverage}");
        Check.Equal(string.Join(",", v2.Combos.Select(c => c.Id).Order(StringComparer.Ordinal)), string.Join(",", combos.Combos.Select(c => c.ComboId).Order(StringComparer.Ordinal)), "every combo is reported");
        Check.True(combos.Wilds is { WildStones: > 0 } wilds && wilds.Matched <= wilds.WildStones && wilds.CountedAs.Sum(c => c.Count) == wilds.Matched, "Wild statistics add up");
    }

    [Spec("DEV-04", "Dev endpoints, dev panel and the devTools flag exist only on a server started with --dev")]
    public static async Task OnlyInDevMode()
    {
        using (var world = TestWorld.Create(start: false))
        {
            await using var server = await TestServer.StartAsync(world, devAdmin: true);
            foreach (string path in new[] { "/api/v1/dev/state", "/dev/", "/dev/index.html", "/dev/dev.js", "/DEV/dev.css" })
            {
                Check.Equal(404, (int)(await server.Client.GetAsync(path)).StatusCode, $"normal server: {path}");
            }

            Check.Equal(404, (await PostJsonAsync(server, "/api/v1/dev/player/refill", Revision(1))).Status, "normal server: dev shortcut");
            Check.False((await server.BootstrapAsync())["featureFlags"]!["devTools"]!.GetValue<bool>(), "normal bootstrap flag");
        }

        using var devWorld = TestWorld.Create(start: false);
        await using var dev = await TestServer.StartAsync(devWorld, devMode: true);
        Check.True(File.Exists(devWorld.DevConfigFile), "the dev config is created from the production config");
        var state = await GetJsonAsync(dev, "/api/v1/dev/state");
        Check.Equal("dev", state["config"]!["configVersion"]!.GetValue<string>(), "running dev config");
        Check.Equal("v1", state["productionVersion"]!.GetValue<string>(), "production reference");
        Check.Equal("InSync", state["fileStatus"]!.GetValue<string>(), "file status");
        Check.Equal(3, state["analysis"]!["stones"]!.AsArray().Count, "analysis of the running config");

        var page = await dev.Client.GetAsync("/dev/");
        Check.Equal(200, (int)page.StatusCode, "dev panel");
        Check.True((await page.Content.ReadAsStringAsync()).Contains("DEV sandbox", StringComparison.Ordinal), "dev panel content");
        Check.Equal(200, (int)(await dev.Client.GetAsync("/dev/dev.js")).StatusCode, "dev panel script");
        Check.True((await dev.BootstrapAsync())["featureFlags"]!["devTools"]!.GetValue<bool>(), "dev bootstrap flag");

        // Analyze and simulate never touch the player or the file.
        byte[] file = File.ReadAllBytes(devWorld.DevConfigFile);
        string data = DataSnapshot(devWorld.DataDirectory);
        string config = state["config"]!.ToJsonString();
        Check.Equal(200, (await PostJsonAsync(dev, "/api/v1/dev/analyze", $"{{\"config\":{config}}}")).Status, "analyze");
        var simulated = await PostJsonAsync(dev, "/api/v1/dev/simulate", $"{{\"config\":{config},\"topples\":50,\"stonesPerTopple\":10,\"seed\":3}}");
        Check.Equal(200, simulated.Status, "simulate: " + simulated.Body);
        Check.Equal(500L, JsonNode.Parse(simulated.Body)!["result"]!["stonesPlaced"]!.GetValue<long>(), "simulated stones");
        Check.Equal(400, (await PostJsonAsync(dev, "/api/v1/dev/simulate", $"{{\"config\":{config},\"topples\":0,\"stonesPerTopple\":10,\"seed\":3}}")).Status, "out-of-range simulation");
        Check.True(file.SequenceEqual(File.ReadAllBytes(devWorld.DevConfigFile)), "the dev config file is untouched");
        Check.Equal(data, DataSnapshot(devWorld.DataDirectory), "the dev player is untouched");
    }

    [Spec("DEV-05", "Applying a dev config validates it, takes effect at once and restarts the dev player under the revision check")]
    public static async Task ApplyConfig()
    {
        using var world = TestWorld.Create(start: false);
        await using var server = await TestServer.StartAsync(world, devMode: true);
        var state = await GetJsonAsync(server, "/api/v1/dev/state");
        long revision = state["player"]!["revision"]!.GetValue<long>();
        var config = state["config"]!.AsObject();
        byte[] file = File.ReadAllBytes(world.DevConfigFile);
        string data = DataSnapshot(world.DataDirectory);

        var invalid = config.DeepClone().AsObject();
        ConfigEdit.FirstOutcome(invalid)["minimumValue"] = 0;
        var refused = await PutConfigAsync(server, revision, invalid);
        Check.Equal(400, refused.Status, "a zero Mystery outcome is refused");
        Check.True(refused.Body.Contains("outcomes[0].minimumValue", StringComparison.Ordinal), "the issue names the field: " + refused.Body);

        var relabelled = config.DeepClone().AsObject();
        relabelled["configVersion"] = "v9";
        Check.Equal(400, (await PutConfigAsync(server, revision, relabelled)).Status, "the sandbox only plays the dev version");

        var tuned = config.DeepClone().AsObject();
        tuned["turns"]!["regenerationIntervalSeconds"] = 30;
        tuned["turns"]!["startingCapacity"] = 200;
        tuned["turns"]!["startingTurns"] = 200;
        tuned["turns"]!["maxCapacity"] = 200;
        ConfigEdit.Stone(tuned, "Mystery")["weight"] = 70;
        Check.Equal(409, (await PutConfigAsync(server, revision - 1, tuned)).Status, "a stale revision is refused");
        Check.True(file.SequenceEqual(File.ReadAllBytes(world.DevConfigFile)), "refused applies leave the file untouched");
        Check.Equal(data, DataSnapshot(world.DataDirectory), "refused applies leave the player untouched");

        var applied = await PutConfigAsync(server, revision, tuned);
        Check.Equal(200, applied.Status, "apply: " + applied.Body);
        var response = JsonNode.Parse(applied.Body)!;
        Check.Equal(revision + 1, response["player"]!["revision"]!.GetValue<long>(), "the revision keeps rising");
        var mysteryOdds = response["analysis"]!["stones"]!.AsArray().Single(s => s!["id"]!.GetValue<string>() == "Mystery")!;
        Near(70.0 / 160, mysteryOdds["probability"]!.GetValue<double>(), "new Mystery chance");
        Check.Equal(30, JsonNode.Parse(File.ReadAllText(world.DevConfigFile))!["turns"]!["regenerationIntervalSeconds"]!.GetValue<int>(), "the file holds the applied values");

        var boot = await server.BootstrapAsync();
        Check.Equal(200, boot["turnWallet"]!["current"]!.GetValue<int>(), "fresh turns");
        Check.Equal(200, boot["turnWallet"]!["capacity"]!.GetValue<int>(), "new capacity");
        Check.Equal(30, boot["turnWallet"]!["regenerationIntervalSeconds"]!.GetValue<int>(), "new regeneration interval");
        Check.Equal(0, boot["activeSequence"]!["stones"]!.AsArray().Count, "the dev player restarted with an empty sequence");

        // The next draws use the new weights (fixed key and ids, so this is deterministic).
        var placed = await PostJsonAsync(server, "/api/v1/dev/player/place-many", string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{revision + 1},\"count\":200}}"));
        Check.Equal(200, placed.Status, "place-many: " + placed.Body);
        int mystery = JsonNode.Parse(placed.Body)!["placedStones"]!.AsArray()
            .Where(c => c!["stoneId"]!.GetValue<string>() == "Mystery")
            .Sum(c => c!["count"]!.GetValue<int>());
        Check.True(mystery > 50, $"weight 70 of 160 draws many Mystery stones (got {mystery} of 200; 10 of 100 would give about 20)");
    }

    [Spec("DEV-06", "Dev shortcuts draw exactly like PLACE clicks under the revision check; a changed dev config restarts the player")]
    public static async Task ShortcutsAndRestart()
    {
        using var world = TestWorld.Create(start: false);
        using var clicked = TestWorld.Create(start: false);
        List<string> shortcutStones;
        long revision;
        await using (var server = await TestServer.StartAsync(world, devMode: true))
        {
            revision = (await GetJsonAsync(server, "/api/v1/dev/state"))["player"]!["revision"]!.GetValue<long>();
            Check.Equal(200, (await PostJsonAsync(server, "/api/v1/dev/player/refill", Revision(revision))).Status, "refill");
            Check.Equal(409, (await PostJsonAsync(server, "/api/v1/dev/player/refill", Revision(revision))).Status, "a repeated shortcut is refused, never applied twice");

            var placed = JsonNode.Parse((await PostJsonAsync(server, "/api/v1/dev/player/place-many", string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{revision + 1},\"count\":40}}"))).Body)!;
            Check.Equal(30, placed["placed"]!.GetValue<int>(), "only the 30 available turns are spent");
            Check.Equal("NoTurnsAvailable", placed["stoppedBy"]!.GetValue<string>(), "stop reason");
            Check.Equal(0, placed["player"]!["turnWallet"]!["current"]!.GetValue<int>(), "every stone cost a turn");


            var placedRevision = placed["player"]!["revision"]!.GetValue<long>();
            var granted = JsonNode.Parse((await PostJsonAsync(server, "/api/v1/dev/player/grant-turns", string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{placedRevision},\"amount\":100}}"))).Body)!;
            Check.Equal(100, granted["turnWallet"]!["current"]!.GetValue<int>(), "an arbitrary turn grant is applied");
            Check.Equal(30, granted["turnWallet"]!["capacity"]!.GetValue<int>(), "the grant does not change capacity");
            Check.Equal(409, (await PostJsonAsync(server, "/api/v1/dev/player/grant-turns", string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{placedRevision},\"amount\":100}}"))).Status, "a repeated grant is refused");
            var boot = await server.BootstrapAsync();
            shortcutStones = boot["activeSequence"]!["stones"]!.AsArray().Select(s => s!["definitionId"]!.GetValue<string>()).ToList();
            revision = boot["revision"]!.GetValue<long>();
        }

        // Thirty PLACE clicks on an identical sandbox draw exactly the same stones.
        await using (var server = await TestServer.StartAsync(clicked, devMode: true))
        {
            var clickedStones = new List<string>();
            for (int i = 0; i < 30; i++)
            {
                long current = (await server.BootstrapAsync())["revision"]!.GetValue<long>();
                var (status, body, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", Revision(current), clicked.NextKey("click")));
                Check.Equal(200, status, "click: " + body);
                clickedStones.Add(JsonNode.Parse(body)!["placedStone"]!["definitionId"]!.GetValue<string>());
            }

            Check.Equal(string.Join(",", clickedStones), string.Join(",", shortcutStones), "shortcut draws equal clicked draws");
        }

        await using (var server = await TestServer.StartAsync(world, devMode: true))
        {
            var boot = await server.BootstrapAsync();
            Check.Equal(30, boot["activeSequence"]!["stones"]!.AsArray().Count, "a restart with an unchanged dev config keeps the dev player");
            Check.Equal(revision, boot["revision"]!.GetValue<long>(), "nothing was rewritten");
        }

        // A file edit made while the server was stopped applies at the next start, with a fresh player.
        var edited = JsonNode.Parse(File.ReadAllText(world.DevConfigFile))!.AsObject();
        edited["turns"]!["regenerationIntervalSeconds"] = 60;
        File.WriteAllText(world.DevConfigFile, edited.ToJsonString());
        await using (var server = await TestServer.StartAsync(world, devMode: true))
        {
            var boot = await server.BootstrapAsync();
            Check.Equal(60, boot["turnWallet"]!["regenerationIntervalSeconds"]!.GetValue<int>(), "the edited interval applies");
            Check.Equal(0, boot["activeSequence"]!["stones"]!.AsArray().Count, "the dev player restarted");
            long restarted = boot["revision"]!.GetValue<long>();
            Check.True(restarted > revision, "the revision keeps rising across the restart");
            Check.Equal(200, (await PostJsonAsync(server, "/api/v1/dev/player/reset", Revision(restarted))).Status, "manual restart of the dev player");
        }
    }

    private static double Chance(DevConfigAnalysis analysis, string stoneId) => analysis.Stones.Single(s => s.Id == stoneId).Probability;

    private static void Near(double expected, double actual, string what) =>
        Check.True(Math.Abs(expected - actual) < 1e-9, $"{what}: expected <{expected}> but was <{actual}>.");

    private static string Revision(long revision) => string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{revision}}}");

    private static async Task<JsonObject> GetJsonAsync(TestServer server, string path)
    {
        var response = await server.Client.GetAsync(path);
        string body = await response.Content.ReadAsStringAsync();
        Check.Equal(200, (int)response.StatusCode, $"{path}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }

    private static async Task<(int Status, string Body)> PostJsonAsync(TestServer server, string path, string json)
    {
        var (status, body, _) = await server.SendAsync(() => server.PostAsync(path, json, null));
        return (status, body);
    }

    private static async Task<(int Status, string Body)> PutConfigAsync(TestServer server, long revision, JsonObject config)
    {
        string json = new JsonObject { ["expectedRevision"] = revision, ["config"] = config.DeepClone() }.ToJsonString();
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/dev/config") { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        var response = await server.Client.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Spec("DEV-08", "In line mode the dev strip is a collapsed bottom-right dock: the line top bar stays visible, the toggle discloses the dev controls and the pilot opens itself while no player name is set")]
    public static void DevDock()
    {
        string index = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "index.html"));
        int toggle = index.IndexOf("id=\"dev-strip-toggle\"", StringComparison.Ordinal);
        Check.True(toggle > 0, "the dev strip has a toggle button");
        Check.True(index.Contains("aria-controls=\"dev-strip-panel\"", StringComparison.Ordinal), "the toggle controls the dev panel");
        Check.True(index.IndexOf("id=\"dev-strip-panel\"", StringComparison.Ordinal) > toggle, "the dev controls live in the panel after the toggle");
        Check.True(index.IndexOf("id=\"dev-add-turns\"", StringComparison.Ordinal) > index.IndexOf("id=\"dev-strip-panel\"", StringComparison.Ordinal), "Add turns lives inside the panel");

        string css = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "css", "dev-strip.css"));
        int dock = css.IndexOf("body.line-mode .dev-strip:not([hidden]) {", StringComparison.Ordinal);
        Check.True(dock >= 0, "line mode has a dedicated dev dock rule");
        string dockRule = css[dock..css.IndexOf('}', dock)];
        Check.True(dockRule.Contains("position: fixed", StringComparison.Ordinal), "the dock floats over the stage");
        Check.True(dockRule.Contains("bottom: calc(0.65rem + env(safe-area-inset-bottom))", StringComparison.Ordinal), "the dock sits at the bottom");
        Check.True(dockRule.Contains("right: max(0.65rem, env(safe-area-inset-right))", StringComparison.Ordinal), "the dock sits on the right");
        Check.False(dockRule.Contains("top: 0", StringComparison.Ordinal), "the dock no longer covers the top bar");
        Check.True(css.Contains(".dev-strip-toggle { display: none; }", StringComparison.Ordinal), "the toggle is hidden outside line mode");
        Check.True(css.Contains(".dev-strip-panel { display: contents; }", StringComparison.Ordinal), "outside line mode the panel keeps the original bar layout");
        Check.True(css.Contains("body.line-mode .dev-strip-panel { display: none; }", StringComparison.Ordinal), "the panel is collapsed by default in line mode");
        Check.True(css.Contains("body.line-mode .dev-strip.is-open .dev-strip-panel {", StringComparison.Ordinal), "the open state discloses the panel");

        string app = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "app.js"));
        Check.True(app.Contains("devStripToggle: byId('dev-strip-toggle')", StringComparison.Ordinal), "app.js finds the toggle");
        Check.True(app.Contains("devStripToggle?.addEventListener('click'", StringComparison.Ordinal), "the toggle is wired");
        Check.True(app.Contains("function setDevDock(open)", StringComparison.Ordinal) && app.Contains("'aria-expanded'", StringComparison.Ordinal), "the toggle reports its state");
        Check.True(app.Contains("setDevDock(devUsers && !state.devUser)", StringComparison.Ordinal), "the pilot opens itself while no player name is set");
        Check.True(app.Contains("if (!ui.devStrip.hidden && !ui.devStrip.dataset.ready)", StringComparison.Ordinal), "the default dock state is chosen once");
    }

    /// <summary>Hash of every data file except the exclusive server lock.</summary>
    private static string DataSnapshot(string dataDirectory) =>
        string.Join("\n", Directory.EnumerateFiles(dataDirectory, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".server.lock", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => Path.GetRelativePath(dataDirectory, f) + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));
}

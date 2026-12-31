using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;
using DominoRush.Server.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace DominoRush.SpecRunner;

/// <summary>
/// Visual and animation system (docs/VISUAL_ANIMATION_REQUIREMENTS.md). The browser-side presentation
/// is checked statically here and executed for real in the approved browser by VIS-03.
/// </summary>
internal static class PresentationSpecs
{
    private static readonly string[] RequiredStoneTokens =
    [
        "stone-gold", "stone-gem", "stone-lightning", "stone-fire", "stone-freeze",
        "stone-magnet", "stone-wild", "stone-mystery", "stone-chain",
    ];

    private static string JsRoot => Path.Combine(RepoPaths.WebRoot, "js");

    [Spec("I18N-02", "Every data-i18n key in the pages resolves in the English catalogue; the Arabic catalogue carries RTL legal copy")]
    public static void CatalogueCoverage()
    {
        string i18n = File.ReadAllText(Path.Combine(JsRoot, "i18n.js"));
        var enKeys = CatalogueKeys(i18n, "en");
        var arKeys = CatalogueKeys(i18n, "ar");
        Check.True(enKeys.Count >= 40, $"the English catalogue covers the UI (found {enKeys.Count})");
        Check.True(arKeys.Count >= 15, $"the Arabic catalogue carries RTL copy (found {arKeys.Count})");

        foreach (string page in new[] { "index.html", "offline.html" })
        {
            string html = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, page));
            var keys = Regex.Matches(html, "data-i18n=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
            Check.True(keys.Count > 0, $"{page}: strings are tagged for localization");
            Check.Empty(keys.Where(k => !enKeys.Contains(k)).Select(k => $"{page}: {k}"), "tagged keys missing from the English catalogue");
        }

        // Legal copy (the offline flow is the privacy-critical screen) exists in Arabic.
        foreach (string legal in new[] { "offline.title", "offline.note", "offline.retry" })
        {
            Check.True(arKeys.Contains(legal), $"Arabic covers the legal string {legal}");
        }
    }

    /// <summary>Keys of one locale block in the i18n catalogue (`'key':` inside `locale: { ... }`).</summary>
    private static HashSet<string> CatalogueKeys(string source, string locale)
    {
        var match = Regex.Match(source, $@"\b{locale}:\s*\{{");
        if (!match.Success)
        {
            return [];
        }

        int depth = 0, end = match.Index + match.Length;
        for (int i = match.Index + match.Length - 1; i < source.Length; i++)
        {
            if (source[i] == '{')
            {
                depth++;
            }
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    end = i;
                    break;
                }
            }
        }

        return Regex.Matches(source[..end], @"'([a-zA-Z0-9_.-]+)'\s*:").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
    }

    [Spec("VIS-01", "The visual theme has a preset for every stone type and keeps its budgets bounded")]
    public static void ThemeCoversEveryStone()
    {
        var theme = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "visual", "theme.default.json")))!.AsObject();
        var presets = theme["presets"]!.AsObject();
        Check.True(presets.ContainsKey("default"), "a default preset exists for stone types added later");

        var configTokens = ConfigCases.Repo.Versions
            .Select(v => ConfigCases.Repo.Find(v)!)
            .SelectMany(c => c.Stones)
            .Select(s => s.VisualToken)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Check.Empty(configTokens.Where(t => !presets.ContainsKey(t)), "visual tokens of installed configs without a preset");
        Check.Empty(RequiredStoneTokens.Where(t => !presets.ContainsKey(t)), "required stone visuals without a preset");

        foreach (var (token, node) in presets)
        {
            foreach (string list in new[] { "idle", "place", "power", "suspense" })
            {
                if (node![list] is JsonArray effects)
                {
                    foreach (var effect in effects)
                    {
                        Check.True(effect?["component"]?.GetValueKind() == System.Text.Json.JsonValueKind.String, $"{token}.{list}: every effect names a component");
                    }
                }
            }
        }

        var quality = theme["quality"]!.AsObject();
        long previous = -1;
        foreach (string tier in new[] { "low", "medium", "high" })
        {
            var settings = quality[tier]!.AsObject();
            long particles = settings["maxParticles"]!.GetValue<long>();
            Check.True(particles is > 0 and <= 5000, $"{tier}: maxParticles {particles} within (0, 5000]");
            Check.True(particles >= previous, $"{tier}: budgets grow with the tier");
            Check.True(settings["maxDevicePixelRatio"]!.GetValue<double>() <= 3, $"{tier}: device pixel ratio cap");
            previous = particles;
        }

        var timing = theme["timing"]!.AsObject();
        Check.True(timing["suspenseBudgetMs"]!.GetValue<int>() <= 2000, "slow motion can add at most two seconds");
        Check.True(timing["revealMs"]!.GetValue<int>() + timing["finaleMs"]!.GetValue<int>() <= 2500, "camera reveal and finale stay short");
    }

    [Spec("VIS-02", "Presentation, rendering and UI component layers cannot reach the game API, network, storage, clocks or randomness")]
    public static void LayersAreSeparated()
    {
        var everywhere = new (string Pattern, string Reason)[]
        {
            (@"\bfetch\s*\(", "the network"),
            (@"\bXMLHttpRequest\b|\bWebSocket\b|\bEventSource\b|\bsendBeacon\b", "the network"),
            (@"\blocalStorage\b|\bsessionStorage\b|\bindexedDB\b|\bdocument\.cookie\b", "storage"),
            (@"\bMath\.random\b", "unseeded randomness"),
            (@"\bDate\.now\b|\bnew\s+Date\b|\bperformance\.now\b", "the wall clock"),
            (@"\bsetTimeout\b|\bsetInterval\b", "timers"),
        };
        var domFree = new (string Pattern, string Reason)[]
        {
            (@"\bdocument\.|\bwindow\.|\bnavigator\.|\brequestAnimationFrame\b", "the DOM"),
        };

        var violations = new List<string>();
        // UI components (js/ui) own DOM input, so they may use the DOM and timers (hover intent).
        var layers = new[] { ("presentation", true, false), ("render", false, false), ("shared", true, false), ("ui", false, true) };
        foreach (var (layer, noDom, timers) in layers)
        {
            var patterns = everywhere.Where(p => !(timers && p.Reason == "timers"));
            if (noDom)
            {
                patterns = patterns.Concat(domFree);
            }

            foreach (string file in Directory.EnumerateFiles(Path.Combine(JsRoot, layer), "*.js"))
            {
                string relative = Path.GetRelativePath(RepoPaths.Root, file);
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    foreach (var (pattern, reason) in patterns)
                    {
                        if (Regex.IsMatch(lines[i], pattern))
                        {
                            violations.Add($"{relative}:{i + 1} uses {reason}");
                        }
                    }
                }

                foreach (string import in Imports(File.ReadAllText(file)))
                {
                    bool allowed = layer switch
                    {
                        "presentation" => import.StartsWith("./", StringComparison.Ordinal) || import.StartsWith("../shared/", StringComparison.Ordinal),
                        "render" => import.StartsWith("./", StringComparison.Ordinal) || import.StartsWith("../shared/", StringComparison.Ordinal),
                        "ui" => import.StartsWith("./", StringComparison.Ordinal) || import.StartsWith("../shared/", StringComparison.Ordinal)
                            || import.StartsWith("../render/", StringComparison.Ordinal) || import.StartsWith("../presentation/", StringComparison.Ordinal),
                        _ => import.StartsWith("./", StringComparison.Ordinal),
                    };
                    if (!allowed)
                    {
                        violations.Add($"{relative} imports {import}");
                    }
                }
            }
        }

        // The API client is reachable only from the composition root of the game screen.
        foreach (string file in Directory.EnumerateFiles(JsRoot, "*.js", SearchOption.AllDirectories))
        {
            if (Imports(File.ReadAllText(file)).Any(i => i.EndsWith("/api.js", StringComparison.Ordinal))
                && !string.Equals(Path.GetFileName(file), "app.js", StringComparison.Ordinal))
            {
                violations.Add($"{Path.GetRelativePath(RepoPaths.Root, file)} imports the API client");
            }
        }

        Check.Empty(violations, "layer violations");
        Check.True(Directory.EnumerateFiles(Path.Combine(JsRoot, "presentation"), "*.js").Count() >= 8, "presentation modules were scanned");
        Check.True(Directory.EnumerateFiles(Path.Combine(JsRoot, "ui"), "*.js").Any(), "UI component modules were scanned");
    }

    [Spec("VIS-03", "Browser presentation specs pass in Microsoft Edge, headless and offline")]
    public static async Task BrowserSpecs()
    {
        string edge = EdgeRunner.Locate()
            ?? throw new SpecFailedException("Microsoft Edge was not found, so the browser presentation specs did not run. Set DOMINORUSH_EDGE to msedge.exe.");
        string installed = FileVersionInfo.GetVersionInfo(edge).ProductVersion ?? "unknown";
        Measurements.Record("VIS-03", $"Microsoft Edge {installed} (headless, offline)");

        string fixtures = await PresentationFixtures.BuildAsync();
        await using var host = await BrowserSpecHost.StartAsync(fixtures);
        var watch = Stopwatch.StartNew();
        string json = await EdgeRunner.RunAsync(edge, host.Url + "/specs/presentation-specs.html", host.Report, TimeSpan.FromSeconds(150));
        var report = JsonNode.Parse(json)!.AsObject();
        var results = report["results"]!.AsArray().Select(r => r!.AsObject()).ToList();
        var failures = results
            .Where(r => !r["passed"]!.GetValue<bool>())
            .Select(r => $"{r["id"]} {r["title"]}: {r["message"]}")
            .ToList();
        Check.Empty(failures, "browser presentation spec failures");
        Check.True(results.Count >= 15, $"expected the full browser suite but only {results.Count} specs reported");
        Measurements.Record("VIS-03", string.Create(CultureInfo.InvariantCulture, $"{results.Count} browser specs passed in Edge {installed} headless, offline ({watch.ElapsedMilliseconds} ms): {string.Join(", ", results.Select(r => r["id"]!.GetValue<string>()))}"));
    }

    [Spec("VIS-04", "Watching, skipping and replaying a TOPPLE never change persisted state")]
    public static async Task PresentationIsReadOnly()
    {
        using var world = TestWorld.Create(c => ConfigEdit.Stone(c, "Mystery")["weight"] = 40, start: false);
        await using var server = await TestServer.StartAsync(world);
        for (int i = 0; i < 12; i++)
        {
            long revision = (await server.BootstrapAsync())["revision"]!.GetValue<long>();
            var (status, body, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", $"{{\"expectedRevision\":{revision}}}", $"vis04-place-{i:D2}"));
            Check.Equal(200, status, "place " + body);
        }

        var before = await server.BootstrapAsync();
        string topple = new JsonObject
        {
            ["expectedRevision"] = before["revision"]!.GetValue<long>(),
            ["sequenceId"] = before["activeSequence"]!["sequenceId"]!.GetValue<string>(),
            ["animationMode"] = AnimationModes.Skip,
        }.ToJsonString();
        var (toppleStatus, toppleBody, _) = await server.SendAsync(() => server.PostAsync("/api/v1/topple", topple, "vis04-topple"));
        Check.Equal(200, toppleStatus, "topple " + toppleBody);
        string toppleRunId = JsonNode.Parse(toppleBody)!["runId"]!.GetValue<string>();
        string statePath = Directory.GetFiles(Path.Combine(world.DataDirectory, "players"), "state.json", SearchOption.AllDirectories).Single();
        byte[] committed = File.ReadAllBytes(statePath);

        // Everything the presentation layer can cause after the commit: refreshes, replays, theme loads.
        for (int i = 0; i < 3; i++)
        {
            await server.BootstrapAsync();
            var replay = await server.Client.GetAsync($"/api/v1/topples/{toppleRunId}");
            Check.Equal(200, (int)replay.StatusCode, "replay");
            Check.Equal(toppleBody, await replay.Content.ReadAsStringAsync(), "the replay is the committed run");
            Check.Equal(200, (int)(await server.Client.GetAsync("/visual/theme.default.json")).StatusCode, "theme");
        }

        Check.True(committed.AsSpan().SequenceEqual(File.ReadAllBytes(statePath)), "persisted state is byte-identical after watching and replaying");
        var retry = await server.SendAsync(() => server.PostAsync("/api/v1/topple", topple, "vis04-topple"));
        Check.Equal(toppleBody, retry.Body, "a re-sent intent returns the stored run");
        Check.True(committed.AsSpan().SequenceEqual(File.ReadAllBytes(statePath)), "the re-sent intent granted nothing");
    }

    private static IEnumerable<string> Imports(string source) =>
        Regex.Matches(source, @"(?:\bfrom\s+|\bimport\s*\(\s*|\bimport\s+)['""]([^'""]+)['""]")
            .Select(m => m.Groups[1].Value);
}

/// <summary>TOPPLE responses produced by the real server code, consumed by the browser specs.</summary>
internal static class PresentationFixtures
{
    public static async Task<string> BuildAsync()
    {
        var runs = new JsonArray();
        foreach (var (name, count) in new[] { ("single", 1), ("mixed", 18) })
        {
            using var world = TestWorld.Create(c => ConfigEdit.Stone(c, "Mystery")["weight"] = 40);
            await world.PlaceManyAsync(count);
            var before = world.State().Wallet;
            var response = Check.Ok(await world.ToppleAsync($"vis-{name}"), name);
            if (name == "mixed")
            {
                Check.True(response.MysteryReveals.Count > 0, "the mixed fixture contains Mystery reveals");
            }

            runs.Add(Entry(name, before, response));
        }

        // 500 stones committed by the domain directly: 500 file-backed PLACE calls would add nothing here.
        // v1 has no combos, so every stone presents exactly one grant.
        runs.Add(DomainRun("long", ConfigCases.Repo.Find("v1")!, SpecData.Mixed(500)).Entry);

        // v2 combos of every family, some completed by a Wild.
        var (combo, comboRun) = DomainRun("combo", ConfigCases.Repo.Find("v2")!, ComboStones);
        Check.Equal("Collection,Interaction,Streak", string.Join(",", comboRun.Combos.Select(c => c.Family).Distinct().Order(StringComparer.Ordinal)), "combo fixture families");
        Check.True(comboRun.WildAssignments.Any(w => w.StoneId is not null), "a Wild completes a combo in the combo fixture");
        runs.Add(combo);

        // v3 reactions: Fire, Lightning and two Chains, the second replaying the first, so firings reach depth 3.
        var (reaction, reactionRun) = DomainRun("reaction", ConfigCases.Repo.Find("v3")!, ReactionStones);
        Check.Equal("ChainReplay,FireBurst,LightningStrike", string.Join(",", reactionRun.Reactions.Select(r => r.AbilityId).Distinct().Order(StringComparer.Ordinal)), "reaction fixture abilities");
        Check.Equal(3, reactionRun.Reactions.Max(r => r.Depth), "deepest firing of the reaction fixture");
        Check.False(reactionRun.SafetyLimitReached, "the reaction fixture stays under the caps");
        runs.Add(reaction);

        // Eight stones fall 450 ms apart, so Fire and Lightning reach the stones to their right before those fall.
        var (shortReaction, shortRun) = DomainRun("reaction_short", ConfigCases.Repo.Find("v3")!, ShortReactionStones);
        var fallAt = shortRun.Timeline.Events.Where(e => e.Kind == TimelineEventKinds.StoneFall).ToDictionary(e => e.Position!.Value, e => e.AtMs);
        var reactionGrants = shortRun.Ledger.Where(e => e.SourceType == LedgerSourceTypes.Reaction).Select(e => e.EntryId).ToHashSet(StringComparer.Ordinal);
        Check.True(
            shortRun.Timeline.Events.Any(e => e.EntryId is { } id && reactionGrants.Contains(id) && e.AtMs < fallAt[e.Position!.Value]),
            "a reaction reaches a stone that is still standing in the short reaction fixture");
        runs.Add(shortReaction);
        runs.Add(ProgressionFixture());
        return new JsonObject { ["runs"] = runs }.ToJsonString();
    }

    /// <summary>Fire burns the Wild to its right, Lightning strikes the Gold and Gem to its right, Chain replays three stones.</summary>
    public static readonly string[] ShortReactionStones = ["Gold", "Fire", "Wild", "Lightning", "Gold", "Gem", "Gold", "Chain"];

    /// <summary>Fire and Lightning next to Gold and Gems; Chain #11 replays Fire #9 and Chain #12 replays both.</summary>
    public static readonly string[] ReactionStones =
    [
        "Gold", "Fire", "Gem", "Gold", "Lightning", "Gold", "Chain", "Gold", "Fire", "Gem",
        "Chain", "Chain", "Mystery", "Gold", "Gold", "Wild", "Gold", "Gem", "Gold", "Lightning",
        "Gold", "Mystery", "Gold", "Gem", "Gold",
    ];

    /// <summary>Gold streak through a Wild, a gem sandwich, Mystery pairs and enough Gold and Gems for Collections.</summary>
    public static readonly string[] ComboStones =
    [
        "Gold", "Gold", "Wild", "Gold", "Gold", "Gem", "Gold", "Mystery", "Mystery", "Gem",
        "Wild", "Gem", "Gold", "Gold", "Gold", "Mystery", "Wild", "Mystery", "Gold", "Gem",
        "Gold", "Gold", "Gem", "Gem", "Gold",
    ];

    private static (JsonObject Entry, ToppleResponse Response) DomainRun(string name, GameConfig config, IEnumerable<string> stones)
    {
        var snapshot = SpecData.Snapshot(config, stones, $"seq_vis_{name}");
        var state = PlayerFactory.Create(SpecData.PlayerId, $"seq_vis_{name}", config, TestWorld.Epoch) with { ActiveSequence = snapshot.Sequence };
        var outcome = ToppleResolver.Resolve(new ToppleSnapshot(state.PlayerId, state.Revision, state.ActiveSequence), config, $"run_vis_{name}", new HmacRandomStreamFactory(TestWorld.DefaultKey));
        var commit = ToppleCommit.Apply(state, outcome, $"seq_vis_{name}_next", TestWorld.Epoch, AnimationModes.Normal);
        Check.Empty(StateInvariants.Check(commit.Run), $"{name} fixture invariants");
        var response = ViewMapper.ToToppleResponse(commit.Run);
        return (Entry(name, state.Wallet, response), response);
    }

    private static JsonObject Entry(string name, IReadOnlyList<RewardAmount> walletBefore, ToppleResponse response) => new()
    {
        ["name"] = name,
        ["walletBefore"] = JsonNode.Parse(SpecJson.Serialize(walletBefore)),
        ["run"] = JsonNode.Parse(SpecJson.Serialize(response)),
    };

    /// <summary>Stones of the v4 progression fixture: a Magnet pull, a Legacy drop, two Freeze stones, a Mystery and a Gem sandwich.</summary>
    public static readonly string[] ProgressionStones =
    [
        "Gold", "Magnet", "Gem", "Gold", "Legacy", "Freeze", "Gold", "Mystery", "Gold", "Gem", "Gold", "Freeze",
    ];

    /// <summary>
    /// v4 progression: the Freeze bank paid and refilled, a Golden Legacy bonus, a Legacy drop, a claimed Perfect target
    /// and the multiplier, each one bonus stage, then the Charge award.
    /// </summary>
    private static JsonObject ProgressionFixture()
    {
        var config = ConfigCases.Repo.Find("v4")!;
        var target = new PerfectTarget("perfect-0000", 0, "gold-rush", "Gold rush", PerfectTargetKinds.CountAtLeast, "Gold", 3, 5, [new RewardAmount("Coins", 30)], 10);
        var progress = ProgressSnapshot.Start(config) with
        {
            Level = 4,
            MultiplierBonusBasisPoints = 1000,
            FrozenBank = [new RewardAmount("Coins", 30)],
            PerfectTarget = target,
            PerfectGeneration = 1,
            Inventory = [new LegacyItemStack("GoldenLegacy", 1)],
            LegacyLoadout = ["GoldenLegacy"],
        };
        var snapshot = ProgressionSpecs.Snapshot(config, ProgressionStones, progress, [new LegacySlot("GoldenLegacy", 1, "Golden Legacy")], "seq_vis_progression");
        var outcome = ToppleResolver.Resolve(snapshot, config, "run_vis_progression", new HmacRandomStreamFactory(TestWorld.DefaultKey));
        var commit = ProgressionSpecs.Commit(config, snapshot, outcome);
        Check.Empty(StateInvariants.Check(commit.Run), "progression fixture invariants");
        var p = commit.Run.Progress!;
        Check.True(p.Perfect is { Claimed: true } && p.LegacyDrops.Count == 1 && p.Frozen.Paid.Count > 0 && p.Charge.Total > 0, "the progression fixture claims its target, drops an item, pays the bank and earns Charge");
        Check.Equal("Frozen,Legacy,Perfect,Multiplier", string.Join(",", commit.Run.RewardLedger.Where(e => LedgerSourceTypes.IsProgression(e.SourceType)).Select(e => e.SourceType).Distinct()), "every progression stage");
        Check.True(commit.Run.Reactions.Any(r => r.AbilityId == KnownAbilities.MagnetPull) && commit.Run.ComboAchievements.Count > 0, "a Magnet pull and a combo");
        var walletBefore = PlayerFactory.Create(SpecData.PlayerId, "seq_vis_progression", config, TestWorld.Epoch).Wallet;
        return Entry("progression", walletBefore, ViewMapper.ToToppleResponse(commit.Run));
    }
}

/// <summary>Serves wwwroot with the production security headers, the browser specs and their fixtures.</summary>
internal sealed class BrowserSpecHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly TaskCompletionSource<string> _results = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private BrowserSpecHost(WebApplication app)
    {
        _app = app;
    }

    public string Url { get; private set; } = string.Empty;

    /// <summary>Completes with the JSON report the spec page posts.</summary>
    public Task<string> Report => _results.Task;

    public static async Task<BrowserSpecHost> StartAsync(string fixturesJson)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = RepoPaths.WebRoot,
            EnvironmentName = "Production",
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Listen(IPAddress.Loopback, 0);
        });

        var app = builder.Build();
        var host = new BrowserSpecHost(app);
        app.Use(SecurityHeaders.ApplyAsync);
        app.UseStaticFiles();
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(Path.Combine(RepoPaths.Root, "tests", "web")),
            RequestPath = "/specs",
        });
        app.MapGet("/specs/fixtures.json", () => Results.Text(fixturesJson, "application/json"));
        app.MapPost("/specs/results", async (HttpContext http) =>
        {
            using var reader = new StreamReader(http.Request.Body);
            host._results.TrySetResult(await reader.ReadToEndAsync(http.RequestAborted));
            return Results.NoContent();
        });
        await app.StartAsync();
        host.Url = app.Urls.First();
        return host;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}

/// <summary>
/// Runs a page in the APPROVED Microsoft Edge, headless, with a throwaway profile. Every request that
/// is not loopback goes to a black-hole proxy, so enterprise policies that try to download remote
/// lists at start-up fail fast and nothing leaves the machine.
/// </summary>
internal static class EdgeRunner
{
    public static string? Locate()
    {
        string? overridePath = Environment.GetEnvironmentVariable("DOMINORUSH_EDGE");
        if (!string.IsNullOrEmpty(overridePath))
        {
            return File.Exists(overridePath) ? overridePath : null;
        }

        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            string candidate = Path.Combine(Environment.GetFolderPath(folder), "Microsoft", "Edge", "Application", "msedge.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static string? ApprovedVersion()
    {
        foreach (string line in File.ReadAllLines(Path.Combine(RepoPaths.Root, "LICENSE_AND_APPROVALS.md")))
        {
            var match = Regex.Match(line, @"^\|\s*Browser runtime on target machines[^|]*\|\s*([0-9][0-9.]*)\s*\|.*\|\s*APPROVED\s*\|\s*$");
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
        }

        return null;
    }

    public static async Task<string> RunAsync(string edge, string url, Task<string> results, TimeSpan timeout)
    {
        string profile = Path.Combine(Path.GetTempPath(), "DominoRushEdge", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        var start = new ProcessStartInfo(edge)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var arguments = new List<string>();
        if (Environment.GetEnvironmentVariable("DOMINORUSH_EDGE_NO_SANDBOX") == "1")
        {
            arguments.Add("--no-sandbox");
        }

        arguments.AddRange(new[]
        {
            "--headless=new", "--disable-gpu", "--mute-audio", "--no-first-run", "--no-default-browser-check",
            "--disable-extensions", "--disable-sync", "--disable-background-networking", "--disable-component-update",
            "--disable-default-apps", "--no-pings", "--proxy-server=127.0.0.1:9", "--proxy-bypass-list=127.0.0.1;localhost;[::1]",
            $"--user-data-dir={profile}", url,
        });
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new SpecFailedException("Edge could not be started.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var finished = await Task.WhenAny(results, Task.Delay(timeout));
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            // The process tree is already gone or is being torn down.
        }

        DeleteProfile(profile);
        if (finished != results)
        {
            string log = stderr.IsCompleted ? stderr.Result : string.Empty;
            throw new SpecFailedException($"The browser specs did not report within {timeout.TotalSeconds:F0} s. Edge stderr: {Tail(log)}");
        }

        _ = stdout;
        return await results;
    }

    private static void DeleteProfile(string profile)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (Directory.Exists(profile))
                {
                    Directory.Delete(profile, recursive: true);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }

    private static string Tail(string text) => text.Length <= 800 ? text : text[^800..];
}

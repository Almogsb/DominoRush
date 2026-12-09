using System.Globalization;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

internal static class MysterySpecs
{
    private const int Runs = 200;
    private const int StonesPerRun = 500;

    private static readonly Lazy<List<ToppleOutcome>> Simulation = new(() =>
    {
        var config = ConfigCases.Shipped;
        var snapshot = SpecData.Snapshot(config, Enumerable.Repeat("Mystery", StonesPerRun));
        var factory = new HmacRandomStreamFactory(TestWorld.DefaultKey);
        return Enumerable.Range(0, Runs)
            .Select(i => ToppleResolver.Resolve(snapshot, config, string.Create(CultureInfo.InvariantCulture, $"run_sim{i:D4}"), factory))
            .ToList();
    });

    [Spec("MYS-01", "100,000 simulated Mystery resolutions are all strictly positive")]
    public static void AllPositive()
    {
        var resolutions = Simulation.Value.SelectMany(o => o.MysteryResolutions).ToList();
        Check.Equal(Runs * StonesPerRun, resolutions.Count, "resolutions simulated");
        Check.Empty(resolutions.Where(r => r.Amount <= 0).Select(r => r.ToString()), "non-positive resolutions");
        Check.Empty(Simulation.Value.SelectMany(o => o.RewardLedger).Where(e => e.Amount <= 0).Select(e => e.EntryId), "non-positive ledger entries");
        Measurements.Record("MYS-01", string.Create(CultureInfo.InvariantCulture, $"{resolutions.Count:N0} resolutions; amounts {resolutions.Min(r => r.Amount)}..{resolutions.Max(r => r.Amount)}"));
    }

    [Spec("MYS-02", "No debit, delete or decrease kind exists in the ledger or the timeline")]
    public static void NoNegativeKinds()
    {
        string[] forbidden = ["debit", "delete", "decrease", "remove", "loss", "lose", "subtract", "take"];
        var outcomes = Simulation.Value;
        var sources = outcomes.SelectMany(o => o.RewardLedger).Select(e => e.SourceType).Distinct().ToList();
        Check.True(sources.All(s => s is LedgerSourceTypes.Stone or LedgerSourceTypes.Mystery or LedgerSourceTypes.Combo or LedgerSourceTypes.Reaction || LedgerSourceTypes.IsStage(s)), "ledger sources: " + string.Join(", ", sources));
        var kinds = outcomes.SelectMany(o => o.AnimationTimeline.Events).Select(e => e.Kind).Distinct().ToList();
        Check.True(kinds.All(k => TimelineEventKinds.All.Contains(k)), "timeline kinds within the allowlist: " + string.Join(", ", kinds));
        Check.Empty(kinds.Concat(sources).Concat(TimelineEventKinds.All).Where(k => forbidden.Any(f => k.Contains(f, StringComparison.OrdinalIgnoreCase))), "negative kinds");
        Check.Empty(outcomes.SelectMany(o => o.AnimationTimeline.Events).Where(e => e.Amount is <= 0).Select(e => e.Kind), "non-positive timeline amounts");
    }

    [Spec("MYS-03", "Every Mystery result comes from the configured allowlist and range")]
    public static void FromAllowlist()
    {
        var config = ConfigCases.Shipped;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var violations = new List<string>();
        foreach (var resolution in Simulation.Value.SelectMany(o => o.MysteryResolutions))
        {
            var outcome = config.FindPool(resolution.PoolId)?.Outcomes.SingleOrDefault(o => o.Id == resolution.OutcomeId);
            if (outcome is null || outcome.RewardType != resolution.RewardType || resolution.Amount < outcome.MinimumValue || resolution.Amount > outcome.MaximumValue)
            {
                violations.Add(resolution.ToString());
            }

            seen.Add(resolution.OutcomeId);
        }

        Check.Empty(violations, "results outside the allowlist");
        Check.Equal(config.MysteryPools.Single().Outcomes.Count, seen.Count, "every configured outcome occurs");
    }

    [Spec("MYS-04", "Resolved totals are never below the guaranteed preview")]
    public static void GuaranteedNeverReduced()
    {
        var config = ConfigCases.Shipped;
        var factory = new HmacRandomStreamFactory(TestWorld.DefaultKey);
        for (int round = 0; round < 300; round++)
        {
            // Real PLACE draws, so the attributes are exactly what PLACE stores.
            var state = PlayerFactory.Create(SpecData.PlayerId, string.Create(CultureInfo.InvariantCulture, $"seq_r{round:D3}"), config, TestWorld.Epoch);
            state = state with { TurnWallet = state.TurnWallet with { Current = 100, Capacity = 100 } };
            for (int i = 0; i < 1 + (round % 60); i++)
            {
                state = Check.Ok(PlaceRules.Place(state, config, TestWorld.Epoch, string.Create(CultureInfo.InvariantCulture, $"cmd-{i:D4}"), factory), "place").State;
            }

            var preview = SequencePreviewRules.Build(state.ActiveSequence, config);
            var outcome = ToppleResolver.Resolve(new ToppleSnapshot(state.PlayerId, state.Revision, state.ActiveSequence), config, string.Create(CultureInfo.InvariantCulture, $"run_g{round:D3}"), factory);
            foreach (var guaranteed in preview.Guaranteed)
            {
                Check.True(WalletMath.AmountOf(outcome.Totals, guaranteed.RewardType) >= guaranteed.Amount, $"round {round}: {guaranteed.RewardType} below the guaranteed {guaranteed.Amount}");
            }

            var guaranteedEntries = WalletMath.Sum(outcome.RewardLedger.Where(e => e.IsGuaranteed).Select(e => new RewardAmount(e.RewardType, e.Amount)));
            Check.True(guaranteedEntries.SequenceEqual(preview.Guaranteed), $"round {round}: guaranteed ledger entries equal the preview");
        }
    }

    [Spec("MYS-06", "The hidden Mystery token never reaches the client")]
    public static async Task HiddenTokenNeverSent()
    {
        using var world = TestWorld.Create(c => ConfigEdit.Stone(c, "Mystery")["weight"] = 500, start: false);
        await using var server = await TestServer.StartAsync(world);
        var bodies = new List<string>();
        for (int i = 0; i < 10; i++)
        {
            var boot = await server.BootstrapAsync();
            bodies.Add(boot.ToJsonString());
            long revision = boot["revision"]!.GetValue<long>();
            var (status, body, _) = await server.SendAsync(() => server.PostAsync("/api/v1/place", $"{{\"expectedRevision\":{revision}}}", $"mys06-place-{i:D2}"));
            Check.Equal(200, status, "place " + body);
            bodies.Add(body);
        }

        var tokens = ReadHiddenTokens(world);
        Check.True(tokens.Count > 0, "Mystery stones were placed");
        var before = await server.BootstrapAsync();
        string toppleBody = new JsonObject
        {
            ["expectedRevision"] = before["revision"]!.GetValue<long>(),
            ["sequenceId"] = before["activeSequence"]!["sequenceId"]!.GetValue<string>(),
            ["animationMode"] = "Normal",
        }.ToJsonString();
        var (toppleStatus, topple, _) = await server.SendAsync(() => server.PostAsync("/api/v1/topple", toppleBody, "mys06-topple"));
        Check.Equal(200, toppleStatus, "topple " + topple);
        bodies.Add(topple);
        string runId = JsonNode.Parse(topple)!["runId"]!.GetValue<string>();
        bodies.Add(await server.Client.GetStringAsync($"/api/v1/topples/{runId}"));
        bodies.Add((await server.BootstrapAsync()).ToJsonString());

        foreach (string body in bodies)
        {
            Check.False(body.Contains("hiddenResolutionToken", StringComparison.OrdinalIgnoreCase), "the token field is exposed");
            Check.False(tokens.Any(t => body.Contains(t, StringComparison.Ordinal)), "a token value is exposed");
        }

        Measurements.Record("MYS-06", $"{tokens.Count} hidden tokens checked against {bodies.Count} API responses");
    }

    private static List<string> ReadHiddenTokens(TestWorld world)
    {
        var tokens = new List<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(world.DataDirectory, "players"), "state.json", SearchOption.AllDirectories))
        {
            var document = JsonNode.Parse(File.ReadAllText(file))!;
            foreach (var stone in document["state"]!["activeSequence"]!["stones"]!.AsArray())
            {
                if (stone!["hiddenResolutionToken"] is JsonValue value && value.TryGetValue(out string? token))
                {
                    tokens.Add(token);
                }
            }
        }

        return tokens;
    }
}

internal static class DeterminismSpecs
{
    [Spec("DET-01", "Same snapshot, config version and random context give the same replay")]
    public static async Task SameInputsSameReplay()
    {
        var results = new List<string>();
        for (int i = 0; i < 2; i++)
        {
            using var world = TestWorld.Create(c => ConfigEdit.Stone(c, "Mystery")["weight"] = 40);
            await world.PlaceManyAsync(20);
            string stones = SpecJson.Serialize(world.State().ActiveSequence.Stones.Select(ViewMapper.ToView).ToList());
            var topple = Check.Ok(await world.ToppleAsync("det-key-01"), "topple");
            results.Add(stones + "|" + SpecJson.Serialize(topple));
        }

        Check.Equal(results[0], results[1], "two independent worlds with the same inputs");

        var config = ConfigCases.Shipped;
        var snapshot = SpecData.Snapshot(config, SpecData.Mixed(64));
        var a = ToppleResolver.Resolve(snapshot, config, "run_det", new HmacRandomStreamFactory(TestWorld.DefaultKey));
        var b = ToppleResolver.Resolve(snapshot, config, "run_det", new HmacRandomStreamFactory(TestWorld.DefaultKey));
        Check.Equal(a.OutcomeHash, b.OutcomeHash, "domain outcome hash");
        Check.Equal(SpecJson.Serialize(a), SpecJson.Serialize(b), "domain outcome");
        var other = ToppleResolver.Resolve(snapshot, config, "run_other", new HmacRandomStreamFactory(TestWorld.DefaultKey));
        Check.NotEqual(SpecJson.Serialize(a.MysteryResolutions), SpecJson.Serialize(other.MysteryResolutions), "another random context resolves differently");
    }

    [Spec("DET-02", "Random streams depend only on key, purpose and context")]
    public static void StreamDeterminism()
    {
        static ulong[] Take(IRandomStreamFactory factory, string purpose, string context)
        {
            var stream = factory.Create(purpose, context);
            return Enumerable.Range(0, 64).Select(_ => stream.NextUInt64()).ToArray();
        }

        var factory = new HmacRandomStreamFactory(TestWorld.DefaultKey);
        var otherKey = TestWorld.DefaultKey.Select(b => (byte)(b ^ 0xFF)).ToArray();
        var baseline = Take(factory, "place", "ctx-1");
        Check.True(baseline.SequenceEqual(Take(new HmacRandomStreamFactory(TestWorld.DefaultKey), "place", "ctx-1")), "same key, purpose and context");
        Check.False(baseline.SequenceEqual(Take(factory, "place", "ctx-2")), "different context");
        Check.False(baseline.SequenceEqual(Take(factory, "topple", "ctx-1")), "different purpose");
        Check.False(baseline.SequenceEqual(Take(new HmacRandomStreamFactory(otherKey), "place", "ctx-1")), "different key");

        var stream = factory.Create("range", "ctx");
        for (int i = 0; i < 10_000; i++)
        {
            Check.True(stream.NextInt64Inclusive(15, 40) is >= 15 and <= 40, "inclusive range");
            Check.True(stream.NextInt64(7) is >= 0 and < 7, "exclusive range");
        }

        Check.Throws<ArgumentOutOfRangeException>(() => stream.NextInt64(0), "empty range");
        Check.Throws<ArgumentException>(() => new HmacRandomStreamFactory(new byte[16]), "short key");
    }

    [Spec("DET-03", "Skip and every other mode draw exactly the same randomness")]
    public static async Task ModesDrawSameRandomness()
    {
        var draws = new List<(int Streams, long Bytes)>();
        foreach (string mode in AnimationModes.All)
        {
            using var world = TestWorld.Create(c => ConfigEdit.Stone(c, "Mystery")["weight"] = 40);
            await world.PlaceManyAsync(15);
            var counting = new CountingRandomFactory(new HmacRandomStreamFactory(world.Key));
            var topple = new ToppleSequence(world.Host.Context with { Random = counting });
            var state = world.State();
            Check.Ok(await topple.ExecuteAsync(world.PlayerId, new ToppleCommand("det3-key", state.Revision, state.ActiveSequence.SequenceId, mode), CancellationToken.None), mode);
            draws.Add((counting.StreamsCreated, counting.BytesDrawn));
        }

        Check.Equal(1, draws.Distinct().Count(), "draws per mode: " + string.Join(", ", draws));
        Measurements.Record("DET-03", $"{draws[0].Streams} streams and {draws[0].Bytes} bytes drawn in Normal, Fast and Skip");
    }
}

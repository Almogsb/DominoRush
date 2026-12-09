using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Phase 2: combos, Wild stones, the guaranteed/possible preview and versioned config snapshots.</summary>
internal static class ComboSpecs
{
    private static readonly Lazy<ComboMatrix> Matrix = new(ComboMatrix.Load);

    [Spec("CMB-01", "Combo matrix: families, tiers, anchors, Wild choices and value weights give the hand-computed results, also at TOPPLE")]
    public static void ScenarioMatrix()
    {
        var factory = new HmacRandomStreamFactory(TestWorld.DefaultKey);
        int cases = 0;
        foreach (var suite in Matrix.Value.Suites)
        {
            foreach (var scenario in suite.Cases)
            {
                string what = $"{suite.Name}/{scenario.Name}";
                var snapshot = SpecData.Snapshot(suite.Config, scenario.Stones, "seq_matrix");
                var evaluation = ComboRules.Evaluate(snapshot.Sequence.Stones, suite.Config);
                Check.Equal(string.Join(", ", scenario.Combos), Keys(evaluation.Achievements), $"{what}: combos");
                Check.Equal(string.Join(", ", scenario.Wilds.Select(w => w ?? "nothing")), string.Join(", ", evaluation.Wilds.Select(w => w.StoneId ?? "nothing")), $"{what}: Wild choices");
                Check.Equal(Amounts(scenario.Totals), Amounts(evaluation.Achievements.SelectMany(a => a.Rewards)), $"{what}: combo rewards");

                // TOPPLE grants exactly these combos, once, as guaranteed entries on their anchor stones.
                var outcome = ToppleResolver.Resolve(snapshot, suite.Config, "run_matrix", factory);
                var grants = outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Combo).ToList();
                Check.Equal(Keys(evaluation.Achievements), Keys(outcome.ComboAchievements), $"{what}: TOPPLE combos");
                Check.Equal(Amounts(scenario.Totals), Amounts(grants.Select(e => new RewardAmount(e.RewardType, e.Amount))), $"{what}: TOPPLE combo grants");
                Check.True(grants.All(e => e.IsGuaranteed && e.Amount > 0), $"{what}: combo grants are positive and guaranteed");
                Check.Empty(
                    grants.Where(e => !outcome.ComboAchievements.Any(a => a.AnchorStoneId == e.SourceId && ComboRules.RuleId(a) == e.RuleId)).Select(e => e.EntryId),
                    $"{what}: grants without their combo");
                cases++;
            }
        }

        Check.True(cases >= 14, $"the matrix holds {cases} cases");
        Measurements.Record("CMB-01", $"{cases} hand-computed cases in {Matrix.Value.Suites.Count} suites (tests/scenarios/phase2-combo-matrix.json)");
    }

    [Spec("CMB-02", "TOPPLE grants each combo once as guaranteed Combo entries on its anchor, shows it in the timeline, seals it in the outcome hash and replays it unchanged")]
    public static async Task ToppleGrantsCombosOnce()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV2);
        await world.PlaceManyAsync(30);
        var before = world.State();
        var run = Check.Ok(await world.ToppleAsync("topple-combos"), "topple");
        Check.Equal("v2", run.ConfigVersion, "run config version");
        Check.True(run.Combos.Count >= 3, $"30 v2 stones achieve several combos ({run.Combos.Count})");
        foreach (var combo in run.Combos)
        {
            var grants = run.Ledger
                .Where(e => e.SourceType == LedgerSourceTypes.Combo && e.SourceId == combo.AnchorStoneId && e.RuleId == ComboRules.RuleId(combo))
                .ToList();
            Check.Equal(Amounts(combo.Rewards), Amounts(grants.Select(g => new RewardAmount(g.RewardType, g.Amount))), $"{combo.AchievementId}: granted exactly its rewards");
            Check.True(grants.All(g => g.IsGuaranteed), $"{combo.AchievementId}: guaranteed");
            var bonus = run.Timeline.Events.Where(e => e.Kind == TimelineEventKinds.ComboBonus && e.OutcomeId == combo.AchievementId).ToList();
            Check.Equal(1, bonus.Count, $"{combo.AchievementId}: one ComboBonus event");
            Check.Equal(combo.AnchorPosition, bonus[0].Position, $"{combo.AchievementId}: shown at its anchor stone");
            Check.True(grants.All(g => run.Timeline.Events.Single(e => e.EntryId == g.EntryId).AtMs == bonus[0].AtMs), $"{combo.AchievementId}: its rewards arrive with its banner");
        }

        Check.Equal(run.Combos.Sum(c => c.Rewards.Count), run.Ledger.Count(e => e.SourceType == LedgerSourceTypes.Combo), "every combo entry belongs to a combo");
        Check.Equal(Amounts(run.Combos.SelectMany(c => c.Rewards)), Amounts(run.LedgerSummary.ComboTotals), "combo totals");
        Check.Equal(Amounts(run.LedgerSummary.BaseTotals.Concat(run.LedgerSummary.ComboTotals)), Amounts(run.LedgerSummary.GuaranteedTotals), "guaranteed = base + combos");
        ToppleSpecs.CheckWalletDelta(before.Wallet, world.State().Wallet, run.LedgerSummary.Totals, "combos granted once");

        var stored = (await world.Host.Repository.LoadRunAsync(world.PlayerId, run.RunId, CancellationToken.None))!;
        Check.Empty(StateInvariants.Check(stored), "run invariants");
        Check.Equal(run.OutcomeHash, OutcomeHasher.Compute(stored), "the outcome hash recomputes");
        Check.NotEqual(run.OutcomeHash, OutcomeHasher.Compute(stored with { ComboAchievements = [.. stored.ComboAchievements.Skip(1)] }), "the hash seals the combos");
        Check.NotEqual(run.OutcomeHash, OutcomeHasher.Compute(stored with { ConfigFingerprint = new string('0', 64) }), "the hash seals the config snapshot");
        if (stored.WildAssignments.Any(w => w.StoneId is not null))
        {
            Check.NotEqual(run.OutcomeHash, OutcomeHasher.Compute(stored with { WildAssignments = [.. stored.WildAssignments.Select(w => w with { StoneId = null })] }), "the hash seals the Wild choices");
        }

        string bytes = SpecJson.Serialize(run);
        world.Restart();
        var replay = Check.Ok(await world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, run.RunId, CancellationToken.None), "replay after a restart");
        Check.Equal(bytes, SpecJson.Serialize(replay), "the replay is byte-identical");
    }

    [Spec("WILD-01", "Wild stones take the best assignment, ties going to the earliest Wild and the choice order: exhaustive check on random sequences")]
    public static void WildAssignmentsAreOptimal()
    {
        var random = new Random(20260207);
        long assignments = 0;
        int sequences = 0;
        foreach (var config in new[] { ConfigCases.Repo.Find("v2")!, Matrix.Value.Suites[0].Config, Matrix.Value.Suites[1].Config })
        {
            string wild = config.Stones.Single(s => s.AbilityId == KnownAbilities.WildMatch).Id;
            var drawn = config.Stones.Where(s => s.Id != wild).Select(s => s.Id).ToList();
            var choices = ChoiceOrder(config);
            for (int iteration = 0; iteration < 250; iteration++)
            {
                int n = random.Next(1, 13);
                var ids = new string[n];
                int wilds = 0;
                for (int i = 0; i < n; i++)
                {
                    bool isWild = wilds < 5 && random.Next(10) < 3;
                    ids[i] = isWild ? wild : drawn[random.Next(drawn.Count)];
                    wilds += isWild ? 1 : 0;
                }

                // Every assignment, enumerated in choice order with the earliest Wild most significant, so the
                // first maximum found is the one the tie-break rule must pick.
                var positions = Enumerable.Range(0, n).Where(i => ids[i] == wild).ToList();
                var digits = new int[positions.Count];
                Int128 best = -1;
                string?[] expected = [];
                while (true)
                {
                    var types = ids.Select(id => id == wild ? null : id).ToArray();
                    for (int w = 0; w < digits.Length; w++)
                    {
                        types[positions[w]] = choices[digits[w]];
                    }

                    Int128 value = AdjacencyValue(types, config);
                    if (value > best)
                    {
                        best = value;
                        expected = digits.Select(d => choices[d]).ToArray();
                    }

                    assignments++;
                    int k = digits.Length - 1;
                    while (k >= 0 && ++digits[k] == choices.Count)
                    {
                        digits[k] = 0;
                        k--;
                    }

                    if (k < 0)
                    {
                        break;
                    }
                }

                var evaluation = ComboRules.Evaluate(SpecData.Snapshot(config, ids).Sequence.Stones, config);
                string what = $"{config.ConfigVersion} [{string.Join(" ", ids)}]";
                Check.Equal(string.Join(",", expected.Select(t => t ?? "-")), string.Join(",", evaluation.Wilds.Select(w => w.StoneId ?? "-")), $"{what}: Wild choices");
                Int128 achieved = evaluation.Achievements
                    .Where(a => a.Family != ComboFamilies.Collection)
                    .Aggregate(Int128.Zero, (sum, a) => sum + ComboRules.ValueOf(a.Rewards, config));
                Check.Equal(best, achieved, $"{what}: Streak and Interaction value");
                Check.Equal(CollectionKeys(ids, config), Keys(evaluation.Achievements.Where(a => a.Family == ComboFamilies.Collection)), $"{what}: Collections count drawn stones only");
                sequences++;
            }
        }

        Measurements.Record("WILD-01", $"{sequences} random sequences, {assignments} Wild assignments enumerated");
    }

    [Spec("PRV-01", "After every PLACE the preview shows exactly what TOPPLE grants besides Mystery: base rewards plus the achieved combos")]
    public static async Task PreviewIsExact()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV2);
        var config = ConfigCases.Repo.Find("v2")!;
        var factory = new HmacRandomStreamFactory(TestWorld.DefaultKey);
        SequencePreview? preview = null;
        for (int i = 1; i <= 30; i++)
        {
            preview = Check.Ok(await world.PlaceAsync(), $"place #{i}").SequencePreview;
            var sequence = world.State().ActiveSequence;
            var outcome = ToppleResolver.Resolve(new ToppleSnapshot(world.PlayerId, 0, sequence), config, "run_preview", factory);
            var guaranteed = outcome.RewardLedger.Where(e => e.IsGuaranteed).Select(e => new RewardAmount(e.RewardType, e.Amount));
            Check.Equal(Amounts(guaranteed), Amounts(preview.Guaranteed), $"{i} stones: Guaranteed");
            Check.Equal(Keys(outcome.ComboAchievements), string.Join(", ", preview.Combos.Select(c => $"{c.ComboId}:{c.Tier}@{c.AnchorPosition}")), $"{i} stones: combos");
            Check.Equal(string.Join(",", outcome.WildAssignments.Select(w => w.StoneId ?? "-")), string.Join(",", preview.Wilds.Select(w => w.StoneId ?? "-")), $"{i} stones: Wild choices");
            Check.Equal(sequence.Stones.Count(s => s.VisibleAttributes.MysteryPoolId is not null), preview.Possible.Sum(p => p.StoneCount), $"{i} stones: every Mystery stone is a possible bonus");
            Check.True(preview.Possible.All(p => p.Outcomes.All(o => o.MinimumValue > 0)), $"{i} stones: possible bonuses are positive");
        }

        var run = Check.Ok(await world.ToppleAsync(), "topple");
        Check.Equal(Amounts(preview!.Guaranteed), Amounts(run.LedgerSummary.GuaranteedTotals), "TOPPLE grants the last preview's Guaranteed");
        Check.True(run.Combos.Count > 0, "the preview covered combos");
    }

    [Spec("SNAP-01", "A started sequence keeps the config it was stamped with: write-once snapshots, survival of a removed version, refusal of an edited release")]
    public static async Task SequencesKeepTheirConfig()
    {
        using var world = TestWorld.Create();
        string v1Path = Path.Combine(world.ConfigDirectory, "game-config.v1.json");
        string original = File.ReadAllText(v1Path);
        await world.PlaceManyAsync(3);
        string fingerprint = world.State().ActiveSequence.ConfigFingerprint ?? string.Empty;
        Check.Equal(ConfigFingerprints.Compute(original), fingerprint, "the first PLACE stamps the fingerprint of v1");
        string snapshotPath = Path.Combine(world.DataDirectory, FileConfigSnapshotStore.DirectoryName, $"v1.{fingerprint}.json");
        Check.True(File.Exists(snapshotPath), "the snapshot is written with the state that references it");
        byte[] frozen = File.ReadAllBytes(snapshotPath);
        await world.PlaceManyAsync(2);
        Check.True(frozen.AsSpan().SequenceEqual(File.ReadAllBytes(snapshotPath)), "snapshots are written once");

        // Reformatting keeps the fingerprint; changing a value of a released version refuses to start.
        File.WriteAllText(v1Path, JsonNode.Parse(original)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        world.Restart();
        var edited = JsonNode.Parse(original)!.AsObject();
        ConfigEdit.Stone(edited, "Gold")["weight"] = 71;
        File.WriteAllText(v1Path, edited.ToJsonString());
        var refused = Check.Throws<ConfigLoadException>(world.Restart, "a released version edited in place");
        Check.True(refused.Message.Contains("immutable", StringComparison.Ordinal), "the refusal says why: " + refused.Message);

        // Install v2, then remove v1 entirely: the stamped sequence still plays v1, from its snapshot.
        File.WriteAllText(v1Path, original);
        var v2 = new JsonObject();
        ConfigEdit.UseV2(v2);
        world.WriteConfig(v2);
        File.Delete(v1Path);

        // A damaged snapshot is refused, never played: nothing is committed until it is restored.
        byte[] good = File.ReadAllBytes(snapshotPath);
        var damaged = JsonNode.Parse(good)!.AsObject();
        ConfigEdit.Stone(damaged, "Gold")["weight"] = 99;
        File.WriteAllText(snapshotPath, damaged.ToJsonString());
        world.Restart();
        long revision = world.State().Revision;
        await Check.ThrowsAsync<InvalidDataException>(() => world.ToppleAsync(), "TOPPLE with a snapshot that no longer matches its fingerprint");
        Check.Equal(revision, world.State().Revision, "nothing was committed");
        File.WriteAllBytes(snapshotPath, good);
        world.Restart();

        var run = Check.Ok(await world.ToppleAsync(), "TOPPLE of the v1 sequence without game-config.v1.json");
        Check.Equal("v1", run.ConfigVersion, "the run keeps its version");
        Check.Equal(5, run.StoneCount, "every stone");
        Check.Empty(run.Combos.Select(c => c.AchievementId), "v1 rules: no combos");
        Check.Ok(await world.PlaceAsync(), "PLACE after the TOPPLE");
        Check.Equal("v2", world.State().ActiveSequence.ConfigVersion, "the next sequence uses the active version");
    }

    [Spec("SNAP-02", "A Phase 1 player file (schema 1, unstamped sequence) loads, keeps its version and is stamped by its next PLACE")]
    public static async Task Phase1DocumentsMigrate()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(2);
        var node = JsonNode.Parse(File.ReadAllText(world.StatePath))!.AsObject();
        node["schemaVersion"] = 1;
        Check.True(node["state"]!["activeSequence"]!.AsObject().Remove("configFingerprint"), "a schema 2 sequence carries a fingerprint");
        File.WriteAllText(world.StatePath, node.ToJsonString());
        world.Restart();
        Check.Equal(null, world.State().ActiveSequence.ConfigFingerprint, "a Phase 1 sequence has no fingerprint");
        Check.Ok(await world.PlaceAsync(), "PLACE on the migrated file");
        var document = world.Document();
        Check.Equal(PlayerDocument.CurrentSchemaVersion, document.SchemaVersion, "saved as the current schema");
        Check.True(document.State.ActiveSequence.ConfigFingerprint is not null, "the next PLACE stamps the sequence");
        var run = Check.Ok(await world.ToppleAsync(), "TOPPLE of the migrated sequence");
        Check.Equal(3, run.StoneCount, "stones placed before and after the migration");
        Check.Equal("v1", run.ConfigVersion, "the sequence kept its version");
    }

    [Spec("SNAP-03", "A save made by the Phase 1 build loads with v2 installed: its runs replay unchanged, its sequence finishes on v1, then play moves to v2")]
    public static async Task Phase1SaveKeepsWorking()
    {
        string fixture = Path.Combine(RepoPaths.Root, "tests", "fixtures", "phase1-save");
        using var world = TestWorld.Create(start: false);
        CopyDirectory(Path.Combine(fixture, "data"), world.DataDirectory);
        var v2 = new JsonObject();
        ConfigEdit.UseV2(v2);
        world.WriteConfig(v2);
        world.Clock.Set(new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero));
        world.Restart();

        var before = world.State();
        Check.Equal("player_2ef8507d324847904df0e050", world.PlayerId, "the saved local player");
        Check.Equal(16L, before.Revision, "saved revision");
        Check.Equal("v1", before.ActiveSequence.ConfigVersion, "the saved sequence version");
        Check.Equal(null, before.ActiveSequence.ConfigFingerprint, "a Phase 1 sequence has no fingerprint");

        // Everything the Phase 1 build served for a run is served unchanged; replay also re-checks the Phase 1 hash.
        var replays = Directory.GetFiles(Path.Combine(fixture, "phase1-replays"), "*.json");
        Check.Equal(2, replays.Length, "Phase 1 replays in the fixture");
        foreach (string file in replays)
        {
            string runId = Path.GetFileNameWithoutExtension(file);
            var replay = Check.Ok(await world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, runId, CancellationToken.None), $"replay of {runId}");
            var served = JsonNode.Parse(SpecJson.Serialize(replay));
            Check.Empty(Differences(JsonNode.Parse(File.ReadAllText(file)), served, "$"), $"{runId}: Phase 1 content");
            Check.Empty(replay.Combos.Select(c => c.AchievementId), $"{runId}: Phase 1 runs have no combos");
        }

        var run = Check.Ok(await world.ToppleAsync(), "TOPPLE of the Phase 1 sequence");
        Check.Equal("v1", run.ConfigVersion, "the sequence finishes on its version");
        Check.Equal(2, run.StoneCount, "both saved stones");
        ToppleSpecs.CheckWalletDelta(before.Wallet, world.State().Wallet, run.LedgerSummary.Totals, "granted once");
        Check.Ok(await world.PlaceAsync(), "PLACE after the TOPPLE");
        var document = world.Document();
        Check.Equal(PlayerDocument.CurrentSchemaVersion, document.SchemaVersion, "saved as the current schema");
        Check.Equal("v2", document.State.ActiveSequence.ConfigVersion, "the next sequence uses v2");
        Check.True(document.State.ActiveSequence.ConfigFingerprint is not null, "and is stamped");
    }

    [Spec("CFG-09", "Combo config is validated: known non-Wild stones, family shapes, rising tiers, positive grants, caps, value weights and combo delay")]
    public static void ComboConfigValidated()
    {
        var v2 = ConfigCases.Repo.Find("v2")!;
        string At(string id) => string.Create(CultureInfo.InvariantCulture, $"combos[{v2.Combos.ToList().FindIndex(c => c.Id == id)}]");
        ComboDefinition Combo(string id) => v2.Combos.Single(c => c.Id == id);
        IReadOnlyList<ConfigIssue> With(ComboDefinition replacement) =>
            GameConfigValidator.Validate(v2 with { Combos = [.. v2.Combos.Select(c => c.Id == replacement.Id ? replacement : c)] });

        var streak = Combo("gold-streak");
        string s = At("gold-streak");
        var coins = (long amount) => new RewardAmount("Coins", amount);
        ConfigCases.ExpectSemanticIssue(With(streak with { StoneId = "Wild" }), $"{s}.stoneId", "a Wild as combo target", "Wild");
        ConfigCases.ExpectSemanticIssue(With(streak with { StoneId = "Ruby" }), $"{s}.stoneId", "unknown stone", "unknown stone");
        ConfigCases.ExpectSemanticIssue(With(streak with { Tiers = [new ComboTier(21, [coins(5)])] }), $"{s}.tiers[0].threshold", "a streak tier above 20", "between 2 and 20");
        ConfigCases.ExpectSemanticIssue(With(streak with { Tiers = [new ComboTier(1, [coins(5)])] }), $"{s}.tiers[0].threshold", "a single stone is no streak", "between 2");
        ConfigCases.ExpectSemanticIssue(With(streak with { Tiers = [streak.Tiers![1], streak.Tiers[0]] }), $"{s}.tiers[1].threshold", "falling thresholds", "increase");
        ConfigCases.ExpectSemanticIssue(With(streak with { Tiers = [streak.Tiers![0] with { Rewards = [coins(500)] }, streak.Tiers[1]] }), $"{s}.tiers[1].rewards", "a higher tier worth less", "at least as much");
        ConfigCases.ExpectSemanticIssue(With(streak with { Tiers = [streak.Tiers![0] with { Rewards = [coins(0)] }] }), $"{s}.tiers[0].rewards[0].amount", "a zero combo reward", "greater than zero");
        ConfigCases.ExpectSemanticIssue(With(streak with { Rewards = [coins(5)] }), $"{s}.rewards", "flat rewards on a streak", "tiers");

        var sandwich = Combo("gem-sandwich");
        string i = At("gem-sandwich");
        ConfigCases.ExpectSemanticIssue(With(sandwich with { Pattern = ["Gold", "Gem", "Gold", "Gem"] }), $"{i}.pattern", "a pattern of 4 stones", "2 to 3");
        ConfigCases.ExpectSemanticIssue(With(sandwich with { Tiers = [new ComboTier(2, [coins(1)])] }), $"{i}.tiers", "tiers on an interaction", "rewards");
        ConfigCases.ExpectSemanticIssue(With(sandwich with { Rewards = [coins(-3)] }), $"{i}.rewards[0].amount", "a negative interaction reward", "greater than zero");

        ConfigCases.ExpectSemanticIssue(GameConfigValidator.Validate(v2 with { Combos = [.. v2.Combos, streak] }), $"combos[{v2.Combos.Count}]", "duplicate combo id", "duplicate");
        ConfigCases.ExpectSemanticIssue(GameConfigValidator.Validate(v2 with { RewardTypes = [.. v2.RewardTypes.Select(t => t with { ValueWeight = 0 })] }), "rewardTypes[0].valueWeight", "a zero value weight", "between 1");
        ConfigCases.ExpectSemanticIssue(GameConfigValidator.Validate(v2 with { Animation = v2.Animation with { ComboDelayMs = 6000 } }), "animation.comboDelayMs", "a combo delay above 5 s");
        ConfigCases.ExpectSemanticIssue(GameConfigValidator.Validate(v2 with { Caps = v2.Caps with { MaxRewardEvents = 600 } }), "caps.maxRewardEvents", "caps that could cut combo grants", "at least");

        // The schema checks the document shape too.
        ConfigCases.ExpectIssue(ValidateV2(c => c["combos"]![0]!["family"] = "Chain"), "$.combos[0].family", "unknown family");
        ConfigCases.ExpectIssue(ValidateV2(c => c["combos"]![0]!["bonus"] = 1), "$.combos[0].bonus", "unknown combo property", "not an allowed property");
        ConfigCases.ExpectIssue(ValidateV2(c => c["combos"]![0]!.AsObject().Remove("priority")), "$.combos[0].priority", "combo without priority", "is required");
    }

    [Spec("PERF-04", "Combos and Wilds keep a 500-stone TOPPLE under 1 s p95 and the PLACE preview under 50 ms p95")]
    public static void CombosStayFast()
    {
        var config = ConfigCases.Repo.Find("v2")!;
        // Every 7 stones: Gem, Gold, Gold, Wild, Gold, Gem, Mystery; each Wild completes a Gold streak.
        var ids = Enumerable.Range(0, 500).Select(i => (i % 7) switch { 3 => "Wild", 0 or 5 => "Gem", 6 => "Mystery", _ => "Gold" }).ToList();
        var snapshot = SpecData.Snapshot(config, ids);
        var factory = new HmacRandomStreamFactory(TestWorld.DefaultKey);
        var warm = ToppleResolver.Resolve(snapshot, config, "run_warmup", factory);
        Check.True(warm.ComboAchievements.Count >= 70, $"500 stones achieve a combo every few stones ({warm.ComboAchievements.Count})");
        Check.True(warm.WildAssignments.Any(w => w.StoneId is not null), "Wild stones complete combos");
        Check.False(warm.SafetyLimitReached, "no cap is reached");

        var resolve = new List<double>();
        var preview = new List<double>();
        for (int i = 0; i < 25; i++)
        {
            var watch = Stopwatch.StartNew();
            ToppleResolver.Resolve(snapshot, config, string.Create(CultureInfo.InvariantCulture, $"run_perf{i:D2}"), factory);
            resolve.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            SequencePreviewRules.Build(snapshot.Sequence, config);
            preview.Add(watch.Elapsed.TotalMilliseconds);
        }

        double resolveP95 = Measurements.Percentile(resolve, 95);
        double previewP95 = Measurements.Percentile(preview, 95);
        Measurements.Record("PERF-04", $"500 stones with {warm.ComboAchievements.Count} combos and {ids.Count(id => id == "Wild")} Wilds: TOPPLE p95 {Measurements.Ms(resolveP95)} (limit 1000 ms), preview p95 {Measurements.Ms(previewP95)} (limit 50 ms)");
        Check.True(resolveP95 < 1000, $"TOPPLE p95 {Measurements.Ms(resolveP95)}");
        Check.True(previewP95 < 50, $"preview p95 {Measurements.Ms(previewP95)}");
    }

    private static ConfigValidationReport ValidateV2(Action<JsonObject> mutate)
    {
        var document = new JsonObject();
        ConfigEdit.UseV2(document);
        mutate(document);
        return ConfigCases.Repo.ValidateDocument(document.ToJsonString(), "spec");
    }

    /// <summary>Paths where <paramref name="served"/> lacks or changes a value of <paramref name="expected"/>; added members are fine.</summary>
    private static IEnumerable<string> Differences(JsonNode? expected, JsonNode? served, string path)
    {
        switch (expected)
        {
            case JsonObject obj:
                if (served is not JsonObject actual)
                {
                    yield return path + " is no longer an object";
                    yield break;
                }

                foreach (var (key, value) in obj)
                {
                    foreach (string difference in actual.TryGetPropertyValue(key, out var other) ? Differences(value, other, $"{path}.{key}") : [$"{path}.{key} is missing"])
                    {
                        yield return difference;
                    }
                }

                break;
            case JsonArray array:
                if (served is not JsonArray items || items.Count != array.Count)
                {
                    yield return path + " changed length";
                    yield break;
                }

                for (int i = 0; i < array.Count; i++)
                {
                    foreach (string difference in Differences(array[i], items[i], $"{path}[{i}]"))
                    {
                        yield return difference;
                    }
                }

                break;
            default:
                if (!JsonNode.DeepEquals(expected, served))
                {
                    yield return $"{path}: {expected?.ToJsonString() ?? "null"} became {served?.ToJsonString() ?? "null"}";
                }

                break;
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    private static string Keys(IEnumerable<ComboAchievement> achievements) =>
        string.Join(", ", achievements.Select(a => $"{a.ComboId}:{a.Tier}@{a.AnchorPosition}"));

    private static string Amounts(IEnumerable<RewardAmount> amounts) =>
        string.Join(", ", WalletMath.Sum(amounts).Select(a => $"{a.Amount} {a.RewardType}"));

    /// <summary>ADR-0005 choice order: nothing, then the stone types of Streak and Interaction rules by rule priority and id (inside a rule by stone id).</summary>
    private static List<string?> ChoiceOrder(GameConfig config)
    {
        var order = new List<string?> { null };
        foreach (var rule in config.Combos.Where(r => r.Family != ComboFamilies.Collection).OrderBy(r => r.Priority).ThenBy(r => r.Id, StringComparer.Ordinal))
        {
            List<string> types = rule.Family == ComboFamilies.Streak ? [rule.StoneId!] : [.. rule.Pattern!.Order(StringComparer.Ordinal)];
            order.AddRange(types.Where(t => !order.Contains(t)).Distinct(StringComparer.Ordinal));
        }

        return order;
    }

    /// <summary>Reference value of the Streak and Interaction combos of known stone types (null = no type).</summary>
    private static Int128 AdjacencyValue(string?[] types, GameConfig config)
    {
        Int128 total = 0;
        foreach (var rule in config.Combos)
        {
            if (rule.Family == ComboFamilies.Streak)
            {
                int run = 0;
                for (int i = 0; i <= types.Length; i++)
                {
                    if (i < types.Length && types[i] == rule.StoneId)
                    {
                        run++;
                        continue;
                    }

                    var tier = rule.Tiers!.LastOrDefault(t => t.Threshold <= run);
                    total += tier is null ? 0 : ComboRules.ValueOf(tier.Rewards, config);
                    run = 0;
                }
            }
            else if (rule.Family == ComboFamilies.Interaction)
            {
                var pattern = rule.Pattern!;
                for (int first = 0; first + pattern.Count <= types.Length; first++)
                {
                    var window = types.Skip(first).Take(pattern.Count).ToList();
                    if (window.SequenceEqual(pattern) || (!rule.Ordered && Enumerable.Reverse(window).SequenceEqual(pattern)))
                    {
                        total += ComboRules.ValueOf(rule.Rewards!, config);
                    }
                }
            }
        }

        return total;
    }

    /// <summary>Reference Collections: drawn stones of the type, highest tier reached, anchored at its threshold stone.</summary>
    private static string CollectionKeys(string[] ids, GameConfig config)
    {
        var keys = new List<string>();
        foreach (var rule in config.Combos.Where(r => r.Family == ComboFamilies.Collection).OrderBy(r => r.Priority).ThenBy(r => r.Id, StringComparer.Ordinal))
        {
            var matches = Enumerable.Range(0, ids.Length).Where(i => ids[i] == rule.StoneId).ToList();
            int tier = rule.Tiers!.Count(t => t.Threshold <= matches.Count);
            if (tier > 0)
            {
                keys.Add($"{rule.Id}:{tier}@{matches[rule.Tiers![tier - 1].Threshold - 1]}");
            }
        }

        return string.Join(", ", keys);
    }
}

internal sealed record ComboCase(string Name, IReadOnlyList<string> Stones, IReadOnlyList<string> Combos, IReadOnlyList<string?> Wilds, IReadOnlyList<RewardAmount> Totals);

internal sealed record ComboSuite(string Name, GameConfig Config, IReadOnlyList<ComboCase> Cases);

/// <summary><c>tests/scenarios/phase2-combo-matrix.json</c>: suites of combos on top of the v2 config, with hand-computed cases.</summary>
internal sealed record ComboMatrix(IReadOnlyList<ComboSuite> Suites)
{
    public static ComboMatrix Load()
    {
        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "scenarios", "phase2-combo-matrix.json")))!.AsObject();
        string baseFile = root["baseConfig"]!.GetValue<string>();
        var suites = new List<ComboSuite>();
        foreach (var suite in root["suites"]!.AsArray().Select(n => n!.AsObject()))
        {
            string name = suite["name"]!.GetValue<string>();
            var document = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, baseFile)))!.AsObject();
            document["configVersion"] = "matrix";
            document["combos"] = suite["combos"]!.DeepClone();
            if (suite["valueWeights"] is JsonObject weights)
            {
                foreach (var type in document["rewardTypes"]!.AsArray().Select(n => n!.AsObject()))
                {
                    if (weights[type["id"]!.GetValue<string>()] is { } weight)
                    {
                        type["valueWeight"] = weight.DeepClone();
                    }
                }
            }

            var report = ConfigCases.Repo.ValidateDocument(document.ToJsonString(), $"matrix suite {name}", out var config);
            Check.True(report.IsValid && config is not null, $"matrix suite {name}: {ConfigCases.Format(report.Issues)}");
            var cases = suite["cases"]!.AsArray().Select(n => n!.AsObject()).Select(c => new ComboCase(
                c["name"]!.GetValue<string>(),
                Strings(c["stones"]),
                Strings(c["combos"]),
                [.. c["wilds"]!.AsArray().Select(w => w?.GetValue<string>())],
                [.. c["totals"]!.AsObject().Select(t => new RewardAmount(t.Key, t.Value!.GetValue<long>()))]))
                .ToList();
            suites.Add(new ComboSuite(name, config!, cases));
        }

        return new ComboMatrix(suites);
    }

    private static List<string> Strings(JsonNode? node) => [.. node!.AsArray().Select(n => n!.GetValue<string>())];
}

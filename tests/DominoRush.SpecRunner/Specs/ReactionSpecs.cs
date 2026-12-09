using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Phase 3: Fire, Lightning and Chain, the FIFO reaction queue, its caps and its presentation (ADR-0007).</summary>
internal static class ReactionSpecs
{
    private static GameConfig V3 => ConfigCases.Repo.Find("v3")!;

    private static readonly HmacRandomStreamFactory Random = new(TestWorld.DefaultKey);

    [Spec("RCT-01", "Fire burns its eligible neighbours for a strength drawn at TOPPLE from the run's own stream, the same for every target of one firing")]
    public static void FireBurns()
    {
        var config = V3;
        var strengths = new HashSet<int>();
        for (int i = 0; i < 40; i++)
        {
            string runId = string.Create(CultureInfo.InvariantCulture, $"run_fire{i:D2}");
            var snapshot = SpecData.Snapshot(config, ["Gold", "Fire", "Gold"]);
            var outcome = ToppleResolver.Resolve(snapshot, config, runId, Random);
            var burst = outcome.Reactions.Single();
            int expected = Strength(runId, snapshot.Sequence.Stones[1].InstanceId, 0, 50, 150);
            Check.Equal(expected, burst.StrengthPercent, $"{runId}: strength from the run's stream");
            Check.Equal("0,2", string.Join(",", burst.TargetPositions), $"{runId}: both neighbours, left first");
            var burns = ReactionEntries(outcome).ToList();
            Check.True(burns.Count == 2 && burns.All(e => e.Amount == ToppleEngine.Scale(10, expected) && e.RewardType == "Coins" && !e.IsGuaranteed), $"{runId}: 10 Coins x {expected}% on each neighbour, not guaranteed");
            Check.Equal(SpecJson.Serialize(outcome), SpecJson.Serialize(ToppleResolver.Resolve(snapshot, config, runId, Random)), $"{runId}: the same run id draws the same strength");
            strengths.Add(expected);
        }

        Check.True(strengths.Count >= 10 && strengths.All(s => s is >= 50 and <= 150), $"strengths vary inside 50-150% ({strengths.Count} distinct)");
        var mystery = ToppleResolver.Resolve(SpecData.Snapshot(config, ["Mystery", "Fire", "Gold"]), config, "run_fire_mystery", Random);
        Check.Equal("2", string.Join(",", mystery.Reactions.Single().TargetPositions), "a Mystery neighbour is not eligible (Gold, Gem and Wild are)");
    }

    [Spec("RCT-02", "Lightning strikes the nearest eligible stones, left first at equal distance, for a fixed and guaranteed bonus")]
    public static void LightningStrikes()
    {
        var config = V3;
        var outcome = ToppleResolver.Resolve(SpecData.Snapshot(config, ["Gold", "Gem", "Mystery", "Lightning", "Gold", "Gold", "Gem"]), config, "run_lightning", Random);
        var burst = outcome.Reactions.Single();
        Check.Equal("4,1", string.Join(",", burst.TargetPositions), "Mystery at distance 1 is skipped; Gold at 4, then Gem at 1 (left before right at distance 2)");
        Check.Equal(100, burst.StrengthPercent, "Lightning bonus percent");
        Check.Equal("10 Coins@4, 1 Gems@1", string.Join(", ", ReactionEntries(outcome).Select(e => $"{e.Amount} {e.RewardType}@{Position(outcome, e.SourceId)}")), "+100% of each struck stone's base rewards");
        Check.True(ReactionEntries(outcome).All(e => e.IsGuaranteed), "Lightning grants are known when the stones are placed");

        var nothing = ToppleResolver.Resolve(SpecData.Snapshot(config, ["Mystery", "Lightning", "Fire"]), config, "run_lightning_none", Random);
        Check.Empty(nothing.Reactions.Where(r => r.AbilityId == KnownAbilities.LightningStrike).Select(r => r.SourcePosition), "no eligible stone in range: no firing");
    }

    [Spec("RCT-03", "Chain replays the previous stones nearest first; a replayed reaction stone fires again one level deeper, in FIFO order after the combos")]
    public static void ChainReplays()
    {
        var config = V3;
        var snapshot = SpecData.Snapshot(config, ["Gold", "Fire", "Gem", "Chain"]);
        var outcome = ToppleResolver.Resolve(snapshot, config, "run_chain", Random);
        Check.Equal(
            "4:reaction:burn:1>0@1, 5:reaction:burn:1>2@1, 6:reaction:replay:3>2@1, 7:reaction:replay:3>1@1, 8:reaction:replay:3>0@1, 9:reaction:burn:1>0@2, 10:reaction:burn:1>2@2",
            string.Join(", ", outcome.AbilityEvents.Where(a => a.Depth >= 1).Select(a => $"{a.Sequence}:{a.RuleId}:{Position(outcome, a.SourceStoneId)}>{Position(outcome, a.TargetStoneId)}@{a.Depth}")),
            "own activations 0-3, then the queue: Fire's burns, Chain's replays, then the replayed Fire's burns");
        Check.Equal(
            "FireBurst@1 d1 [0,2], ChainReplay@3 d1 [2,1,0], FireBurst@1 d2 [0,2] after 7",
            string.Join(", ", outcome.Reactions.Select(r => $"{r.AbilityId}@{r.SourcePosition} d{r.Depth} [{string.Join(",", r.TargetPositions)}]{(r.TriggerEvent is { } t ? $" after {t}" : string.Empty)}")),
            "firings");

        string fire = snapshot.Sequence.Stones[1].InstanceId;
        int first = Strength("run_chain", fire, 0, 50, 150);
        int replayed = Strength("run_chain", fire, 2, 50, 150);
        Check.Equal(
            $"{ToppleEngine.Scale(10, first)} Coins~, 1 Gems~, 1 Gems, 5 Coins, 10 Coins, {ToppleEngine.Scale(10, replayed)} Coins~, 1 Gems~",
            string.Join(", ", ReactionEntries(outcome).Select(e => $"{e.Amount} {e.RewardType}{(e.IsGuaranteed ? string.Empty : "~")}")),
            "replays re-grant base rewards (guaranteed); every firing draws its own Fire strength (~ = drawn at TOPPLE)");
        Check.Empty(StateInvariants.Check(Commit(outcome, snapshot)), "run invariants");

        var mystery = ToppleResolver.Resolve(SpecData.Snapshot(config, ["Mystery", "Chain"]), config, "run_chain_mystery", Random);
        var revealed = mystery.MysteryResolutions.Single();
        Check.Equal($"{revealed.Amount} {revealed.RewardType}~", string.Join(", ", ReactionEntries(mystery).Select(e => $"{e.Amount} {e.RewardType}{(e.IsGuaranteed ? string.Empty : "~")}")), "a replayed Mystery stone repeats its revealed outcome, as a bonus");
    }

    [Spec("RCT-04", "Depth, execution and reward caps stop reactions without failing, keep every grant already made and mark safetyLimitReached only when they cut something")]
    public static void CapsAreGraceful()
    {
        var config = V3;
        string[] chains = Enumerable.Repeat("Chain", 8).ToArray();
        var free = ToppleResolver.Resolve(SpecData.Snapshot(config, chains), config, "run_caps_free", Random);
        Check.False(free.SafetyLimitReached, "8 Chains stay inside the shipped caps");
        Check.Equal(7, free.Reactions.Max(r => r.Depth), "each Chain replays the one before it, down to the first stone");

        var shallow = config with { Caps = config.Caps with { MaxActivationDepth = 2 } };
        var deep = ToppleResolver.Resolve(SpecData.Snapshot(shallow, chains), shallow, "run_caps_depth", Random);
        Check.True(deep.SafetyLimitReached && deep.Reactions.Max(r => r.Depth) == 2 && deep.AbilityEvents.Max(a => a.Depth) == 2, "the depth cap skips deeper firings");
        Check.Equal(SumOf(free.RewardLedger.Take(8)), SumOf(deep.RewardLedger.Take(8)), "own activations are untouched by the depth cap");

        // The first Chain, replayed one level too deep, has no stone before it: skipping that firing cuts nothing.
        var oneLevel = config with { Caps = config.Caps with { MaxActivationDepth = 1 } };
        string[] nothingToCut = ["Chain", "Gold", "Chain"];
        var capped = ToppleResolver.Resolve(SpecData.Snapshot(oneLevel, nothingToCut), oneLevel, "run_caps_empty", Random);
        var roomy = ToppleResolver.Resolve(SpecData.Snapshot(config, nothingToCut), config, "run_caps_empty", Random);
        Check.False(capped.SafetyLimitReached, "a firing past the depth cap that reaches nothing does not flag the run");
        Check.Equal(SpecJson.Serialize(roomy.RewardLedger), SpecJson.Serialize(capped.RewardLedger), "the same grants as with room to spare");

        var many = ToppleResolver.Resolve(SpecData.Snapshot(config, Enumerable.Repeat("Chain", 500)), config, "run_caps_executions", Random);
        Check.True(many.SafetyLimitReached, "500 Chains reach the execution cap");
        Check.Equal(config.Caps.MaxAbilityExecutions, many.AbilityEvents.Count, "exactly the execution cap");
        Check.Equal(500, many.RewardLedger.Count(e => e.SourceType == LedgerSourceTypes.Stone), "every stone kept its own reward");
        Check.Equal(SumOf(many.RewardLedger), Amounts(many.Totals), "totals equal the ledger");

        var tight = config with { Caps = config.Caps with { MaxRewardEvents = 4 } };
        var rewards = ToppleResolver.Resolve(SpecData.Snapshot(tight, ["Gold", "Fire", "Gold"]), tight, "run_caps_rewards", Random);
        Check.True(rewards.SafetyLimitReached && rewards.RewardLedger.Count == 4, "the reward cap stops after exactly four grants");
        Check.Equal("Stone,Stone,Stone,Reaction", string.Join(",", rewards.RewardLedger.Select(e => e.SourceType)), "own rewards first, then the first burn");
        Check.Equal("0", string.Join(",", rewards.Reactions.Single().TargetPositions), "a firing lists only the effects that ran");
    }

    [Spec("RCT-05", "500-stone sequences of reaction stones end quickly with no loop, no freeze and every grant once (Phase 3 exit)")]
    public static void NoLoopsOrDuplicates()
    {
        var config = V3;
        var random = new Random(20261208);
        var cases = new Dictionary<string, string[]>
        {
            ["chains"] = [.. Enumerable.Repeat("Chain", 500)],
            ["fire-chain"] = [.. Enumerable.Range(0, 500).Select(i => i % 2 == 0 ? "Fire" : "Chain")],
            ["lightning-chain"] = [.. Enumerable.Range(0, 500).Select(i => i % 3 == 2 ? "Chain" : "Lightning")],
            ["random-reactions"] = [.. Enumerable.Range(0, 500).Select(_ => new[] { "Fire", "Lightning", "Chain", "Gold", "Gem", "Mystery", "Wild" }[random.Next(7)])],
            ["fires"] = [.. Enumerable.Repeat("Fire", 500)],
        };

        foreach (var (name, ids) in cases)
        {
            var snapshot = SpecData.Snapshot(config, ids, $"seq_{name}");
            var watch = Stopwatch.StartNew();
            var outcome = ToppleResolver.Resolve(snapshot, config, $"run_{name}", Random);
            watch.Stop();
            Check.True(watch.ElapsedMilliseconds < 2000, $"{name}: resolved in {watch.ElapsedMilliseconds} ms");
            Check.True(outcome.AbilityEvents.Count <= config.Caps.MaxAbilityExecutions && outcome.RewardLedger.Count <= config.Caps.MaxRewardEvents, $"{name}: within the caps");
            Check.True(outcome.Reactions.All(r => r.Depth <= config.Caps.MaxActivationDepth), $"{name}: within the depth cap");
            Check.True(outcome.RewardLedger.All(e => e.Amount > 0), $"{name}: every grant is positive");
            Check.Equal(outcome.RewardLedger.Count, outcome.RewardLedger.Select(e => e.EntryId).Distinct().Count(), $"{name}: every grant once");
            var run = Commit(outcome, snapshot);
            Check.Empty(StateInvariants.Check(run), $"{name}: run invariants");
            Check.Equal(outcome.OutcomeHash, OutcomeHasher.Compute(run), $"{name}: the hash recomputes from the saved run");
            int presented = run.AnimationTimeline.Events.Count(e => e.EntryId is not null);
            Check.Equal(outcome.RewardLedger.Count, presented, $"{name}: the timeline presents every grant once");
        }
    }

    [Spec("RCT-06", "The timeline shows each firing as a ChainReaction with its targets and depth, reactionStepMs after what set it off, with its grants at its targets")]
    public static void TimelineShowsReactions()
    {
        var config = V3;
        var outcome = ToppleResolver.Resolve(SpecData.Snapshot(config, ["Gold", "Fire", "Gem", "Chain"]), config, "run_chain", Random);
        var timeline = outcome.AnimationTimeline;
        Check.Equal(TimelineBuilder.CurrentVersion, timeline.TimelineVersion, "timeline version");
        Check.Equal(450, timeline.StoneIntervalMs, "4 stones: 450 ms apart");

        // Own reward at fall + 220; a firing 180 later; the replayed Fire 180 after the replay that set it off.
        Check.Equal(
            "850:1>0,2 d1 FireBurst, 1750:3>2,1,0 d1 ChainReplay, 1930:1>0,2 d2 FireBurst",
            string.Join(", ", timeline.Events.Where(e => e.Kind == TimelineEventKinds.ChainReaction).Select(e => $"{e.AtMs}:{e.Position}>{string.Join(",", e.TargetPositions!)} d{e.Depth} {e.AbilityId}")),
            "ChainReaction events");
        var reactionRewards = timeline.Events.Where(e => e.Kind == TimelineEventKinds.Reward && outcome.RewardLedger.Single(l => l.EntryId == e.EntryId).SourceType == LedgerSourceTypes.Reaction).ToList();
        Check.Equal("850@0, 850@2, 1750@2, 1750@1, 1750@0, 1930@0, 1930@2", string.Join(", ", reactionRewards.Select(e => $"{e.AtMs}@{e.Position}")), "reaction grants at their targets, with their firing");
        Check.Equal(1930 + config.Animation.SummaryDelayMs, timeline.NormalDurationMs, "the summary follows the last reaction");
    }

    [Spec("RCT-07", "Reaction amounts round down consistently, never below 1, and stay exact for the largest allowed amounts")]
    public static void RoundingIsConsistent()
    {
        Check.Equal(1L, ToppleEngine.Scale(1, 50), "half of 1 still grants 1");
        Check.Equal(1L, ToppleEngine.Scale(3, 50), "1.5 rounds down");
        Check.Equal(10L, ToppleEngine.Scale(7, 150), "10.5 rounds down");
        Check.Equal(15L, ToppleEngine.Scale(10, 150), "exact values stay exact");
        Check.Equal(1_499_999_999_998L, ToppleEngine.Scale(999_999_999_999, 150), "large amounts round down exactly (no floating point)");
        Check.Equal(GameConfigValidator.MaxRewardAmount * 10, ToppleEngine.Scale(GameConfigValidator.MaxRewardAmount, GameConfigValidator.MaxReactionPercent), "the largest amount at the largest percent fits");
        for (long amount = 1; amount <= 200; amount++)
        {
            for (int percent = 1; percent <= 1000; percent += 37)
            {
                long scaled = ToppleEngine.Scale(amount, percent);
                Check.True(scaled == Math.Max(1, amount * percent / 100), $"{amount} x {percent}%");
            }
        }
    }

    [Spec("RCT-08", "Through the real use cases reactions are identical in Normal, Fast and Skip, sealed by the outcome hash and replayed byte-identically")]
    public static async Task ReactionsThroughUseCases()
    {
        string? hash = null;
        foreach (string mode in AnimationModes.All)
        {
            using var world = TestWorld.Create(ReactionHeavy);
            await world.PlaceManyAsync(30);
            var before = world.State();
            var run = Check.Ok(await world.ToppleAsync("topple-reactions", mode), $"{mode}: topple");
            Check.True(run.Reactions.Count > 0 && run.Reactions.Any(r => r.Depth >= 2), $"{mode}: the run has reactions, some set off by replays");
            hash ??= run.OutcomeHash;
            Check.Equal(hash, run.OutcomeHash, $"{mode}: same outcome in every mode");
            ToppleSpecs.CheckWalletDelta(before.Wallet, world.State().Wallet, run.LedgerSummary.Totals, $"{mode}: granted once");
            Check.Equal(
                Amounts(run.Ledger.Where(e => e.SourceType == LedgerSourceTypes.Reaction).Select(e => new RewardAmount(e.RewardType, e.Amount))),
                Amounts(run.LedgerSummary.ReactionTotals),
                $"{mode}: reaction totals");

            var stored = (await world.Host.Repository.LoadRunAsync(world.PlayerId, run.RunId, CancellationToken.None))!;
            Check.Empty(StateInvariants.Check(stored), $"{mode}: run invariants");
            Check.NotEqual(run.OutcomeHash, OutcomeHasher.Compute(stored with { Reactions = [.. stored.Reactions.Skip(1)] }), $"{mode}: the hash seals the firings");
            string bytes = SpecJson.Serialize(run);
            world.Restart();
            var replay = Check.Ok(await world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, run.RunId, CancellationToken.None), $"{mode}: replay");
            Check.Equal(bytes, SpecJson.Serialize(replay), $"{mode}: the replay is byte-identical");
        }
    }

    [Spec("PRV-02", "After every PLACE the preview's Guaranteed includes exactly the fixed reaction grants, and the Fire range brackets what TOPPLE draws")]
    public static async Task PreviewWithReactions()
    {
        using var world = TestWorld.Create(ReactionHeavy);
        var config = world.Host.Configs.Find("v3")!;
        int checkedFire = 0;
        for (int i = 1; i <= 30; i++)
        {
            var preview = Check.Ok(await world.PlaceAsync(), $"place #{i}").SequencePreview;
            var outcome = ToppleResolver.Resolve(new ToppleSnapshot(world.PlayerId, 0, world.State().ActiveSequence), config, $"run_prv{i:D2}", Random);
            Check.Equal(Amounts(outcome.RewardLedger.Where(e => e.IsGuaranteed).Select(e => new RewardAmount(e.RewardType, e.Amount))), Amounts(preview.Guaranteed), $"{i} stones: Guaranteed");
            Check.Equal(
                Amounts(outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Reaction && e.IsGuaranteed).Select(e => new RewardAmount(e.RewardType, e.Amount))),
                Amounts(preview.Reactions.SelectMany(r => r.Guaranteed)),
                $"{i} stones: fixed reaction grants per stone");
            var burns = outcome.RewardLedger
                .Where(e => e.SourceType == LedgerSourceTypes.Reaction && !e.IsGuaranteed && outcome.AbilityEvents[Sequence(e)].RuleId == ToppleEngine.BurnRule)
                .GroupBy(e => e.RewardType)
                .ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
            var fire = preview.Possible.SingleOrDefault(p => p.PoolId == SequencePreviewRules.FireBurstBonusId);
            Check.Equal(burns.Count > 0, fire is not null, $"{i} stones: a Fire range exactly when Fire bursts are drawn");
            foreach (var (type, amount) in burns)
            {
                var range = fire!.Outcomes.Single(o => o.RewardType == type);
                Check.True(range.MinimumValue <= amount && amount <= range.MaximumValue && range.MinimumValue > 0, $"{i} stones: {type} burst {amount} inside [{range.MinimumValue}, {range.MaximumValue}]");
                checkedFire++;
            }

            Check.Equal(outcome.SafetyLimitReached, preview.ReactionLimitReached, $"{i} stones: the preview warns when a cap would stop reactions");
        }

        Check.True(checkedFire > 0, "the sequence had Fire bursts to check");
        var run = Check.Ok(await world.ToppleAsync(), "topple");
        Check.True(run.Reactions.Count > 0, "the topple had reactions");
    }

    [Spec("CFG-10", "Reaction rules are validated: parameters per ability and within bounds, eligible stones with base rewards, amounts, pacing and the execution cap in range")]
    public static void ReactionConfigValidated()
    {
        var v3 = V3;
        IReadOnlyList<ConfigIssue> WithRule(string abilityId, ReactionRule? rule) =>
            GameConfigValidator.Validate(v3 with { Abilities = [.. v3.Abilities.Select(a => a.Id == abilityId ? a with { Reaction = rule } : a)] });
        string At(string abilityId) => string.Create(CultureInfo.InvariantCulture, $"abilities[{v3.Abilities.ToList().FindIndex(a => a.Id == abilityId)}].reaction");
        var fire = v3.FindAbility(KnownAbilities.FireBurst)!.Reaction!;
        var lightning = v3.FindAbility(KnownAbilities.LightningStrike)!.Reaction!;

        ConfigCases.ExpectSemanticIssue(WithRule(KnownAbilities.FireBurst, null), At(KnownAbilities.FireBurst), "a reaction ability without its rule", "required");
        ConfigCases.ExpectSemanticIssue(WithRule(KnownAbilities.BaseReward, fire), At(KnownAbilities.BaseReward), "a rule on a non-reaction ability", "only reaction abilities");
        ConfigCases.ExpectSemanticIssue(WithRule(KnownAbilities.ChainReplay, new ReactionRule { Targets = 4 }), At(KnownAbilities.ChainReplay) + ".targets", "a Chain replaying four stones", "between 1 and 3");
        ConfigCases.ExpectSemanticIssue(WithRule(KnownAbilities.FireBurst, fire with { MinPercent = 160 }), At(KnownAbilities.FireBurst) + ".maxPercent", "Fire strength range upside down", "at least minPercent");
        ConfigCases.ExpectSemanticIssue(WithRule(KnownAbilities.FireBurst, fire with { Targets = 2 }), At(KnownAbilities.FireBurst) + ".targets", "a parameter Fire does not use", "not used");
        ConfigCases.ExpectSemanticIssue(WithRule(KnownAbilities.LightningStrike, lightning with { Targets = null }), At(KnownAbilities.LightningStrike) + ".targets", "Lightning without targets", "required");
        ConfigCases.ExpectSemanticIssue(WithRule(KnownAbilities.LightningStrike, lightning with { Radius = 9 }), At(KnownAbilities.LightningStrike) + ".radius", "Lightning reaching too far", "between 1 and 5");
        ConfigCases.ExpectSemanticIssue(WithRule(KnownAbilities.LightningStrike, lightning with { EligibleStoneIds = ["Gold", "Ruby"] }), At(KnownAbilities.LightningStrike) + ".eligibleStoneIds[1]", "an unknown target stone", "unknown stone");
        ConfigCases.ExpectSemanticIssue(WithRule(KnownAbilities.FireBurst, fire with { EligibleStoneIds = ["Mystery"] }), At(KnownAbilities.FireBurst) + ".eligibleStoneIds[0]", "a target without base rewards", "no base rewards");
        ConfigCases.ExpectSemanticIssue(GameConfigValidator.Validate(v3 with { Animation = v3.Animation with { ReactionStepMs = 3000 } }), "animation.reactionStepMs", "a reaction step above 2 s");
        ConfigCases.ExpectSemanticIssue(
            GameConfigValidator.Validate(v3 with { Caps = v3.Caps with { MaxAbilityExecutions = GameConfigValidator.MaxAllowedAbilityExecutions + 1 } }),
            "caps.maxAbilityExecutions", "an execution cap that lets Chains slow every PLACE", "at most");
        Check.Empty(
            GameConfigValidator.Validate(v3 with { Caps = v3.Caps with { MaxAbilityExecutions = GameConfigValidator.MaxAllowedAbilityExecutions } }),
            "the execution ceiling itself is allowed");
        ConfigCases.ExpectSemanticIssue(
            GameConfigValidator.Validate(v3 with { Stones = [v3.Stones[0] with { BaseRewards = [new RewardAmount("Coins", GameConfigValidator.MaxRewardAmount + 1)] }, .. v3.Stones.Skip(1)] }),
            "stones[0].baseRewards[0].amount", "an amount reactions could overflow", "at most");
        ConfigCases.ExpectIssue(ValidateV3(c => c["abilities"]![3]!["reaction"]!["chance"] = 5), "$.abilities[3].reaction.chance", "unknown reaction property", "not an allowed property");
    }

    [Spec("PERF-06", "A reaction-heavy 500-stone TOPPLE that reaches the caps resolves under 1 s p95, and its preview under 100 ms p95")]
    public static void ReactionsStayFast()
    {
        var config = V3;
        var ids = Enumerable.Range(0, 500).Select(i => (i % 5) switch { 0 => "Chain", 1 => "Fire", 2 => "Lightning", 3 => "Gold", _ => "Gem" }).ToList();
        var snapshot = SpecData.Snapshot(config, ids);
        var warm = ToppleResolver.Resolve(snapshot, config, "run_warmup", Random);
        Check.True(warm.SafetyLimitReached, "the sequence reaches a cap");
        var resolve = new List<double>();
        var preview = new List<double>();
        for (int i = 0; i < 20; i++)
        {
            var watch = Stopwatch.StartNew();
            ToppleResolver.Resolve(snapshot, config, string.Create(CultureInfo.InvariantCulture, $"run_perf{i:D2}"), Random);
            resolve.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            SequencePreviewRules.Build(snapshot.Sequence, config);
            preview.Add(watch.Elapsed.TotalMilliseconds);
        }

        double resolveP95 = Measurements.Percentile(resolve, 95);
        double previewP95 = Measurements.Percentile(preview, 95);
        Measurements.Record("PERF-06", $"500 reaction-heavy stones ({warm.AbilityEvents.Count} executions, {warm.RewardLedger.Count} grants, {warm.Reactions.Count} firings): TOPPLE p95 {Measurements.Ms(resolveP95)} (limit 1000 ms), preview p95 {Measurements.Ms(previewP95)} (limit 100 ms)");
        Check.True(resolveP95 < 1000, $"TOPPLE p95 {Measurements.Ms(resolveP95)}");
        Check.True(previewP95 < 100, $"preview p95 {Measurements.Ms(previewP95)}");
    }

    /// <summary>v3 with mostly reaction stones, so every file-backed world sees Fire, Lightning and nested Chains.</summary>
    private static void ReactionHeavy(JsonObject config)
    {
        ConfigEdit.UseV3(config);
        foreach (var (id, weight) in new[] { ("Gold", 25), ("Gem", 10), ("Mystery", 5), ("Wild", 5), ("Fire", 20), ("Lightning", 15), ("Chain", 20) })
        {
            ConfigEdit.Stone(config, id)["weight"] = weight;
        }
    }

    private static ConfigValidationReport ValidateV3(Action<JsonObject> mutate)
    {
        var document = new JsonObject();
        ConfigEdit.UseV3(document);
        mutate(document);
        return ConfigCases.Repo.ValidateDocument(document.ToJsonString(), "spec");
    }

    private static int Strength(string runId, string stoneInstanceId, int firing, int minimum, int maximum) =>
        (int)Random.Create(ToppleResolver.ReactionPurpose, $"{ToppleResolver.RandomContextId(runId)}|{stoneInstanceId}|fire|{firing}").NextInt64Inclusive(minimum, maximum);

    private static IEnumerable<RewardLedgerEntry> ReactionEntries(ToppleOutcome outcome) =>
        outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Reaction);

    private static int Position(ToppleOutcome outcome, string stoneInstanceId) =>
        int.TryParse(stoneInstanceId.AsSpan(stoneInstanceId.LastIndexOf('.') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int position)
            ? position
            : throw new InvalidOperationException($"No position in {stoneInstanceId} of {outcome.RunId}.");

    private static int Sequence(RewardLedgerEntry entry) =>
        ToppleEngine.TryParseReactionRuleId(entry.RuleId, out int sequence) ? sequence : throw new InvalidOperationException(entry.RuleId);

    private static string SumOf(IEnumerable<RewardLedgerEntry> entries) =>
        Amounts(entries.Select(e => new RewardAmount(e.RewardType, e.Amount)));

    private static string Amounts(IEnumerable<RewardAmount> amounts) =>
        string.Join(", ", WalletMath.Sum(amounts).Select(a => $"{a.Amount} {a.RewardType}"));

    private static ToppleRun Commit(ToppleOutcome outcome, ToppleSnapshot snapshot)
    {
        var state = PlayerFactory.Create(SpecData.PlayerId, snapshot.Sequence.SequenceId, ConfigCases.Repo.Find(outcome.ConfigVersion)!, TestWorld.Epoch) with { ActiveSequence = snapshot.Sequence };
        return ToppleCommit.Apply(state, outcome, snapshot.Sequence.SequenceId + "_next", TestWorld.Epoch, AnimationModes.Normal).Run;
    }
}

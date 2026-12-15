using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>
/// Phase 4 progression (ADR-0008 to ADR-0010): Topple Charge, levels and unlocks, capacity upgrades, Perfect Topple,
/// Legacy items and loadout, Freeze and Magnet stones, the Topple Multiplier and the exact preview of all of them.
/// </summary>
internal static class ProgressionSpecs
{
    private static readonly HmacRandomStreamFactory Random = new(TestWorld.DefaultKey);

    private static GameConfig V4 => ConfigCases.Repo.Find("v4")!;

    [Spec("CHG-01", "Topple Charge follows spec 2.4 with the v4 values: completion + floor(sqrt(length) x 2) + combo tier points + chain depth (at most 10), capped at 50, and nothing below 5 stones")]
    public static void ChargeFormula()
    {
        var rules = V4.Progression.Charge!;
        Check.Equal("5 2 10 50 1,2,3", Text(rules.Completion, rules.LengthFactor, rules.ChainDepthCap, rules.CapPerTopple, string.Join(",", rules.ComboTierPoints)), "v4 Charge values");
        ChargeAward Award(int length, int[] tiers, int depth, int perfect = 0, int legacy = 0) =>
            ChargeMath.Award(length, 5, [.. tiers.Select(Combo)], depth == 0 ? [] : [Burst(depth)], rules, perfect, legacy);

        var tooShort = Award(4, [3, 3], 6);
        Check.True(!tooShort.Qualifying && tooShort.Total == 0, "4 stones: below the qualifying length nothing is earned, whatever the combos and chains");
        Check.Equal(9, Award(5, [], 0).Total, "5 stones: 5 + floor(sqrt(5) x 2) = 5 + 4");
        Check.Equal(15, Award(25, [], 0).Total, "25 stones: 5 + 10");
        Check.Equal(25, Award(100, [], 0).Total, "100 stones: 5 + 20");
        Check.Equal(24, Award(25, [1, 2, 3, 7], 0).Total, "combo tier points 1 + 2 + 3 + 3: a tier above the list counts as its last value");
        Check.Equal(25, Award(25, [], 14).Total, "a chain depth of 14 counts as 10");
        var capped = Award(500, [3, 3, 3, 3], 9);
        Check.Equal("49 12 9 70 50 50", Text(capped.Completion + capped.LengthScore, capped.ComboTierPoints, capped.ChainDepth, capped.Formula, capped.Base, capped.Total), "500 stones: 70 by the formula, capped at 50");
        var extra = Award(500, [], 0, perfect: 10, legacy: 16);
        Check.Equal("49 10 16 75", Text(extra.Base, extra.Perfect, extra.Legacy, extra.Total), "Perfect and Legacy surplus Charge come on top of the capped formula");
        for (int n = 1; n <= 10_000; n++)
        {
            if (ChargeMath.ISqrt(4L * n) != (long)Math.Floor(Math.Sqrt(n) * 2))
            {
                throw new SpecFailedException($"length score of {n} stones");
            }
        }

        // Through the resolver: combos and chain depth come from the run itself.
        var plain = Resolve(V4, ["Gold", "Gold", "Mystery", "Gold", "Gold"]).Progress!.Charge;
        Check.Equal("True 5 4 0 0 9 9", Text(plain.Qualifying, plain.Completion, plain.LengthScore, plain.ComboTierPoints, plain.ChainDepth, plain.Formula, plain.Total), "5 stones without combos or reactions");
        var rich = Resolve(V4, ["Gold", "Gold", "Gold", "Fire", "Gem", "Gem"]);
        Check.Equal("gem-streak:1, gold-streak:1", string.Join(", ", rich.ComboAchievements.Select(a => $"{a.ComboId}:{a.Tier}").Order(StringComparer.Ordinal)), "two tier-1 streaks");
        var charge = rich.Progress!.Charge;
        Check.Equal("5 4 2 1 12", Text(charge.Completion, charge.LengthScore, charge.ComboTierPoints, charge.ChainDepth, charge.Total), "5 + floor(sqrt(6) x 2) + 1 + 1 + a Fire firing at depth 1");
        Check.Equal(1, rich.AnimationTimeline.Events.Count(e => e.Kind == TimelineEventKinds.ChargeAward && e.Amount == 12), "the timeline shows the award once");
        var four = Resolve(V4, ["Gold", "Gold", "Gold", "Fire"]);
        Check.True(four.Progress!.Charge is { Qualifying: false, Total: 0 } && !four.RewardLedger.Any(e => LedgerSourceTypes.IsProgression(e.SourceType)), "4 stones: no Charge and no progression grant");
        Check.False(four.AnimationTimeline.Events.Any(e => e.Kind == TimelineEventKinds.ChargeAward), "no Charge award is shown");
    }

    [Spec("CHG-02", "Through the use cases a TOPPLE grants its Charge exactly once (retries and double submits add nothing) and the level rises only at a TOPPLE")]
    public static async Task ChargeGrantedOnce()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV4);
        var tools = new DevPlayerTools(world.Host.Context);
        Check.Ok(await tools.GrantChargeAsync(world.PlayerId, world.State().Revision, 31, CancellationToken.None), "dev: 31 Charge");
        Check.Equal(1, world.State().Progression.Level, "31 lifetime Charge is below level 2 (40)");

        await world.PlaceManyAsync(4);
        var shortRun = Check.Ok(await world.ToppleAsync(), "4-stone topple");
        Check.True(shortRun.Progress is { Charge.Total: 0, LevelAfter: 1 }, "a 4-stone TOPPLE earns no Charge");
        Check.Equal(31L, world.State().Progression.Charge, "Charge unchanged");

        await world.PlaceManyAsync(6);
        var before = world.State();
        Check.Equal(1, before.Progression.Level, "PLACE never changes the level");
        var run = Check.Ok(await world.ToppleAsync("chg02-topple"), "topple");
        int award = run.Progress!.Charge.Total;
        Check.True(award >= 9, $"a 6-stone TOPPLE earns at least 9 Charge ({award})");
        var after = world.State();
        Check.Equal(Text(31 + award, 31 + award, 0), Text(after.Progression.Charge, after.Progression.LifetimeCharge, after.Progression.ChargeSpent), "balance and lifetime rose by the award");
        Check.True(run.Progress.LevelBefore == 1 && run.Progress.LevelAfter == 2 && after.Progression.Level == 2, "crossing 40 lifetime Charge reaches level 2 at this TOPPLE");

        var retry = Check.Ok(await world.ToppleAsync("chg02-topple", expectedRevision: before.Revision, sequenceId: before.ActiveSequence.SequenceId), "retry");
        Check.Equal(SpecJson.Serialize(run), SpecJson.Serialize(retry), "the retry returns the stored run");
        Check.Equal(after.Progression.Charge, world.State().Progression.Charge, "the retry grants nothing");

        await world.PlaceManyAsync(5);
        var state = world.State();
        var command = new ToppleCommand("chg02-double", state.Revision, state.ActiveSequence.SequenceId, AnimationModes.Fast);
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => world.Host.ToppleSequence.ExecuteAsync(world.PlayerId, command, CancellationToken.None)));
        var double1 = Check.Ok(results[0], "double submit");
        Check.Equal(1, results.Select(r => Check.Ok(r, "double submit").RunId).Distinct().Count(), "one run");
        Check.Equal(after.Progression.Charge + double1.Progress!.Charge.Total, world.State().Progression.Charge, "a triple submit grants its Charge once");
        Check.Empty(StateInvariants.Check(world.State()), "Charge = lifetime - spent and the other invariants");

        var boot = await world.BootstrapAsync();
        Check.Equal(world.State().Progression.Charge, boot.Progression.Charge, "bootstrap shows the Charge");
        Check.Equal("2 3 150", Text(boot.Progression.Level, boot.Progression.NextLevel!.Level, boot.Progression.NextLevel.LifetimeCharge), "level and next threshold");
        Check.Equal("Freeze:3,Magnet:4", string.Join(",", boot.Progression.Unlocks.Select(u => $"{u.StoneId}:{u.UnlockLevel}")), "stones still to unlock");
    }

    [Spec("LVL-01", "PLACE draws only enabled stones unlocked at the player's level, by the weights of the drawable stones only; each level adds its unlocks")]
    public static void DrawFollowsLevel()
    {
        var config = V4;
        string Drawable(GameConfig c, int level) => string.Join(",", PlaceRules.DrawWeights(c, level).Select(w => w.Stone.Id));
        Check.Equal("Chain,Fire,Gem,Gold,Lightning,Mystery,Wild", Drawable(config, 1), "level 1");
        Check.Equal("Chain,Fire,Gem,Gold,Legacy,Lightning,Mystery,Wild", Drawable(config, 2), "level 2 unlocks Legacy");
        Check.Equal("Chain,Fire,Freeze,Gem,Gold,Legacy,Lightning,Mystery,Wild", Drawable(config, 3), "level 3 unlocks Freeze");
        Check.Equal("Chain,Fire,Freeze,Gem,Gold,Legacy,Lightning,Magnet,Mystery,Wild", Drawable(config, 4), "level 4 unlocks Magnet");
        var noGem = config with { Stones = [.. config.Stones.Select(s => s.Id == "Gem" ? s with { Enabled = false } : s)] };
        Check.False(Drawable(noGem, 4).Contains("Gem", StringComparison.Ordinal), "a disabled stone is never drawn");

        const int draws = 2400;
        foreach (int level in new[] { 1, 4 })
        {
            var weights = PlaceRules.DrawWeights(config, level);
            long total = weights.Sum(w => (long)w.Weight);
            var counts = Draw(config, level, draws);
            Check.Equal(string.Join(",", weights.Select(w => w.Stone.Id)), string.Join(",", counts.Keys.Order(StringComparer.Ordinal)), $"level {level}: every drawable stone is drawn and nothing else");
            foreach (var (stone, weight) in weights)
            {
                double expected = (double)weight / total;
                double observed = (double)counts[stone.Id] / draws;
                Check.True(Math.Abs(observed - expected) < 0.035, $"level {level}: {stone.Id} drawn {observed:P1}, configured {expected:P1}");
            }
        }
    }

    [Spec("UPG-01", "A capacity upgrade spends its Charge price for one step of capacity: regeneration settles at the old capacity first and the new room fills only by regeneration (spec 2.3)")]
    public static async Task UpgradeAddsEmptyRoom()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV4);
        var tools = new DevPlayerTools(world.Host.Context);
        Check.Ok(await tools.GrantChargeAsync(world.PlayerId, world.State().Revision, 100, CancellationToken.None), "dev: 100 Charge");
        var quote = (await world.BootstrapAsync()).Progression.CapacityUpgrade!;
        Check.Equal("30 35 40 5 False True", Text(quote.Capacity, quote.CapacityAfter, quote.Cost, quote.Step, quote.AtMaximum, quote.Affordable), "the quote: 30 -> 35 turns for 40 Charge");

        // A full wallet over a long absence: the credit stops at the old capacity; the partial interval is kept.
        world.Clock.Advance(TimeSpan.FromHours(10) + TimeSpan.FromSeconds(100));
        var upgraded = Check.Ok(await Upgrade(world, "upg01-first"), "upgrade");
        Check.Equal("30 35", Text(upgraded.TurnWallet.Current, upgraded.TurnWallet.Capacity), "capacity + 5, the new room is not filled");
        Check.Equal(world.Clock.UtcNow.AddSeconds(80), upgraded.TurnWallet.NextTurnAt, "the next turn keeps the 100 s already elapsed");
        var p = world.State().Progression;
        Check.Equal("60 100 40 1 5", Text(p.Charge, p.LifetimeCharge, p.ChargeSpent, p.CapacityUpgrades, p.CapacityGained), "Charge spent; lifetime Charge and the level are kept");
        Check.Equal(60L, upgraded.Progression.CapacityUpgrade!.Cost, "the next upgrade costs 20 more");

        world.Clock.Advance(TimeSpan.FromSeconds(79));
        Check.Equal(30, (await world.BootstrapAsync()).TurnWallet.Current, "79 s later: still 30");
        world.Clock.Advance(TimeSpan.FromSeconds(1));
        Check.Equal(31, (await world.BootstrapAsync()).TurnWallet.Current, "80 s later: the first turn of the new room");
        world.Clock.Advance(TimeSpan.FromHours(1));
        Check.Equal(35, (await world.BootstrapAsync()).TurnWallet.Current, "regeneration fills up to the new capacity, never above");

        // Not full: the turns regenerated so far are settled at the old capacity, then the empty room is added.
        await world.PlaceManyAsync(10);
        world.Clock.Advance(TimeSpan.FromSeconds((2 * 180) + 30));
        var second = Check.Ok(await Upgrade(world, "upg01-second"), "second upgrade");
        Check.Equal("27 40", Text(second.TurnWallet.Current, second.TurnWallet.Capacity), "two regenerated turns settled, five empty places added");
        Check.Equal(0L, world.State().Progression.Charge, "60 - 60");
        Check.Empty(StateInvariants.Check(world.State()), "state invariants");
    }

    [Spec("UPG-02", "Capacity upgrades are idempotent and revision checked; not enough Charge, the maximum capacity or a config without upgrades is refused and changes nothing")]
    public static async Task UpgradeRules()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV4);
        byte[] untouched = world.StateBytes();
        var poor = Check.Fails(await Upgrade(world, "upg02-poor"), GameErrorCode.NotEnoughCharge, "no Charge");
        Check.True(poor.Details is { } details && Equals(details["cost"], 40L) && Equals(details["charge"], 0L), "the refusal states the price and the balance");
        Check.True(untouched.AsSpan().SequenceEqual(world.StateBytes()), "a refused upgrade changes nothing");

        var tools = new DevPlayerTools(world.Host.Context);
        Check.Ok(await tools.GrantChargeAsync(world.PlayerId, world.State().Revision, 2400, CancellationToken.None), "dev: 2400 Charge");
        long revision = world.State().Revision;
        var first = Check.Ok(await Upgrade(world, "upg02-key-a", revision), "upgrade");
        var again = Check.Ok(await Upgrade(world, "upg02-key-a", revision), "retry with the same key");
        Check.Equal(SpecJson.Serialize(first), SpecJson.Serialize(again), "the retry returns the stored answer");
        Check.Equal(revision + 1, world.State().Revision, "applied once");
        Check.Fails(await Upgrade(world, "upg02-key-a", revision + 1), GameErrorCode.IdempotencyKeyConflict, "the same key with another payload");
        Check.Fails(await Upgrade(world, "upg02-key-b", revision), GameErrorCode.RevisionConflict, "a stale revision");

        long current = world.State().Revision;
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Upgrade(world, "upg02-double", current)));
        Check.Equal(1, results.Select(r => SpecJson.Serialize(Check.Ok(r, "double submit"))).Distinct().Count(), "a triple submit gets one answer");
        Check.Equal(40, world.State().TurnWallet.Capacity, "two upgrades in total");

        for (int i = 0; i < 12; i++)
        {
            Check.Ok(await Upgrade(world, string.Create(CultureInfo.InvariantCulture, $"upg02-n{i:D2}")), $"upgrade {i + 3}");
        }

        var max = world.State();
        Check.Equal(100, max.TurnWallet.Capacity, "14 upgrades reach the maximum capacity of 100");
        Check.Equal(20L, max.Progression.Charge, "2400 - (40 + 60 + ... + 300)");
        byte[] atMax = world.StateBytes();
        Check.Fails(await Upgrade(world, "upg02-max"), GameErrorCode.CapacityAtMaximum, "at the maximum");
        Check.True(atMax.AsSpan().SequenceEqual(world.StateBytes()), "the refusal changes nothing");
        Check.True((await world.BootstrapAsync()).Progression.CapacityUpgrade is { AtMaximum: true, Cost: null, Affordable: false }, "no further upgrade is offered");

        using var v3 = TestWorld.Create(ConfigEdit.UseV3);
        Check.Fails(await Upgrade(v3, "upg02-v3"), GameErrorCode.FeatureUnavailable, "a config without capacity upgrades");
    }

    [Spec("UPG-03", "An unbounded turn ceiling (v7): upgrades continue past the old 1,000 ceiling and the view reports no maximum")]
    public static async Task UnboundedCapacity()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV7);
        var tools = new DevPlayerTools(world.Host.Context);
        Check.Ok(await tools.GrantChargeAsync(world.PlayerId, world.State().Revision, 100_000, CancellationToken.None), "dev: 100,000 Charge");
        var document = (await world.Host.Repository.LoadAsync(world.PlayerId, CancellationToken.None))!;
        var state = document.State with
        {
            TurnWallet = document.State.TurnWallet with { Capacity = 1_000 },
            Revision = document.State.Revision + 1,
        };
        await world.Host.Repository.SaveAsync(document with { State = state }, document.State.Revision, CancellationToken.None);

        var quote = (await world.BootstrapAsync()).Progression.CapacityUpgrade!;
        Check.Equal("1000 1005", Text(quote.Capacity, quote.CapacityAfter), "1000 -> 1005 with no ceiling");
        Check.True(quote.MaxCapacity is null && !quote.AtMaximum, "the view reports no maximum");
        var answer = Check.Ok(await Upgrade(world, "upg03-first"), "an upgrade past 1,000");
        Check.Equal(1_005, answer.TurnWallet.Capacity, "capacity continued past the old ceiling");
        var after = (await world.BootstrapAsync()).Progression.CapacityUpgrade!;
        Check.True(after is { AtMaximum: false, MaxCapacity: null } && after.Cost > 0, "upgrades keep being offered");
    }

    [Spec("PFT-01", "Perfect targets come from their own seeded stream and only from templates whose stones the player can draw at the level, so every target can be met")]
    public static void PerfectGeneration()
    {
        var config = V4;
        var templates = config.PerfectTopple!.Targets;
        string Feasible(int level) => string.Join(",", templates.Where(t => PerfectTargets.IsFeasible(t, config, level)).Select(t => t.Id).Order(StringComparer.Ordinal));
        Check.Equal("gem-trio,gold-rush,rainbow,twin-fire", Feasible(1), "level 1: no Freeze or Magnet target");
        Check.Equal("gem-trio,gold-rush,rainbow,twin-fire", Feasible(2), "level 2");
        Check.Equal("cold-pair,gem-trio,gold-rush,rainbow,twin-fire", Feasible(3), "level 3 adds the Freeze target");
        Check.Equal("cold-pair,gem-trio,gold-rush,magnet-field,rainbow,twin-fire", Feasible(4), "level 4 adds the Magnet target");

        var first = PerfectTargets.Generate(config, 1, "player_pft", 0, Random)!;
        Check.Equal(SpecJson.Serialize(first), SpecJson.Serialize(PerfectTargets.Generate(config, 1, "player_pft", 0, Random)), "same player, generation and level: the same target");
        var feasible = templates.Where(t => PerfectTargets.IsFeasible(t, config, 1)).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
        var stream = Random.Create(PerfectTargets.RandomPurpose, PerfectTargets.RandomContextId("player_pft", 0));
        Check.Equal(WeightedDraw.Pick(feasible, t => t.Weight, stream).Id, first.TemplateId, "a weighted draw from the target's own stream");
        Check.Equal("perfect-0000 0", Text(first.TargetId, first.Generation), "id and generation");

        foreach (int level in new[] { 1, 4 })
        {
            var drawn = Enumerable.Range(0, 300).Select(g => PerfectTargets.Generate(config, level, "player_pft", g, Random)!).ToList();
            Check.Equal(Feasible(level), string.Join(",", drawn.Select(t => t.TemplateId).Distinct().Order(StringComparer.Ordinal)), $"level {level}: every feasible template and nothing else");
            foreach (var target in drawn)
            {
                Check.True(PerfectTargets.IsFeasible(target, config, level) && target.MinLength >= 5 && target.MinLength <= config.Sequence.MaxTechnicalLength, $"{target.TargetId}: can be met");
                Check.True(Text(target.Rewards.Single().Amount, target.Rewards.Single().RewardType, target.Charge) == "30 Coins 10", $"{target.TargetId}: a frozen copy of the v4 reward");
            }
        }

        Check.Equal(5, PerfectTargets.MinLengthOf(templates.Single(t => t.Id == "twin-fire"), config), "never below the qualifying length");
        Check.Equal(15, PerfectTargets.MinLengthOf(templates.Single(t => t.Id == "gold-rush"), config), "a template's own longer minimum");

        var player = PlayerFactory.Create("player_pft", "seq_pft", config, TestWorld.Epoch);
        var ensured = PerfectTargets.Ensure(player, config, Random);
        Check.Equal(SpecJson.Serialize(first), SpecJson.Serialize(ensured.PerfectTarget), "a new player gets generation 0");
        Check.Equal(1, ensured.Progression.PerfectGeneration, "the generation counter moves on");
        Check.True(ReferenceEquals(ensured, PerfectTargets.Ensure(ensured, config, Random)), "a player with a target keeps it");

        var stones = SpecData.Snapshot(config, ["Fire", "Gold", "Fire", "Fire", "Gem"]).Sequence.Stones;
        PerfectTarget Target(string kind, string? stoneId, int count, int minLength) => new("perfect-0001", 1, "spec", "Spec", kind, stoneId, count, minLength, [new RewardAmount("Coins", 1)], 0);
        string Evaluate(PerfectTarget target)
        {
            var e = PerfectTargets.Evaluate(target, stones);
            return Text(e.Current, e.Needed, e.Satisfied);
        }

        Check.Equal("2 2 True", Evaluate(Target(PerfectTargetKinds.Adjacent, "Fire", 2, 5)), "two Fire stones in a row");
        Check.Equal("2 3 False", Evaluate(Target(PerfectTargetKinds.Adjacent, "Fire", 3, 5)), "the longest Fire run is 2");
        Check.Equal("3 3 True", Evaluate(Target(PerfectTargetKinds.DistinctTypes, null, 3, 5)), "three stone types");
        Check.Equal("1 2 False", Evaluate(Target(PerfectTargetKinds.CountAtLeast, "Gold", 2, 5)), "one Gold of two");
        Check.Equal("2 2 False", Evaluate(Target(PerfectTargetKinds.Adjacent, "Fire", 2, 6)), "met, but the sequence is shorter than the target needs");
    }

    [Spec("PFT-02", "A qualifying TOPPLE that meets the target claims it once: its reward as Perfect ledger entries, its Charge, one bonus stage and a new target; an unmet or too short TOPPLE keeps the target")]
    public static void PerfectClaim()
    {
        var config = V4;
        var target = new PerfectTarget("perfect-0003", 3, "gold-rush", "Gold rush", PerfectTargetKinds.CountAtLeast, "Gold", 4, 6, [new RewardAmount("Coins", 30)], 10);
        var progress = ProgressSnapshot.Start(config) with { PerfectTarget = target, PerfectGeneration = 4 };
        var snapshot = Snapshot(config, ["Gold", "Gem", "Gold", "Mystery", "Gold", "Gold"], progress);
        var outcome = ToppleResolver.Resolve(snapshot, config, "run_pft_met", Random);
        var p = outcome.Progress!;
        Check.True(p.Perfect is { Satisfied: true, Claimed: true, Current: 4, Needed: 4 }, "met and claimed");
        Check.Equal(
            "30 Coins perfect-0003 perfect:gold-rush True",
            string.Join("; ", outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Perfect).Select(e => Text(e.Amount, e.RewardType, e.SourceId, e.RuleId, e.IsGuaranteed))),
            "the frozen reward, once, guaranteed");
        Check.Equal("10 " + (p.Charge.Base + 10).ToString(CultureInfo.InvariantCulture), Text(p.Charge.Perfect, p.Charge.Total), "the Perfect Charge on top of the TOPPLE's own Charge");
        Check.Equal(SpecJson.Serialize(PerfectTargets.Generate(config, p.LevelAfter, SpecData.PlayerId, 4, Random)), SpecJson.Serialize(p.NextPerfectTarget), "the next target: generation 4 of the active config");
        Check.Equal("perfect-0004", p.NextPerfectTarget!.TargetId, "the next id");
        Check.Equal("Perfect:perfect-0003", string.Join(",", outcome.AnimationTimeline.Events.Where(e => e.Kind == TimelineEventKinds.BonusStage).Select(e => e.OutcomeId)), "one bonus stage");
        var commit = Commit(config, snapshot, outcome);
        Check.Empty(StateInvariants.Check(commit.Run), "run invariants");
        Check.Empty(StateInvariants.Check(commit.State), "state invariants");
        Check.Equal("1 5 perfect-0004", Text(commit.State.Progression.PerfectClaims, commit.State.Progression.PerfectGeneration, commit.State.PerfectTarget!.TargetId), "claimed once; the new target is the player's");

        foreach (var (name, stones) in new (string Name, string[] Stones)[]
        {
            ("three Gold", ["Gold", "Gem", "Gold", "Mystery", "Gold", "Gem"]),
            ("four Gold in five stones, the target needs six", ["Gold", "Gold", "Mystery", "Gold", "Gold"]),
            ("four Gold below the qualifying length", ["Gold", "Gold", "Gold", "Gold"]),
        })
        {
            var kept = ToppleResolver.Resolve(Snapshot(config, stones, progress), config, "run_pft_kept", Random);
            Check.True(kept.Progress!.Perfect is { Claimed: false } && kept.Progress.Charge.Perfect == 0, $"{name}: not claimed");
            Check.False(kept.RewardLedger.Any(e => e.SourceType == LedgerSourceTypes.Perfect), $"{name}: no Perfect grant");
            Check.Equal(SpecJson.Serialize(target), SpecJson.Serialize(kept.Progress.NextPerfectTarget), $"{name}: the target is kept; it never expires");
        }
    }

    [Spec("PFT-03", "Through the use cases a met target is claimed, replaced and persisted; the validator and /admin/config/validate report impossible Perfect targets")]
    public static async Task PerfectThroughUseCases()
    {
        using (var world = TestWorld.Create(c =>
        {
            ConfigEdit.UseV4(c);
            c["perfectTopple"]!["targets"] = JsonNode.Parse("""[{ "id": "duo", "displayName": "Duo", "kind": "DistinctTypes", "count": 2, "weight": 1 }]""");
        }))
        {
            var boot = await world.BootstrapAsync();
            Check.Equal("perfect-0000", boot.Progression.PerfectTarget!.Target.TargetId, "a new player has a target");
            Check.Equal("2 different stone types (5+ stones)", boot.Progression.PerfectTarget.Description, "its description");
            await world.PlaceManyAsync(5);
            Check.True(world.State().ActiveSequence.Stones.Select(s => s.DefinitionId).Distinct().Count() >= 2, "the five stones hold two types");
            var run = Check.Ok(await world.ToppleAsync(), "topple");
            Check.True(run.Progress!.Perfect is { Claimed: true }, "claimed");
            Check.Equal(30L, run.Ledger.Where(e => e.SourceType == LedgerSourceTypes.Perfect).Sum(e => e.Amount), "30 Coins");
            var state = world.State();
            Check.Equal("perfect-0001 1 2", Text(state.PerfectTarget!.TargetId, state.Progression.PerfectClaims, state.Progression.PerfectGeneration), "the next target is persisted");
            world.Restart();
            Check.Equal("perfect-0001", (await world.BootstrapAsync()).Progression.PerfectTarget!.Target.TargetId, "and kept across a restart");
        }

        var v4 = V4;
        var magnetOff = v4 with { Stones = [.. v4.Stones.Select(s => s.Id == "Magnet" ? s with { Enabled = false } : s)] };
        ConfigCases.ExpectSemanticIssue(GameConfigValidator.Validate(magnetOff), "perfectTopple.targets[5]", "a target of a disabled stone", "impossible Perfect target 'magnet-field'");
        var rainbow = magnetOff with { PerfectTopple = magnetOff.PerfectTopple! with { Targets = [.. magnetOff.PerfectTopple.Targets.Select(t => t.Id == "rainbow" ? t with { Count = 10 } : t)] } };
        ConfigCases.ExpectSemanticIssue(GameConfigValidator.Validate(rainbow), "perfectTopple.targets[3]", "more stone types than can be drawn", "impossible Perfect target 'rainbow'");
        var lateOnly = v4 with { PerfectTopple = v4.PerfectTopple! with { Targets = [.. v4.PerfectTopple.Targets.Where(t => t.Id == "magnet-field")] } };
        ConfigCases.ExpectSemanticIssue(GameConfigValidator.Validate(lateOnly), "perfectTopple.targets", "only targets of later levels", "no target is possible at the starting level");

        using var admin = TestWorld.Create(ConfigEdit.UseV4, start: false);
        await using var server = await TestServer.StartAsync(admin, devAdmin: true);
        var document = new JsonObject();
        ConfigEdit.UseV4(document);
        ConfigEdit.Stone(document, "Magnet")["enabled"] = false;
        var (status, body, _) = await server.SendAsync(() => server.PostAsync("/api/v1/admin/config/validate", document.ToJsonString(), null));
        Check.Equal(200, status, "validate a posted config");
        var report = JsonNode.Parse(body)!;
        Check.False(report["isValid"]!.GetValue<bool>(), "an impossible target makes the config invalid");
        Check.True(
            report["reports"]![0]!["issues"]!.AsArray().Any(i => i!["message"]!.GetValue<string>().Contains("impossible Perfect target 'magnet-field'", StringComparison.Ordinal)),
            "the endpoint reports the impossible target: " + body);
    }

    [Spec("LEG-01", "A Legacy stone hides a token at PLACE and reveals a positive item from the run's own stream at a qualifying TOPPLE; ranks rise by one up to the cap, then become surplus Charge")]
    public static void LegacyDrops()
    {
        var config = V4;
        var snapshot = Snapshot(config, ["Gold", "Legacy", "Gem", "Gold", "Legacy"]);
        Check.True(snapshot.Sequence.Stones.Where(LegacyItems.IsLegacy).All(s => s.HiddenResolutionToken is not null), "Legacy stones carry a hidden token");
        var outcome = ToppleResolver.Resolve(snapshot, config, "run_leg", Random);
        var drops = outcome.Progress!.LegacyDrops;
        Check.Equal("1,4", string.Join(",", drops.Select(d => d.Position)), "one drop per Legacy stone");
        var pool = config.Legacy!.Pool.OrderBy(e => e.ItemId, StringComparer.Ordinal).ToList();
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var drop in drops)
        {
            var stone = snapshot.Sequence.Stones[drop.Position];
            var stream = Random.Create(LegacyItems.RandomPurpose, $"{ToppleResolver.RandomContextId("run_leg")}|{stone.InstanceId}|{stone.HiddenResolutionToken}");
            Check.Equal(WeightedDraw.Pick(pool, e => e.Weight, stream).ItemId, drop.ItemId, $"drop {drop.Position}: drawn from its own stream");
            int before = ranks.GetValueOrDefault(drop.ItemId);
            Check.Equal(Text(before, before + 1, 0), Text(drop.RankBefore, drop.RankAfter, drop.SurplusCharge), $"drop {drop.Position}: one rank up");
            ranks[drop.ItemId] = before + 1;
        }

        Check.Equal(string.Join(",", drops.Select(d => d.ItemId)), string.Join(",", outcome.AnimationTimeline.Events.Where(e => e.Kind == TimelineEventKinds.LegacyReveal).Select(e => e.OutcomeId)), "each drop is revealed at its stone");
        var commit = Commit(config, snapshot, outcome);
        Check.Empty(StateInvariants.Check(commit.Run), "run invariants");
        Check.Equal(string.Join(",", ranks.Select(r => $"{r.Key}:{r.Value}")), string.Join(",", commit.State.Inventory.Select(i => $"{i.ItemId}:{i.Rank}")), "the inventory");
        Check.Equal(string.Join(",", ranks.Keys), string.Join(",", commit.State.LegacyLoadout), "new items fill free loadout slots");
        string json = SpecJson.Serialize(ViewMapper.ToToppleResponse(commit.Run));
        Check.False(snapshot.Sequence.Stones.Any(s => s.HiddenResolutionToken is { } token && json.Contains(token, StringComparison.Ordinal)), "the hidden token never reaches the client");

        var maxed = ProgressSnapshot.Start(config) with { Inventory = [.. config.Legacy.Items.Select(i => new LegacyItemStack(i.Id, i.MaxRank))] };
        var surplus = ToppleResolver.Resolve(Snapshot(config, ["Gold", "Legacy", "Gem", "Gold", "Legacy"], maxed), config, "run_leg", Random).Progress!;
        Check.True(surplus.LegacyDrops.All(d => d.RankAfter == d.RankBefore && d.SurplusCharge == 8), "an item at its highest rank becomes 8 Charge instead: no infinite stack");
        Check.Equal(16, surplus.Charge.Legacy, "surplus Charge in the award");
        Check.Equal(surplus.Charge.Base + 16, surplus.Charge.Total, "on top of the capped formula");

        var tooShort = ToppleResolver.Resolve(Snapshot(config, ["Legacy", "Gold", "Legacy"]), config, "run_leg_short", Random).Progress!;
        Check.True(tooShort.LegacyDrops.Count == 0 && tooShort.Charge.Total == 0, "below the qualifying length nothing drops");
    }

    [Spec("LEG-02", "The Legacy loadout is locked into a sequence by its first PLACE and changes only while the sequence is empty: unknown, unowned, duplicate or too many items are refused, and changes are idempotent and revision checked")]
    public static async Task LoadoutRules()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV4);
        var tools = new DevPlayerTools(world.Host.Context);
        foreach (string item in new[] { "GoldenLegacy", "LightningLegacy", "WildLegacy", "ChainLegacy" })
        {
            Check.Ok(await tools.GiveLegacyItemAsync(world.PlayerId, world.State().Revision, item, CancellationToken.None), $"dev: {item}");
        }

        long revision = world.State().Revision;
        var set = Check.Ok(await Loadout(world, "leg02-key-a", revision, "GoldenLegacy", "WildLegacy"), "equip two items");
        Check.Equal("GoldenLegacy,WildLegacy", string.Join(",", set.Progression.Loadout), "the loadout");
        Check.True(set.Progression.LoadoutEditable && set.Progression.LoadoutSlots == 3, "editable, three slots");
        Check.Equal(SpecJson.Serialize(set), SpecJson.Serialize(Check.Ok(await Loadout(world, "leg02-key-a", revision, "GoldenLegacy", "WildLegacy"), "retry")), "a retry returns the stored answer");
        Check.Fails(await Loadout(world, "leg02-key-a", revision + 1, "GoldenLegacy"), GameErrorCode.IdempotencyKeyConflict, "the same key with another loadout");
        Check.Fails(await Loadout(world, "leg02-key-b", revision, "GoldenLegacy"), GameErrorCode.RevisionConflict, "a stale revision");

        byte[] before = world.StateBytes();
        foreach (var (what, items) in new (string What, string[] Items)[]
        {
            ("an unknown item", ["GoldenLegacy", "Nope"]),
            ("an item not in the inventory", ["LuckyLegacy"]),
            ("a duplicate", ["GoldenLegacy", "GoldenLegacy"]),
            ("more items than slots", ["GoldenLegacy", "LightningLegacy", "WildLegacy", "ChainLegacy"]),
        })
        {
            Check.Fails(await Loadout(world, world.NextKey("leg02-bad"), world.State().Revision, items), GameErrorCode.ValidationFailed, what);
        }

        Check.True(before.AsSpan().SequenceEqual(world.StateBytes()), "refused loadouts change nothing");
        Check.Ok(await world.PlaceAsync(), "first PLACE");
        Check.Equal("GoldenLegacy:1,WildLegacy:1", string.Join(",", world.State().ActiveSequence.LockedLegacyLoadout!.Select(s => $"{s.ItemId}:{s.Rank}")), "the first PLACE locks the loadout with its ranks");
        Check.Fails(await Loadout(world, "leg02-locked", world.State().Revision), GameErrorCode.SequenceNotEmpty, "no change once the sequence has a stone");
        Check.False((await world.BootstrapAsync()).Progression.LoadoutEditable, "the bootstrap says so");

        Check.Ok(await tools.GiveLegacyItemAsync(world.PlayerId, world.State().Revision, "GoldenLegacy", CancellationToken.None), "dev: a second Golden rank mid-sequence");
        await world.PlaceManyAsync(5);
        Check.Equal("GoldenLegacy:1,WildLegacy:1", string.Join(",", world.State().ActiveSequence.LockedLegacyLoadout!.Select(s => $"{s.ItemId}:{s.Rank}")), "later PLACEs keep the locked ranks");
        var run = Check.Ok(await world.ToppleAsync(), "topple");
        Check.Equal("GoldenLegacy:1,WildLegacy:1", string.Join(",", run.Progress!.Loadout.Select(s => $"{s.ItemId}:{s.Rank}")), "the TOPPLE resolves with the locked loadout");
        Check.Ok(await Loadout(world, "leg02-after", world.State().Revision), "after the TOPPLE the empty sequence can change it again (here: clear it)");
        Check.Equal(0, world.State().LegacyLoadout.Count, "cleared");

        using var v3 = TestWorld.Create(ConfigEdit.UseV3);
        Check.Fails(await Loadout(v3, "leg02-v3", v3.State().Revision), GameErrorCode.FeatureUnavailable, "a config without Legacy items");
    }

    [Spec("LEG-03", "Legacy effects are exact and capped: Golden pays a capped share of the base Coins, Lightning strikes harder, Wild is drawn more, Chain replays one more stone, Lucky rolls a positive extra")]
    public static void LegacyEffects()
    {
        var config = V4;
        LegacySlot Slot(string itemId, int rank) => new(itemId, rank, config.Legacy!.FindItem(itemId)!.DisplayName);
        string Golden(int golds, int rank)
        {
            var outcome = Resolve(config, Enumerable.Repeat("Gold", golds), loadout: [Slot("GoldenLegacy", rank)]);
            return string.Join(";", outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Legacy).Select(e => Text(e.Amount, e.RewardType, e.SourceId, e.RuleId, e.IsGuaranteed)));
        }

        Check.Equal("30 Coins GoldenLegacy legacy:GoldenLegacy True", Golden(30, 2), "rank 2: 10% of 300 base Coins");
        Check.Equal("40 Coins GoldenLegacy legacy:GoldenLegacy True", Golden(60, 2), "rank 2: 60 capped at 40");
        Check.Equal("5 Coins GoldenLegacy legacy:GoldenLegacy True", Golden(10, 1), "rank 1: 5% of 100 (combo Coins are not base rewards)");
        Check.Equal(string.Empty, Golden(4, 3), "no bonus below the qualifying length");

        var strike = Resolve(config, ["Gold", "Lightning"], loadout: [Slot("LightningLegacy", 2)]);
        Check.Equal(150, strike.Reactions.Single().StrengthPercent, "Lightning 100% + 2 x 25");
        Check.Equal(15L, strike.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Reaction).Sum(e => e.Amount), "150% of 10 Coins (boosts apply at any length)");

        var wild = PlaceRules.DrawWeights(config, 1, [Slot("WildLegacy", 3)]).Single(w => w.Stone.Id == "Wild").Weight;
        Check.Equal(9, wild, "Wild weight 6 + 3 x 1");

        string Replays(params LegacySlot[] loadout) =>
            string.Join(",", Resolve(config, ["Gold", "Gem", "Gold", "Gem", "Chain"], loadout: loadout).Reactions.Single().TargetPositions);
        Check.Equal("3,2", Replays(), "a Chain replays two stones");
        Check.Equal("3,2,1", Replays(Slot("ChainLegacy", 1)), "Chain Legacy: one more");

        var won = new List<RewardLedgerEntry>();
        int lost = 0;
        for (int i = 0; i < 40; i++)
        {
            string runId = string.Create(CultureInfo.InvariantCulture, $"run_lucky{i:D2}");
            var outcome = Resolve(config, ["Gold", "Gem", "Gold", "Mystery", "Gold"], loadout: [Slot("LuckyLegacy", 3)], runId: runId);
            var roll = outcome.Progress!.LuckyRolls.Single();
            int expected = (int)Random.Create(LegacyItems.RandomPurpose, $"{ToppleResolver.RandomContextId(runId)}|lucky|LuckyLegacy").NextInt64(100);
            Check.Equal(Text(expected, 30, expected < 30), Text(roll.Roll, roll.ChancePercent, roll.Won), $"{runId}: a 30% roll from the run's own stream");
            var extra = outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Legacy).ToList();
            if (roll.Won)
            {
                var entry = extra.Single();
                var range = config.FindPool("mystery-basic")!.Outcomes.Single(o => o.Id == roll.OutcomeId);
                Check.True(entry.RuleId == $"legacy:LuckyLegacy:{roll.OutcomeId}" && !entry.IsGuaranteed && entry.Amount >= range.MinimumValue && entry.Amount <= range.MaximumValue && entry.Amount > 0, $"{runId}: a positive extra inside its range");
                won.Add(entry);
            }
            else
            {
                Check.Empty(extra, $"{runId}: a lost roll grants nothing");
                lost++;
            }
        }

        Check.True(won.Count > 0 && lost > 0, $"some rolls win and some lose ({won.Count} won)");
        var preview = SequencePreviewRules.Build(Snapshot(config, ["Gold", "Gem"], loadout: [Slot("LuckyLegacy", 3)]).Sequence, config).Progression!;
        Check.Equal("LuckyLegacy 30 coins-bonus,gems-bonus", Text(preview.Lucky.Single().ItemId, preview.Lucky.Single().ChancePercent, string.Join(",", preview.Lucky.Single().Outcomes.Select(o => o.OutcomeId))), "the preview shows the chance and the possible outcomes");
    }

    [Spec("FRZ-01", "Freeze stones bank a capped bonus at a qualifying TOPPLE; the next qualifying TOPPLE pays the whole bank once; a shorter TOPPLE keeps it; the dev simulation reports the capped bank")]
    public static void FreezeBank()
    {
        var config = V4;
        string Bank(FrozenChange f) => string.Join(" | ", new[] { f.BankBefore, f.Paid, f.Banked, f.BankAfter }.Select(list => string.Join("+", list.Select(a => $"{a.Amount} {a.RewardType}"))));
        var two = Resolve(config, ["Gold", "Freeze", "Gem", "Freeze", "Gold"]);
        Check.Equal(" |  | 30 Coins | 30 Coins", Bank(two.Progress!.Frozen), "two Freeze stones bank 2 x 15 Coins");
        Check.False(two.RewardLedger.Any(e => e.SourceType == LedgerSourceTypes.Frozen), "banking pays nothing yet");
        var four = Resolve(config, ["Freeze", "Freeze", "Gold", "Freeze", "Freeze"]);
        Check.Equal(" |  | 60 Coins | 45 Coins", Bank(four.Progress!.Frozen), "the bank never holds more than 45 Coins");

        var banked = ProgressSnapshot.Start(config) with { FrozenBank = [new RewardAmount("Coins", 45)] };
        var payout = Resolve(config, ["Gold", "Gem", "Gold", "Freeze", "Gem"], banked);
        Check.Equal("45 Coins | 45 Coins | 15 Coins | 15 Coins", Bank(payout.Progress!.Frozen), "paid in full, then refilled by this TOPPLE's Freeze stone");
        Check.Equal(
            "45 Coins frozen frozen:payout True",
            string.Join(";", payout.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Frozen).Select(e => Text(e.Amount, e.RewardType, e.SourceId, e.RuleId, e.IsGuaranteed))),
            "one guaranteed Frozen grant");
        var kept = Resolve(config, ["Freeze", "Gold", "Freeze"], banked);
        Check.Equal("45 Coins |  |  | 45 Coins", Bank(kept.Progress!.Frozen), "a 3-stone TOPPLE neither pays nor banks");
        Check.False(kept.RewardLedger.Any(e => e.SourceType == LedgerSourceTypes.Frozen), "nothing paid");

        var snapshot = Snapshot(config, ["Gold", "Gem", "Gold", "Freeze", "Gem"], banked);
        var commit = Commit(config, snapshot, ToppleResolver.Resolve(snapshot, config, "run_frz", Random));
        Check.Equal("15 Coins", string.Join("+", commit.State.Progression.FrozenBank.Select(a => $"{a.Amount} {a.RewardType}")), "the player keeps the new bank");
        Check.Empty(StateInvariants.Check(commit.Run), "run invariants");
        var preview = SequencePreviewRules.Build(snapshot.Sequence, config, banked).Progression!.Frozen;
        Check.Equal("45 45 15 45 1", Text(preview.Bank.Single().Amount, preview.Payout.Single().Amount, preview.Banked.Single().Amount, preview.BankCap.Single().Amount, preview.FreezeStones), "the preview shows the payout and what this sequence banks");

        // 300-stone sequences hold about nine Freeze stones; the dev simulation reports what the bank keeps, never above its cap.
        long cap = config.FindAbility(KnownAbilities.FreezeBank)!.Freeze!.BankCap.Single(c => c.RewardType == "Coins").Amount;
        var simulated = DevSimulator.Run(config, new DevSimulationRequest(20, 300, 1) { Level = 3 }, DevRandom.ForSeed(1)).Progression!;
        Check.True(
            simulated.FrozenBanked.Count > 0 && simulated.FrozenBanked.All(f => f.Average <= cap),
            $"the dev simulation's Freeze bank stays within the {cap} Coins cap: {string.Join(", ", simulated.FrozenBanked.Select(f => $"{f.Average:F1} {f.RewardType}"))}");
    }

    [Spec("MAG-01", "Magnet copies a share of its eligible neighbours' own grants, nearest and left first, as one ReactionBurst and one ChainReaction event; Mystery copies are bonuses; forged pulls are refused")]
    public static void MagnetPulls()
    {
        var config = V4;
        var outcome = Resolve(config, ["Gold", "Magnet", "Gem"]);
        var burst = outcome.Reactions.Single();
        Check.Equal("MagnetPull 1 d1 [0,2] 50%", $"{burst.AbilityId} {burst.SourcePosition} d{burst.Depth} [{string.Join(",", burst.TargetPositions)}] {burst.StrengthPercent}%", "one firing on both neighbours, left first");
        Check.Equal("5 Coins@0 True, 1 Gems@2 True", Grants(outcome), "half of 10 Coins and half of 1 Gem (never below 1), guaranteed");
        Check.True(outcome.AbilityEvents.Where(a => a.Depth >= 1).All(a => a.RuleId == ToppleEngine.PullRule), "pull effects");
        var events = outcome.AnimationTimeline.Events.Where(e => e.Kind == TimelineEventKinds.ChainReaction).ToList();
        Check.Equal("MagnetPull 1 [0,2] d1", string.Join(";", events.Select(e => $"{e.AbilityId} {e.Position} [{string.Join(",", e.TargetPositions!)}] d{e.Depth}")), "exactly one ChainReaction event, with the burst's source, depth and targets");

        Check.Equal("1,3", string.Join(",", Resolve(config, ["Gold", "Gem", "Magnet", "Gold"]).Reactions.Single().TargetPositions), "radius 1: the left neighbour first");
        Check.Empty(Resolve(config, ["Fire", "Magnet", "Wild"]).Reactions.Where(r => r.AbilityId == KnownAbilities.MagnetPull).Select(r => r.SourcePosition), "no eligible neighbour: no firing");

        var mystery = Resolve(config, ["Mystery", "Magnet"]);
        var revealed = mystery.MysteryResolutions.Single();
        Check.Equal($"{ToppleEngine.Scale(revealed.Amount, 50)} {revealed.RewardType}@0 False", Grants(mystery), "a copy of the revealed Mystery outcome, a bonus known only at TOPPLE");
        var preview = SequencePreviewRules.Build(Snapshot(config, ["Mystery", "Magnet"]).Sequence, config);
        Check.True(preview.Possible.Any(b => b.Source == SequencePreviewRules.ReactionSource && b.PoolId == "mystery-basic" && b.Outcomes.All(o => o.MinimumValue >= 1)), "the preview lists the Mystery copy as a possible bonus");

        var struck = Resolve(config, ["Lightning", "Gold", "Magnet"]);
        Check.Equal("10 Coins@1 True, 5 Coins@1 True", Grants(struck), "Lightning doubles the Gold; the Magnet copies only the Gold's own 10 Coins, never another reaction");

        var replayed = Resolve(config, ["Gold", "Magnet", "Chain"]);
        Check.Equal(
            "MagnetPull@1 d1 [0], ChainReplay@2 d1 [1,0], MagnetPull@1 d2 [0]",
            string.Join(", ", replayed.Reactions.Select(r => $"{r.AbilityId}@{r.SourcePosition} d{r.Depth} [{string.Join(",", r.TargetPositions)}]")),
            "a Chain replays the Magnet, which pulls again one level deeper");

        var snapshot = Snapshot(config, ["Gold", "Magnet", "Gem"]);
        var run = Commit(config, snapshot, ToppleResolver.Resolve(snapshot, config, "run_mag", Random)).Run;
        Check.Empty(StateInvariants.Check(run), "run invariants");
        Check.Equal(run.OutcomeHash, OutcomeHasher.Compute(run), "the hash recomputes");
        var pull = run.RewardLedger.First(e => e.SourceType == LedgerSourceTypes.Reaction);
        var forged = run with { RewardLedger = [.. run.RewardLedger.Select(e => e == pull ? e with { SourceId = run.Stones[2].InstanceId } : e)] };
        Check.True(StateInvariants.Check(forged).Any(v => v.Contains("executed reaction effect", StringComparison.Ordinal)), "a pull moved to another stone is refused");
        Check.True(StateInvariants.Check(run with { Reactions = [] }).Any(v => v.Contains("belong to a firing", StringComparison.Ordinal)), "a pull without its firing is refused");
        Check.NotEqual(run.OutcomeHash, OutcomeHasher.Compute(run with { Reactions = [] }), "the hash seals the firing");
    }

    [Spec("SPL-01", "Splitter pushes a share of its own base rewards to the next two stones, never more; deterministic, capped and sealed by the run hash")]
    public static void SplitterPushes()
    {
        var shipped = ConfigCases.Repo.Find("v11")!;
        var splitter = shipped.FindStone("splitter")! with { Enabled = true, UnlockLevel = 1 };
        var config = shipped with { Stones = [.. shipped.Stones.Where(s => s.Id != "splitter"), splitter] };

        var outcome = Resolve(config, ["Gold", "splitter", "Gem", "Gold"]);
        var burst = outcome.Reactions.Single();
        Check.Equal("Splitter 1 d1 [2,3] 50%", $"{burst.AbilityId} {burst.SourcePosition} d{burst.Depth} [{string.Join(",", burst.TargetPositions)}] {burst.StrengthPercent}%", "forward split to the next two stones");
        var split = outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Reaction).Select(e => $"{e.Amount} {e.RewardType}@{e.SourceId.Split('.')[^1]} {e.IsGuaranteed}").ToList();
        Check.Equal("2 Coins@2 True;2 Coins@3 True", string.Join(";", split), "half of the Splitter base (5 Coins, floor) at each branch");
        Check.True(outcome.AbilityEvents.Where(a => a.Depth >= 1).All(a => a.RuleId == ToppleEngine.SplitRule), "split effects use the split rule");

        var limited = Resolve(config, ["Gold", "splitter", "Gem", "Gold", "Gem"]);
        Check.Equal("2,3", string.Join(",", limited.Reactions.Single().TargetPositions), "never beyond Targets");
        Check.Empty(Resolve(config, ["Gold", "splitter"]).Reactions.Where(r => r.AbilityId == KnownAbilities.Splitter), "no forward stone: no firing");

        var snapshot = Snapshot(config, ["Gold", "splitter", "Gem", "Gold"]);
        var run = Commit(config, snapshot, ToppleResolver.Resolve(snapshot, config, "run_split", Random)).Run;
        Check.Empty(StateInvariants.Check(run), "run invariants");
        Check.Equal(run.OutcomeHash, OutcomeHasher.Compute(run), "the hash recomputes");
        Check.True(StateInvariants.Check(run with { Reactions = [] }).Any(v => v.Contains("belong to a firing", StringComparison.Ordinal)), "a split without its firing is refused");
    }


    [Spec("MUL-01", "The Topple Multiplier applies its value from before the TOPPLE to eligible types only, from the sequence's own grants (never itself or another bonus), and rises one step per qualifying TOPPLE with a combo up to x1.5")]
    public static void Multiplier()
    {
        var config = V4;
        var rules = config.Progression.Multiplier!;
        Check.Equal("200 5000 Coins", Text(rules.StepBasisPoints, rules.MaxBonusBasisPoints, string.Join(",", rules.EligibleRewardTypes)), "v4: +2% per step, at most x1.5, Coins only");
        var target = new PerfectTarget("perfect-0000", 0, "gold-rush", "Gold rush", PerfectTargetKinds.CountAtLeast, "Gold", 3, 5, [new RewardAmount("Coins", 30)], 10);
        var progress = ProgressSnapshot.Start(config) with
        {
            MultiplierBonusBasisPoints = 1000,
            FrozenBank = [new RewardAmount("Coins", 45)],
            PerfectTarget = target,
            PerfectGeneration = 1,
        };
        var outcome = Resolve(config, ["Gold", "Gold", "Gold", "Gem", "Gem"], progress);
        var p = outcome.Progress!;
        Check.Equal(
            "Frozen 45 Coins, Perfect 30 Coins, Multiplier 3 Coins",
            string.Join(", ", outcome.RewardLedger.Where(e => LedgerSourceTypes.IsProgression(e.SourceType)).Select(e => $"{e.SourceType} {e.Amount} {e.RewardType}")),
            "x1.10 of the sequence's own 35 Coins (30 base + 5 combo) is 3; the Freeze and Perfect Coins are not multiplied, and Gems not at all");
        Check.Equal("Frozen:frozen,Perfect:perfect-0000,Multiplier:multiplier", string.Join(",", outcome.AnimationTimeline.Events.Where(e => e.Kind == TimelineEventKinds.BonusStage).Select(e => e.OutcomeId)), "one bonus stage per source, in ledger order");
        Check.Equal("1000 1200", Text(p.MultiplierBasisPoints, p.MultiplierAfterBasisPoints), "the TOPPLE used x1.10, then a paid combo raised it to x1.12");
        var run = Commit(config, Snapshot(config, ["Gold", "Gold", "Gold", "Gem", "Gem"], progress), outcome).Run;
        Check.Empty(StateInvariants.Check(run), "run invariants");
        var inflated = run with { RewardLedger = [.. run.RewardLedger.Select(e => e.SourceType == LedgerSourceTypes.Multiplier ? e with { Amount = e.Amount + 8 } : e)] };
        Check.True(StateInvariants.Check(inflated).Any(v => v.Contains("multiplier's share", StringComparison.Ordinal)), "a multiplier computed from other bonuses is refused");

        int After(string[] stones, int before) => Resolve(config, stones, ProgressSnapshot.Start(config) with { MultiplierBonusBasisPoints = before }).Progress!.MultiplierAfterBasisPoints;
        string[] noCombo = ["Gold", "Gold", "Mystery", "Gold", "Gold"];
        string[] combo = ["Gold", "Gold", "Gold", "Gem", "Gem"];
        Check.Equal(0, After(noCombo, 0), "no paid combo: no step");
        Check.Equal(200, After(combo, 0), "a paid combo: one step");
        Check.Equal(5000, After(combo, 4900), "capped at x1.5");
        Check.Equal(5000, After(combo, 5000), "stays at the cap");
        var tooShort = Resolve(config, ["Gold", "Gold", "Gold"], ProgressSnapshot.Start(config) with { MultiplierBonusBasisPoints = 1000 });
        Check.True(tooShort.Progress!.MultiplierAfterBasisPoints == 1000 && !tooShort.RewardLedger.Any(e => e.SourceType == LedgerSourceTypes.Multiplier), "below the qualifying length: no multiplier grant and no step, even with a combo");

        var mystery = Resolve(config, ["Mystery", "Gold", "Mystery", "Gold", "Gold"], ProgressSnapshot.Start(config) with { MultiplierBonusBasisPoints = 5000 });
        var own = mystery.RewardLedger.Where(e => e.RewardType == "Coins" && e.SourceType is LedgerSourceTypes.Stone or LedgerSourceTypes.Mystery or LedgerSourceTypes.Combo or LedgerSourceTypes.Reaction).ToList();
        var multiplied = mystery.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Multiplier).ToList();
        Check.Equal(ProgressionStage.Share(own.Where(e => e.IsGuaranteed).Sum(e => e.Amount), 5000), multiplied.Where(e => e.IsGuaranteed).Sum(e => e.Amount), "the guaranteed share comes from guaranteed grants");
        Check.Equal(ProgressionStage.Share(own.Sum(e => e.Amount), 5000), multiplied.Sum(e => e.Amount), "the whole share is floor(own Coins x 0.5)");
    }

    [Spec("PRV-03", "The preview's progression is exact: guaranteed totals, Charge, Freeze payout, Legacy bonus, Perfect claim and multiplier share equal what TOPPLE grants")]
    public static void ProgressionPreviewExact()
    {
        var config = V4;
        string[] ids = [.. config.Stones.Select(s => s.Id)];
        var random = new Random(20260404);
        var target = new PerfectTarget("perfect-0002", 2, "gem-trio", "Gem trio", PerfectTargetKinds.CountAtLeast, "Gem", 2, 6, [new RewardAmount("Coins", 30)], 10);
        LegacySlot[] loadout = [new("GoldenLegacy", 2, "Golden Legacy"), new("LightningLegacy", 1, "Lightning Legacy"), new("LuckyLegacy", 1, "Lucky Legacy")];
        var progress = ProgressSnapshot.Start(config) with
        {
            Level = 4,
            LifetimeCharge = 340,
            MultiplierBonusBasisPoints = 800,
            FrozenBank = [new RewardAmount("Coins", 30)],
            PerfectTarget = target,
            PerfectGeneration = 3,
            Inventory = [new("GoldenLegacy", 2), new("LightningLegacy", 1), new("LuckyLegacy", 1)],
        };
        int claims = 0;
        int qualifying = 0;
        for (int i = 0; i < 60; i++)
        {
            var stones = Enumerable.Range(0, random.Next(1, 41)).Select(_ => ids[random.Next(ids.Length)]).ToList();
            var snapshot = Snapshot(config, stones, progress, loadout, string.Create(CultureInfo.InvariantCulture, $"seq_prv3_{i:D2}"));
            var preview = SequencePreviewRules.Build(snapshot.Sequence, config, progress);
            var outcome = ToppleResolver.Resolve(snapshot, config, string.Create(CultureInfo.InvariantCulture, $"run_prv3_{i:D2}"), Random);
            var p = outcome.Progress!;
            var pr = preview.Progression!;
            string where = $"case {i} ({stones.Count} stones)";
            IReadOnlyList<RewardAmount> Sum(Func<RewardLedgerEntry, bool> filter) =>
                WalletMath.Sum(outcome.RewardLedger.Where(filter).Select(e => new RewardAmount(e.RewardType, e.Amount)));
            Check.Equal(Amounts(Sum(e => e.IsGuaranteed)), Amounts(preview.Guaranteed), $"{where}: guaranteed totals");
            var c = p.Charge;
            var pc = pr.Charge;
            Check.Equal(Text(c.Qualifying, c.Completion, c.LengthScore, c.ComboTierPoints, c.ChainDepth, c.Base, c.Perfect), Text(pc.Qualifying, pc.Completion, pc.LengthScore, pc.ComboTierPoints, pc.ChainDepth, pc.Base, pc.Perfect), $"{where}: Charge");
            Check.Equal(0, pc.Legacy, $"{where}: surplus Charge is only known at TOPPLE");
            Check.Equal(Amounts(Sum(e => e.SourceType == LedgerSourceTypes.Frozen)), Amounts(pr.Frozen.Payout), $"{where}: Freeze payout");
            Check.Equal(Amounts(Sum(e => e.SourceType == LedgerSourceTypes.Legacy && e.IsGuaranteed)), Amounts(pr.LegacyGuaranteed), $"{where}: Legacy bonus");
            Check.Equal(Amounts(Sum(e => e.SourceType == LedgerSourceTypes.Multiplier && e.IsGuaranteed)), Amounts(pr.MultiplierGuaranteed), $"{where}: multiplier share");
            Check.Equal(p.Perfect!.Claimed, pr.Perfect!.Claimable, $"{where}: Perfect claim");
            Check.Equal(p.MultiplierAfterBasisPoints, pr.MultiplierAfterBasisPoints, $"{where}: multiplier step");
            Check.Equal(stones.Count(s => s == "Legacy"), pr.LegacyStones, $"{where}: Legacy stones");
            Check.True(pr.LevelAfter <= p.LevelAfter, $"{where}: the level the guaranteed Charge reaches");
            claims += p.Perfect.Claimed ? 1 : 0;
            qualifying += c.Qualifying ? 1 : 0;
        }

        Check.True(claims > 0 && qualifying > 0 && qualifying < 60, $"the cases cover claims ({claims}) and short sequences ({60 - qualifying})");
    }

    [Spec("DET-04", "Runs of schema 4 and later are sealed by a form that covers every progression result; a schema-3 reading of the same run ignores them, so older runs keep their hashes")]
    public static void ProgressHash()
    {
        var config = V4;
        var progress = ProgressSnapshot.Start(config) with { FrozenBank = [new RewardAmount("Coins", 30)], MultiplierBonusBasisPoints = 600 };
        var snapshot = Snapshot(config, ["Gold", "Legacy", "Gem", "Freeze", "Gold", "Magnet", "Gold"], progress);
        var outcome = ToppleResolver.Resolve(snapshot, config, "run_det4", Random);
        var run = Commit(config, snapshot, outcome).Run;
        Check.Equal(ToppleRun.CurrentSchemaVersion, run.RunSchemaVersion, "new runs use the current schema");
        Check.True(run.RunSchemaVersion >= 4, "schema 4 or later seals progression");
        Check.Equal(TimelineBuilder.CurrentVersion, run.AnimationTimeline.TimelineVersion, "current timeline");
        Check.Equal(run.OutcomeHash, OutcomeHasher.Compute(run), "the hash recomputes from the saved run");
        Check.Equal(SpecJson.Serialize(outcome), SpecJson.Serialize(ToppleResolver.Resolve(snapshot, config, "run_det4", Random)), "the same snapshot gives the same outcome");
        var p = run.Progress!;
        var edits = new (string What, ToppleProgress Edited)[]
        {
            ("Charge award", p with { Charge = p.Charge with { Total = p.Charge.Total + 1 } }),
            ("level", p with { LevelAfter = p.LevelAfter + 1 }),
            ("multiplier step", p with { MultiplierAfterBasisPoints = p.MultiplierAfterBasisPoints + 200 }),
            ("Legacy drop", p with { LegacyDrops = [] }),
            ("Freeze bank", p with { Frozen = p.Frozen with { BankAfter = [] } }),
            ("loadout after", p with { LoadoutAfter = [.. p.LoadoutAfter, "SpecEdit"] }),
            ("next Perfect target", p with { NextPerfectTarget = null }),
        };
        foreach (var (what, edited) in edits)
        {
            Check.NotEqual(run.OutcomeHash, OutcomeHasher.Compute(run with { Progress = edited }), $"the hash seals the {what}");
        }

        var schema3 = run with { RunSchemaVersion = 3 };
        string v3Hash = OutcomeHasher.Compute(schema3);
        Check.NotEqual(run.OutcomeHash, v3Hash, "schema 3 has its own canonical form");
        Check.Equal(v3Hash, OutcomeHasher.Compute(schema3 with { Progress = null }), "the schema-3 form never reads progression, so runs saved before Phase 4 keep their hashes");
    }

    [Spec("CFG-11", "Progression config is validated: levels, Charge, upgrades and multiplier ranges, Freeze caps, Perfect rewards, Legacy pool and effects, the stage reserve and bonus pacing")]
    public static void ProgressionConfigValidated()
    {
        var v4 = V4;
        var progression = v4.Progression;
        IReadOnlyList<ConfigIssue> With(Func<GameConfig, GameConfig> edit) => GameConfigValidator.Validate(edit(v4));
        Check.Empty(GameConfigValidator.Validate(v4).Select(i => $"{i.Path} {i.Message}"), "v4 is valid");

        ConfigCases.ExpectSemanticIssue(With(c => c with { Progression = progression with { Levels = [new LevelThreshold(2, 40), new LevelThreshold(4, 350)] } }), "progression.levels[1].level", "a skipped level", "must be 3");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Progression = progression with { Levels = [new LevelThreshold(2, 40), new LevelThreshold(3, 40)] } }), "progression.levels[1].lifetimeCharge", "thresholds that do not rise", "above the previous threshold");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Stones = [.. c.Stones.Select(s => s.Id == "Magnet" ? s with { UnlockLevel = 9 } : s)] }), "stones[9].unlockLevel", "a stone above the highest level", "could never be drawn");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Progression = progression with { Charge = progression.Charge! with { Completion = 0 } } }), "progression.charge.completion", "a qualifying TOPPLE that earns nothing");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Progression = progression with { Charge = progression.Charge! with { ChainDepthCap = 99 } } }), "progression.charge.chainDepthCap", "a chain depth above the depth cap");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Progression = progression with { Charge = progression.Charge! with { ComboTierPoints = [3, 2] } } }), "progression.charge.comboTierPoints[1]", "tier points falling", "at least as much");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Progression = progression with { CapacityUpgrade = progression.CapacityUpgrade! with { BaseCost = 0 } } }), "progression.capacityUpgrade.baseCost", "a free upgrade");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Progression = progression with { Multiplier = progression.Multiplier! with { MaxBonusBasisPoints = 10_001 } } }), "progression.multiplier.maxBonusBasisPoints", "a multiplier above x2");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Progression = progression with { Multiplier = progression.Multiplier! with { EligibleRewardTypes = [] } } }), "progression.multiplier.eligibleRewardTypes", "a multiplier on every currency by default");

        int freeze = v4.Abilities.ToList().FindIndex(a => a.Id == KnownAbilities.FreezeBank);
        var freezeRule = v4.Abilities[freeze].Freeze!;
        ConfigCases.ExpectSemanticIssue(
            With(c => c with { Abilities = [.. c.Abilities.Select(a => a.Freeze is null ? a : a with { Freeze = freezeRule with { BankCap = [new RewardAmount("Coins", 10)] } })] }),
            string.Create(CultureInfo.InvariantCulture, $"abilities[{freeze}].freeze.bankCap"), "a bank that cannot hold one Freeze stone", "at least one Freeze stone");
        ConfigCases.ExpectSemanticIssue(
            With(c => c with { Abilities = [.. c.Abilities.Select(a => a.Freeze is null ? a : a with { Freeze = freezeRule with { Rewards = [new RewardAmount("Coins", 0)] } })] }),
            string.Create(CultureInfo.InvariantCulture, $"abilities[{freeze}].freeze.rewards[0].amount"), "a zero Freeze bonus");

        var perfect = v4.PerfectTopple!;
        ConfigCases.ExpectSemanticIssue(With(c => c with { PerfectTopple = perfect with { Rewards = [], Charge = 0 } }), "perfectTopple", "a claim that pays nothing", "must pay rewards or Charge");
        ConfigCases.ExpectSemanticIssue(With(c => c with { PerfectTopple = perfect with { Rewards = [new RewardAmount("Coins", -5)] } }), "perfectTopple.rewards[0].amount", "a negative Perfect reward");

        var legacy = v4.Legacy!;
        ConfigCases.ExpectSemanticIssue(With(c => c with { Legacy = legacy with { Pool = [.. legacy.Pool.Select((e, k) => k == 0 ? e with { Weight = 0 } : e)] } }), "legacy.pool[0].weight", "a zero pool weight");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Legacy = legacy with { Pool = [.. legacy.Pool, new LegacyPoolEntry("Ghost", 5)] } }), "legacy.pool[5].itemId", "an unknown pool item", "unknown item");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Legacy = legacy with { Pool = [] } }), "legacy.pool", "an empty pool", "always reveals a positive item");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Legacy = legacy with { Items = [.. legacy.Items.Select((it, k) => k == 0 ? it with { MaxRank = 0 } : it)] } }), "legacy.items[0].maxRank", "an item without a rank cap");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Legacy = legacy with { Slots = 6 } }), "legacy.slots", "more than five slots");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Legacy = legacy with { SurplusCharge = 0 } }), "legacy.surplusCharge", "a surplus that gives nothing");
        LegacyItemDefinition Item(string id) => legacy.Items.Single(i => i.Id == id);
        GameConfig WithItem(GameConfig c, LegacyItemDefinition changed) => c with { Legacy = legacy with { Items = [.. legacy.Items.Select(i => i.Id == changed.Id ? changed : i)] } };
        ConfigCases.ExpectSemanticIssue(With(c => WithItem(c, Item("GoldenLegacy") with { Effect = Item("GoldenLegacy").Effect with { PercentPerRank = 40 } })), "legacy.items[0].effect.percentPerRank", "a Golden bonus above 100% at the highest rank", "at most 100%");
        ConfigCases.ExpectSemanticIssue(With(c => WithItem(c, Item("ChainLegacy") with { MaxRank = 2 })), "legacy.items[3].effect.targetsPerRank", "a Chain replaying four stones at the highest rank", "at most 3");
        ConfigCases.ExpectSemanticIssue(With(c => WithItem(c, Item("LuckyLegacy") with { Effect = Item("LuckyLegacy").Effect with { MysteryPoolId = "nope" } })), "legacy.items[4].effect.mysteryPoolId", "a Lucky pool that does not exist", "unknown Mystery pool");
        ConfigCases.ExpectSemanticIssue(With(c => WithItem(c, Item("WildLegacy") with { Effect = Item("WildLegacy").Effect with { CapPerRank = 5 } })), "legacy.items[2].effect.capPerRank", "a parameter the effect does not use", "not used");

        ConfigCases.ExpectSemanticIssue(GameConfigValidator.Validate(v4 with { Legacy = null }), "stones[7].abilityId", "Legacy stones without Legacy items", "need a 'legacy' section");
        ConfigCases.ExpectSemanticIssue(With(c => c with { Animation = c.Animation with { BonusStageMs = 2500 } }), "animation.bonusStageMs", "a bonus stage above 2 s");

        // The reward cap keeps room for the progression stage: two entries per reward type for the multiplier, one for
        // the Freeze bank and one for the Perfect reward per type, and one per Legacy slot.
        var bare = v4 with
        {
            PerfectTopple = null,
            Legacy = null,
            Progression = progression with { Levels = [], Charge = null, CapacityUpgrade = null, Multiplier = null },
            Abilities = [.. v4.Abilities.Select(a => a with { Freeze = null })],
        };
        Check.Equal(11, ProgressionStage.MaxEntries(v4), "2 reward types x 4 + 3 slots");
        Check.Equal(0, ProgressionStage.MaxEntries(bare), "no reserve without progression");
        Check.Equal(11L, NeededRewardEvents(v4) - NeededRewardEvents(bare), "the validator requires the reserve on top of every base and combo grant");
        Check.Equal(v4.Caps.MaxRewardEvents - 11, ProgressionStage.EngineConfig(v4, []).Caps.MaxRewardEvents, "the engine stops 11 grants earlier, so a cap never cuts a progression grant");
    }

    private static long NeededRewardEvents(GameConfig config)
    {
        var issue = GameConfigValidator.Validate(config with { Caps = config.Caps with { MaxRewardEvents = 1 } }).Single(i => i.Path == "caps.maxRewardEvents");
        return long.Parse(Regex.Match(issue.Message, @"at least (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private static Task<GameResult<ProgressionResponse>> Upgrade(TestWorld world, string key, long? revision = null) =>
        world.Host.UpgradeCapacity.ExecuteAsync(world.PlayerId, new UpgradeCapacityCommand(key, revision ?? world.State().Revision), CancellationToken.None);

    private static Task<GameResult<ProgressionResponse>> Loadout(TestWorld world, string key, long revision, params string[] items) =>
        world.Host.SetLegacyLoadout.ExecuteAsync(world.PlayerId, new SetLegacyLoadoutCommand(key, revision, items), CancellationToken.None);

    /// <summary>A sequence of the given stones with the player's progression and the loadout its first PLACE locked.</summary>
    internal static ToppleSnapshot Snapshot(GameConfig config, IEnumerable<string> ids, ProgressSnapshot? progress = null, IReadOnlyList<LegacySlot>? loadout = null, string sequenceId = "seq_prg")
    {
        var snapshot = SpecData.Snapshot(config, ids, sequenceId);
        return snapshot with
        {
            Sequence = snapshot.Sequence with { LockedLegacyLoadout = loadout ?? [] },
            Progress = progress ?? ProgressSnapshot.Start(config),
        };
    }

    private static ToppleOutcome Resolve(GameConfig config, IEnumerable<string> ids, ProgressSnapshot? progress = null, IReadOnlyList<LegacySlot>? loadout = null, string runId = "run_prg") =>
        ToppleResolver.Resolve(Snapshot(config, ids, progress, loadout), config, runId, Random);

    /// <summary>Commits an outcome onto a player whose progression is exactly the snapshot's.</summary>
    internal static ToppleCommitResult Commit(GameConfig config, ToppleSnapshot snapshot, ToppleOutcome outcome)
    {
        var p = snapshot.Progress ?? ProgressSnapshot.Start(config);
        var state = PlayerFactory.Create(SpecData.PlayerId, snapshot.Sequence.SequenceId, config, TestWorld.Epoch);
        state = state with
        {
            ActiveSequence = snapshot.Sequence,
            Progression = state.Progression with
            {
                Level = p.Level,
                Charge = p.LifetimeCharge,
                LifetimeCharge = p.LifetimeCharge,
                MultiplierBonusBasisPoints = p.MultiplierBonusBasisPoints,
                FrozenBank = p.FrozenBank,
                PerfectGeneration = p.PerfectGeneration,
            },
            PerfectTarget = p.PerfectTarget,
            Inventory = p.Inventory,
            LegacyLoadout = p.LegacyLoadout,
        };
        return ToppleCommit.Apply(state, outcome, snapshot.Sequence.SequenceId + "_next", TestWorld.Epoch, AnimationModes.Normal);
    }

    private static Dictionary<string, int> Draw(GameConfig config, int level, int count)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var state = PlayerFactory.Create("player_lvl", "seq_lvl_0000", config, TestWorld.Epoch);
        state = state with { Progression = state.Progression with { Level = level } };
        for (int i = 0; i < count; i++)
        {
            if (state.ActiveSequence.Stones.Count >= 400)
            {
                state = state with { ActiveSequence = PlayerFactory.NewSequence(string.Create(CultureInfo.InvariantCulture, $"seq_lvl_{i:D4}"), TestWorld.Epoch) };
            }

            state = state with { TurnWallet = state.TurnWallet with { Current = 1 } };
            var placed = Check.Ok(PlaceRules.Place(state, config, TestWorld.Epoch, string.Create(CultureInfo.InvariantCulture, $"cmd-{i}"), Random), "place");
            state = placed.State;
            counts[placed.Stone.DefinitionId] = counts.GetValueOrDefault(placed.Stone.DefinitionId) + 1;
        }

        return counts;
    }

    private static ComboAchievement Combo(int tier) =>
        new(string.Create(CultureInfo.InvariantCulture, $"spec-{tier}"), "spec", "Spec", ComboFamilies.Streak, tier, 3, 0, "s.0", [0], [new RewardAmount("Coins", 1)]);

    private static ReactionBurst Burst(int depth) => new(0, KnownAbilities.ChainReplay, "s.1", 1, depth, null, [0], [0], null);

    private static string Grants(ToppleOutcome outcome) =>
        string.Join(", ", outcome.RewardLedger.Where(e => e.SourceType == LedgerSourceTypes.Reaction).Select(e => $"{e.Amount} {e.RewardType}@{Position(e.SourceId)} {e.IsGuaranteed}"));

    private static int Position(string instanceId) => int.Parse(instanceId.AsSpan(instanceId.LastIndexOf('.') + 1), NumberStyles.None, CultureInfo.InvariantCulture);

    private static string Amounts(IEnumerable<RewardAmount> amounts) =>
        string.Join(", ", WalletMath.Sum(amounts).Select(a => $"{a.Amount} {a.RewardType}"));

    private static string Text(params object?[] values) =>
        string.Join(" ", values.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)));
}

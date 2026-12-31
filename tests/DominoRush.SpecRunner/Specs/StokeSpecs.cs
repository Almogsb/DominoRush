using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>
/// STK-01/BLU-01: the v12 Stoke and Blueprint section (Domino Rush 2.0 WP2.1). The timing bar and the offers are pure
/// functions of the server seed, so a replay and both clients resolve the same tap and the same three cards.
/// </summary>
internal static class StokeSpecs
{
    [Spec("STK-01", "The active config installs Stoke: the 2 s bar zones, seeded target, grants per zone, a miss that seals, Heat payouts and the semantic bounds")]
    public static void StokeRules()
    {
        var config = ConfigCases.Shipped;
        Check.True(config.ConfigVersion.StartsWith("v", StringComparison.Ordinal), "an installed version is active: " + config.ConfigVersion);
        var rules = config.Stoke;
        Check.True(rules is not null, "the active config carries the stoke section");
        Check.Empty(GameConfigValidator.Validate(config).Select(issue => issue.Path + " " + issue.Message), "v12 is semantically valid");
        Check.Equal(2000, rules!.BarMilliseconds, "a two-second bar");
        Check.Equal("10000,11000,12500,14500,17000,20000", string.Join(",", rules.HeatPayoutBasisPoints), "the heat payout table");

        int seed = 500;
        Check.Equal(500, StokeMath.TargetMs(seed, rules), "the target is the seed modulo the bar");
        Check.Equal(StokeZone.Perfect, StokeMath.ZoneFor(seed, 500, rules), "dead centre");
        Check.Equal(StokeZone.Perfect, StokeMath.ZoneFor(seed, 570, rules), "inside the 8% perfect width");
        Check.Equal(StokeZone.Great, StokeMath.ZoneFor(seed, 590, rules), "the great ring");
        Check.Equal(StokeZone.Good, StokeMath.ZoneFor(seed, 800, rules), "the good ring");
        Check.Equal(StokeZone.Miss, StokeMath.ZoneFor(seed, 1300, rules), "beyond the good ring");
        Check.Equal(StokeZone.Miss, StokeMath.ZoneFor(seed, -1, rules), "before the bar");
        Check.Equal(StokeZone.Miss, StokeMath.ZoneFor(seed, 2001, rules), "after the bar");

        var perfect = StokeMath.Resolve(seed, 500, rules);
        Check.Equal("Perfect 2 1 1 False", $"{perfect.Zone} {perfect.Stones} {perfect.HeatDelta} {perfect.SparkRefund} {perfect.SealsRun}", "a perfect tap grants two stones, one heat and refunds the spark");
        var great = StokeMath.Resolve(seed, 590, rules);
        Check.Equal("Great 1 1 0 False", $"{great.Zone} {great.Stones} {great.HeatDelta} {great.SparkRefund} {great.SealsRun}", "a great tap grants one stone and one heat");
        var good = StokeMath.Resolve(seed, 800, rules);
        Check.Equal("Good 1 0 0 False", $"{good.Zone} {good.Stones} {good.HeatDelta} {good.SparkRefund} {good.SealsRun}", "a good tap grants one stone and no heat");
        var miss = StokeMath.Resolve(seed, 1300, rules);
        Check.Equal("Miss 0 0 0 True", $"{miss.Zone} {miss.Stones} {miss.HeatDelta} {miss.SparkRefund} {miss.SealsRun}", "a miss grants nothing and seals the run");

        Check.Equal(10000, StokeMath.PayoutBasisPoints(0, rules), "heat 0 pays the base");
        Check.Equal(20000, StokeMath.PayoutBasisPoints(5, rules), "heat 5 doubles");
        Check.Equal(20000, StokeMath.PayoutBasisPoints(99, rules), "clamped");
        Check.Equal(5, StokeMath.NextHeat(5, 1, rules), "heat is capped");
        Check.Equal(0, StokeMath.NextHeat(0, -1, rules), "heat never goes negative");

        var bad = config with { Stoke = rules with { MaxHeat = 3, HeatPayoutBasisPoints = [10000] } };
        Check.True(GameConfigValidator.Validate(bad).Any(issue => issue.Path.StartsWith("stoke.heatPayoutBasisPoints", StringComparison.Ordinal)), "the payout table must cover every heat level");

        var badBar = config with { Stoke = rules with { BarMilliseconds = 100 } };
        Check.True(GameConfigValidator.Validate(badBar).Any(issue => issue.Path == "stoke.barMilliseconds"), "a sub-half-second bar is refused");
    }

    [Spec("BLU-01", "The active config installs Blueprints: three deterministic offers that always include the tower's weakness card and validate their bounds")]
    public static void BlueprintOffers()
    {
        var config = ConfigCases.Shipped;
        var rules = config.Blueprints;
        Check.True(rules is not null, "the active config carries the blueprints section");
        Check.Equal(3, rules!.OfferCount, "three offers");
        Check.Equal(4, rules.Cards.Count, "four configured cards");
        Check.Empty(GameConfigValidator.Validate(config).Select(issue => issue.Path + " " + issue.Message), "blueprints are valid");

        var fire = StokeMath.Offers(42, rules, "Fire");
        Check.Equal(3, fire.Count, "three offers");
        Check.Equal(3, fire.Select(card => card.Id).Distinct(StringComparer.Ordinal).Count(), "distinct offers");
        Check.True(fire.Any(card => card.Id == "wildfire"), "the Fire weakness card is offered");

        var again = StokeMath.Offers(42, rules, "Fire");
        Check.Equal(string.Join(",", fire.Select(card => card.Id)), string.Join(",", again.Select(card => card.Id)), "the same seed gives the same offers");

        var chain = StokeMath.Offers(42, rules, "Chain");
        Check.True(chain.Any(card => card.Id == "chain-gang"), "the Chain weakness card is offered");

        var allSeeds = Enumerable.Range(0, 100).Select(seed => StokeMath.Offers(seed, rules, "Gold").Any(card => card.Weakness == "Gold"));
        Check.True(allSeeds.All(found => found), "every seed offers the Gold weakness card");

        var duplicate = config with
        {
            Blueprints = rules with
            {
                Cards = [rules.Cards[0], rules.Cards[1] with { Weakness = rules.Cards[0].Weakness }],
                OfferCount = 1,
            },
        };
        Check.True(GameConfigValidator.Validate(duplicate).Any(issue => issue.Path.EndsWith(".weakness", StringComparison.Ordinal)), "weaknesses must be unique");
    }

    [Spec("STK-02", "The Stoke wallet state machine: unlock, one open session, spark spend and perfect refund, Heat climb, bonus stones, miss seal, expiry and the every-N spark earn")]
    public static void StokeSessionLifecycle()
    {
        var rules = ConfigCases.Shipped.Stoke!;
        var initial = StokeState.Initial(rules);
        Check.Equal($"{rules.StartingSparks} 0 0 0 False", $"{initial.Sparks} {initial.Heat} {initial.BonusStones} {initial.QualifyingTopples} {initial.MissSeal}", "a new wallet");

        var locked = StokeSessionRules.Start(initial, rules, 500, TestWorld.Epoch);
        Check.Equal(StokeStartStatus.Locked, locked.Status, "stoke is locked before the qualifying runs");
        Check.Equal(rules.StartingSparks, locked.State.Sparks, "a locked start spends nothing");

        var ready = initial with { QualifyingTopples = rules.UnlockQualifyingTopples };
        var start = StokeSessionRules.Start(ready, rules, 500, TestWorld.Epoch);
        Check.Equal(StokeStartStatus.Ok, start.Status, "unlocked with a spark");
        Check.Equal(rules.StartingSparks - rules.SparkCost, start.State.Sparks, "the spark is spent at the start");
        Check.Equal(500, start.TargetMs, "the target comes from the seed");
        Check.Equal(500, start.Session!.Seed, "the session keeps the seed");

        var open = StokeSessionRules.Start(start.State, rules, 9, TestWorld.Epoch.AddSeconds(1));
        Check.Equal(StokeStartStatus.AlreadyOpen, open.Status, "one open tap");
        Check.Equal(start.State.Sparks, open.State.Sparks, "an open retry spends nothing again");
        Check.Equal(500, open.Session!.Seed, "the open retry keeps the original seed");

        var perfect = StokeSessionRules.Resolve(start.State, rules, 500, TestWorld.Epoch.AddMilliseconds(100));
        Check.Equal(StokeResolveStatus.Ok, perfect.Status, "resolved");
        Check.Equal(StokeZone.Perfect, perfect.Result!.Zone, "a centred tap");
        Check.Equal(rules.Grants.PerfectHeat, perfect.State.Heat, "heat rises");
        Check.Equal(rules.StartingSparks, perfect.State.Sparks, "the perfect tap refunds the spark");
        Check.Equal(rules.Grants.PerfectStones, perfect.State.BonusStones, "the perfect tap grants two free placements");
        Check.True(perfect.State.Pending is null, "the session closes");

        Check.Equal(StokeResolveStatus.NoSession, StokeSessionRules.Resolve(perfect.State, rules, 0, TestWorld.Epoch).Status, "a second resolve finds no session");

        var miss = StokeSessionRules.Resolve(start.State, rules, 1300, TestWorld.Epoch.AddMilliseconds(1));
        Check.Equal(StokeZone.Miss, miss.Result!.Zone, "a far tap misses");
        Check.Equal(0, miss.State.BonusStones, "a miss grants no placements");
        Check.Equal(0, miss.State.Heat, "a miss adds no heat");
        Check.True(miss.State.MissSeal, "a miss seals the run");

        var late = TestWorld.Epoch.AddMilliseconds(rules.SessionTimeoutMilliseconds + 1);
        var expiredStart = StokeSessionRules.Start(start.State, rules, 1, late);
        Check.Equal(StokeStartStatus.Expired, expiredStart.Status, "an abandoned tap expires");
        Check.True(expiredStart.State.MissSeal, "the expiry seals");
        var expired = StokeSessionRules.Resolve(start.State, rules, 0, late);
        Check.Equal(StokeResolveStatus.Expired, expired.Status, "an expired tap resolves as expired");
        Check.True(expired.State.MissSeal, "the expired tap seals");

        var earn = ready with { QualifyingTopples = 9, Sparks = 2 };
        earn = StokeSessionRules.AddQualifyingTopple(earn, rules);
        earn = StokeSessionRules.AddQualifyingTopple(earn, rules);
        Check.Equal(2, earn.Sparks, "no spark yet");
        earn = StokeSessionRules.AddQualifyingTopple(earn, rules);
        Check.Equal(12, earn.QualifyingTopples, "three qualifying runs");
        Check.Equal(3, earn.Sparks, "the every-N spark");
        var capped = StokeSessionRules.AddQualifyingTopple(ready with { QualifyingTopples = 2, Sparks = rules.MaxSparks }, rules);
        Check.Equal(rules.MaxSparks, capped.Sparks, "sparks are capped");
    }

    [Spec("BLU-02", "A Blueprint may be selected only from the offered cards, and the selection never accepts an unknown or unoffered id")]
    public static void BlueprintSelection()
    {
        var rules = ConfigCases.Shipped.Blueprints!;
        var offers = StokeMath.Offers(7, rules, "Chain");
        var ids = offers.Select(card => card.Id).ToList();
        Check.Equal(3, ids.Count, "three offers");
        Check.True(StokeSessionRules.TrySelect(rules, ids, "chain-gang", out var chosen), "the weakness card is selectable");
        Check.Equal("chain-gang", chosen!.Id, "the chosen card");
        Check.False(StokeSessionRules.TrySelect(rules, ids, "unknown-card", out _), "an unknown id is refused");
        var notOffered = rules.Cards.First(card => !ids.Contains(card.Id, StringComparer.Ordinal)).Id;
        Check.False(StokeSessionRules.TrySelect(rules, ids, notOffered, out _), "an unoffered card is refused");
    }

    [Spec("STK-03", "POST /run/stoke/start and /resolve: unlock, spark spend, idempotent replay, revision conflicts, the seeded target, a perfect resolve and audit")]
    public static async Task StokeApi()
    {
        using var world = TestWorld.Create(start: false);
        var v13 = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, "game-config.v13.json")))!.AsObject();
        world.WriteConfig(v13);
        world.Restart();
        await using var server = await TestServer.StartAsync(world);
        var rules = world.Host.GameConfigs.Active.Stoke!;
        _ = await world.BootstrapAsync();

        var document = world.Document();
        long revision = document.State.Revision;
        var seeded = document with
        {
            State = document.State with
            {
                Stoke = new StokeState(rules.StartingSparks, 0, rules.UnlockQualifyingTopples, 0, false),
            },
        };
        await world.Host.Repository.SaveAsync(seeded, revision, CancellationToken.None);

        string startBody = $$"""{"expectedRevision":{{revision}}}""";
        var (startStatus, startJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/run/stoke/start", startBody, "stoke-start-0001"));
        Check.Equal(200, startStatus, "start: " + startJson);
        var started = JsonNode.Parse(startJson)!.AsObject();
        Check.Equal(revision + 1, started["revision"]!.GetValue<long>(), "one revision");
        var stoke = started["stoke"]!.AsObject();
        Check.Equal(rules.StartingSparks - rules.SparkCost, stoke["sparks"]!.GetValue<int>(), "the spark is spent");
        Check.Equal(rules.UnlockQualifyingTopples, stoke["qualifyingTopples"]!.GetValue<long>(), "the qualifying runs");
        int target = stoke["pending"]!["targetMs"]!.GetValue<int>();
        Check.True(target >= 0 && target < rules.BarMilliseconds, "the target is inside the bar");
        Check.Equal(rules.BarMilliseconds, stoke["pending"]!["barMilliseconds"]!.GetValue<int>(), "the bar length is disclosed");

        var (retryStatus, retryJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/run/stoke/start", startBody, "stoke-start-0001"));
        Check.Equal(200, retryStatus, "an idempotent retry");
        Check.Equal(startJson, retryJson, "the stored start answer");
        Check.Equal(rules.StartingSparks - rules.SparkCost, world.State().Stoke!.Sparks, "a retry never spends a second spark");

        var (conflictStatus, conflictJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/run/stoke/start", $$"""{"expectedRevision":{{revision + 1}}}""", "stoke-start-0001"));
        Check.Equal(409, conflictStatus, "a reused key with a different payload conflicts: " + conflictJson);
        Check.Equal("IdempotencyKeyConflict", JsonNode.Parse(conflictJson)!["error"]!["code"]!.GetValue<string>(), "the conflict code");

        string resolveBody = $$"""{"expectedRevision":{{revision + 1}},"elapsedMs":{{target}}}""";
        var (resolveStatus, resolveJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/run/stoke/resolve", resolveBody, "stoke-resolve-0001"));
        Check.Equal(200, resolveStatus, "resolve: " + resolveJson);
        var resolved = JsonNode.Parse(resolveJson)!.AsObject();
        Check.Equal("Perfect", resolved["zone"]!.GetValue<string>(), "the target tap");
        Check.Equal(rules.Grants.PerfectStones, resolved["stones"]!.GetValue<int>(), "two free placements");
        Check.Equal(rules.Grants.PerfectHeat, resolved["heatDelta"]!.GetValue<int>(), "one heat");
        Check.Equal(rules.Grants.PerfectSparkRefund, resolved["sparkRefund"]!.GetValue<int>(), "the perfect refund");
        Check.False(resolved["sealsRun"]!.GetValue<bool>(), "a perfect tap does not seal");
        Check.Equal(revision + 2, resolved["revision"]!.GetValue<long>(), "the resolve revision");
        var after = resolved["stoke"]!.AsObject();
        Check.Equal(rules.StartingSparks, after["sparks"]!.GetValue<int>(), "the refund restores the spark");
        Check.Equal(1, after["heat"]!.GetValue<int>(), "heat climbs");
        Check.Equal(rules.Grants.PerfectStones, after["bonusStones"]!.GetValue<int>(), "bonus placements are stored");
        Check.True(after["pending"] is null, "the tap is closed");

        var (againStatus, againJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/run/stoke/resolve", $$"""{"expectedRevision":{{revision + 2}},"elapsedMs":0}""", "stoke-resolve-0002"));
        Check.Equal(400, againStatus, "a second resolve has no session: " + againJson);
        Check.Equal("ValidationFailed", JsonNode.Parse(againJson)!["error"]!["code"]!.GetValue<string>(), "the validation code");

        var bootstrap = await server.BootstrapAsync();
        Check.Equal(1, bootstrap["meta"]!["stoke"]!["heat"]!.GetValue<int>(), "bootstrap exposes heat");
        Check.Equal(rules.Grants.PerfectStones, bootstrap["meta"]!["stoke"]!["bonusStones"]!.GetValue<int>(), "bootstrap exposes the free placements");

        string auditPath = Path.Combine(Path.GetDirectoryName(world.StatePath)!, "audit.jsonl");
        Check.True(File.Exists(auditPath), "the stoke commits are audited");
        string audit = File.ReadAllText(auditPath);
        Check.True(audit.Contains("\"stoke\"", StringComparison.Ordinal), "the audit snapshot carries the stoke group");
        Check.True(audit.Contains("\"sparks\"", StringComparison.Ordinal), "the audit carries sparks");
    }

    [Spec("STK-04", "Stoke Heat raises the Coins payout by the configured table and the preview shows the same bonus; heat 0 leaves the run unchanged")]
    public static async Task HeatPayout()
    {
        using var world = TestWorld.Create(start: false);
        var v13 = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, "game-config.v13.json")))!.AsObject();
        world.WriteConfig(v13);
        world.Restart();
        var rules = world.Host.GameConfigs.Active.Stoke!;
        _ = await world.BootstrapAsync();

        var document = world.Document();
        var seeded = document with
        {
            State = document.State with
            {
                Stoke = new StokeState(rules.StartingSparks, 3, rules.UnlockQualifyingTopples, 0, false),
            },
        };
        await world.Host.Repository.SaveAsync(seeded, document.State.Revision, CancellationToken.None);
        await world.PlaceManyAsync(5);

        var state = world.State();
        var config = world.Host.GameConfigs.Active;
        var sequence = state.ActiveSequence;
        var progress = ProgressSnapshot.Of(state, config);
        var random = new HmacRandomStreamFactory(world.Key);
        static long Coins(IReadOnlyList<RewardAmount> totals) =>
            totals.Where(r => string.Equals(r.RewardType, "Coins", StringComparison.Ordinal)).Sum(r => r.Amount);

        var cold = ToppleResolver.Resolve(
            new ToppleSnapshot(state.PlayerId, state.Revision, sequence) { Progress = progress, Battle = BattleSnapshot.Of(state, config) },
            config, "run_heat", random);
        var hot = ToppleResolver.Resolve(
            new ToppleSnapshot(state.PlayerId, state.Revision, sequence) { Progress = progress, Battle = BattleSnapshot.Of(state, config), StokeHeat = 3 },
            config, "run_heat", random);

        long coldCoins = Coins(cold.Totals);
        long expected = coldCoins * (StokeMath.PayoutBasisPoints(3, rules) - StokeMath.BasisPoints) / StokeMath.BasisPoints;
        Check.True(expected > 0, "heat 3 pays a bonus: " + expected);
        Check.Equal(expected, Coins(hot.Totals) - coldCoins, "the heat bonus is exact");
        Check.True(hot.RewardLedger.Any(e => e.SourceType == "Heat" && e.Amount == expected), "one transparent Heat entry");

        var previewCold = SequencePreviewRules.Build(sequence, config, progress, heat: 0);
        var previewHot = SequencePreviewRules.Build(sequence, config, progress, heat: 3);
        long previewColdCoins = Coins(previewCold.Guaranteed);
        long previewExpected = previewColdCoins * (StokeMath.PayoutBasisPoints(3, rules) - StokeMath.BasisPoints) / StokeMath.BasisPoints;
        Check.Equal(previewExpected, Coins(previewHot.Guaranteed) - previewColdCoins, "the preview shows the same heat bonus");
    }

    [Spec("STK-05", "A Stoke bonus placement is spent before a turn: the stone is persisted normally and only the next PLACE costs a turn")]
    public static async Task BonusPlacement()
    {
        using var world = TestWorld.Create(start: false);
        var v13 = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, "game-config.v13.json")))!.AsObject();
        world.WriteConfig(v13);
        world.Restart();
        var rules = world.Host.GameConfigs.Active.Stoke!;
        _ = await world.BootstrapAsync();

        var document = world.Document();
        var seeded = document with
        {
            State = document.State with
            {
                Stoke = new StokeState(rules.StartingSparks, 0, 0, 1, false),
            },
        };
        await world.Host.Repository.SaveAsync(seeded, document.State.Revision, CancellationToken.None);

        int turnsBefore = world.State().TurnWallet.Current;
        Check.Ok(await world.PlaceAsync(), "a free placement");
        var afterFree = world.State();
        Check.Equal(turnsBefore, afterFree.TurnWallet.Current, "the first placement is free");
        Check.Equal(1, afterFree.ActiveSequence.Stones.Count, "the stone is persisted");
        Check.Equal(0, afterFree.Stoke!.BonusStones, "the bonus placement is consumed");

        Check.Ok(await world.PlaceAsync(), "a paid placement");
        Check.Equal(turnsBefore - world.Host.GameConfigs.Active.Turns.PlaceCost, world.State().TurnWallet.Current, "the next placement costs a turn");
    }

    [Spec("BLU-03", "POST /run/blueprint/select chooses only one of the three offers, only on an empty run, idempotently and with revision conflict")]
    public static async Task BlueprintSelectApi()
    {
        using var world = TestWorld.Create(start: false);
        var v13 = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, "game-config.v13.json")))!.AsObject();
        world.WriteConfig(v13);
        world.Restart();
        await using var server = await TestServer.StartAsync(world);
        var bootstrap = await world.BootstrapAsync();
        var offers = bootstrap.Meta!.Stoke!.BlueprintOffers;
        Check.Equal(3, offers.Count, "three offers on the first run");
        string chosenId = offers[0].Id;
        long revision = bootstrap.Revision;

        string body = $$"""{"expectedRevision":{{revision}},"cardId":"{{chosenId}}"}""";
        var (status, json, _) = await server.SendAsync(() => server.PostAsync("/api/v1/run/blueprint/select", body, "blueprint-select-0001"));
        Check.Equal(200, status, "select: " + json);
        var selected = JsonNode.Parse(json)!.AsObject();
        Check.Equal(revision + 1, selected["revision"]!.GetValue<long>(), "one revision");
        Check.Equal(chosenId, selected["stoke"]!["blueprintChosen"]!.GetValue<string>(), "the chosen card");

        var (retryStatus, retryJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/run/blueprint/select", body, "blueprint-select-0001"));
        Check.Equal(200, retryStatus, "an idempotent retry");
        Check.Equal(json, retryJson, "the stored selection");

        string notOffered = offers.Select(card => card.Id).Contains("not-a-card") ? "another-card" : "not-a-card";
        var (refusedStatus, refusedJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/run/blueprint/select", $$"""{"expectedRevision":{{revision + 1}},"cardId":"{{notOffered}}"}""", "blueprint-select-0002"));
        Check.Equal(400, refusedStatus, "an unoffered card is refused: " + refusedJson);
        Check.Equal("ValidationFailed", JsonNode.Parse(refusedJson)!["error"]!["code"]!.GetValue<string>(), "the validation code");

        Check.Ok(await world.PlaceAsync(), "a placement starts the run");
        string otherId = offers[1].Id;
        var (lateStatus, lateJson, _) = await server.SendAsync(() => server.PostAsync("/api/v1/run/blueprint/select", $$"""{"expectedRevision":{{world.State().Revision}},"cardId":"{{otherId}}"}""", "blueprint-select-0003"));
        Check.Equal(400, lateStatus, "a started run cannot change the Blueprint: " + lateJson);
        Check.Equal(chosenId, world.State().Stoke!.BlueprintChosen, "the original choice stands");
    }

    [Spec("BLU-04", "A completed Blueprint pays its Coins bonus once at TOPPLE, grants its Sparks and Heat, and clears the choice for the next run")]
    public static async Task BlueprintCompletion()
    {
        using var world = TestWorld.Create(start: false);
        var v13 = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, "game-config.v13.json")))!.AsObject();
        foreach (var card in v13["blueprints"]!["cards"]!.AsArray().Select(node => node!.AsObject()))
        {
            card["trigger"] = "GoldStonesAtLeast";
            card["threshold"] = 1;
            card["coinsBonusBasisPoints"] = 1000;
            card["gems"] = 0;
            card["sparks"] = 1;
            card["heat"] = 1;
        }

        world.WriteConfig(v13);
        world.Restart();
        var bootstrap = await world.BootstrapAsync();
        var offer = bootstrap.Meta!.Stoke!.BlueprintOffers[0];
        long revision = bootstrap.Revision;
        Check.Ok(await world.Host.SelectBlueprint.ExecuteAsync(world.PlayerId, new BlueprintSelectCommand(world.NextKey("blueprint"), revision, offer.Id), CancellationToken.None), "select");

        bool coinStoneSeen = false;
        for (int i = 0; i < 20 && !coinStoneSeen; i++)
        {
            Check.Ok(await world.PlaceAsync(), "place");
            coinStoneSeen = world.State().ActiveSequence.Stones.Any(stone =>
                stone.VisibleAttributes.BaseRewards.Any(reward => string.Equals(reward.RewardType, "Coins", StringComparison.Ordinal) && reward.Amount > 0));
        }

        Check.True(coinStoneSeen, "a Coins stone was placed");
        int sparksBefore = world.State().Stoke!.Sparks;
        var toppled = await world.ToppleAsync();
        Check.Ok(toppled, "topple");
        var response = toppled.Value!;

        long blueprintCoins = response.Ledger
            .Where(entry => entry.SourceType == "Blueprint" && entry.RewardType == "Coins")
            .Sum(entry => entry.Amount);
        long otherCoins = response.Ledger
            .Where(entry => entry.SourceType != "Blueprint" && entry.RewardType == "Coins")
            .Sum(entry => entry.Amount);
        Check.True(blueprintCoins > 0, "the Blueprint paid its Coins bonus");
        Check.Equal(otherCoins * 1000 / StokeMath.BasisPoints, blueprintCoins, "the configured 10% bonus");

        var stoke = world.State().Stoke!;
        Check.Equal(offer.Id, stoke.BlueprintCompleted, "the completed Blueprint is recorded");
        Check.True(stoke.BlueprintChosen is null, "the choice is cleared for the next run");
        Check.Equal(sparksBefore + 1, stoke.Sparks, "the Blueprint spark");
        Check.Equal(1, stoke.Heat, "the Blueprint heat");
    }
}

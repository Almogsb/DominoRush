using System.Text.Json;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.SpecRunner;

/// <summary>Domino Machine, Domino Empire and the procedural progression generator (continuation spec 8, 9).</summary>
internal static class MachineEmpireSpecs
{
    private const string UpgradePath = "/api/v1/machine/upgrade";

    [Spec("MCH-01", "Machine cost is round(baseCost x growth^level), integer exact and capped; an upgrade debits exactly that through one MachineUpgrade transaction")]
    public static async Task CostFormula()
    {
        Check.Equal("300 450 675 1013 1519 2278", string.Join(' ', Enumerable.Range(0, 6).Select(l => MachineMath.Cost(300, 15_000, l))), "x1.5 per level, half away from zero");
        Check.Equal(300L, MachineMath.Cost(300, 10_000, 50), "growth x1 keeps the cost flat");
        Check.Equal(MachineMath.MaxCost, MachineMath.Cost(1_000_000_000_000, 100_000, 100), "a huge level is capped instead of overflowing");
        Check.Equal(659L, MachineMath.Cost(200, 13_000, 3, 15_000), "the world multiplier applies before rounding (439.4 x 1.5)");

        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await Prepare(world, 5_000);
        var track = world.Host.Configs.Active.Machine!.FindTrack("RewardEngine")!;
        long spent = 0;
        for (int level = 0; level < 3; level++)
        {
            var view = (await world.BootstrapAsync()).Meta!.Machine!.Tracks.Single(t => t.Id == "RewardEngine");
            Check.Equal(MachineMath.Cost(track.BaseCost, track.GrowthBasisPoints, level), view.NextCost, $"the view quotes the formula at level {level}");
            var answer = Check.Ok(await Upgrade(world, "RewardEngine"), $"upgrade {level + 1}");
            Check.Equal(view.NextCost!.Value, answer.CoinsSpent, "the upgrade debits the quoted cost");
            spent += answer.CoinsSpent;
        }

        var state = world.State();
        Check.Equal(5_000 - spent, state.Balance(Currencies.Coins), "Coins fall by exactly the costs");
        Check.Equal(3, state.Machine.LevelOf("RewardEngine"), "level 3");
        Check.Equal(3, state.Ledger.Recent.Count(t => t.Reason == LedgerReasons.MachineUpgrade && t.Amount < 0 && t.Currency == Currencies.Coins), "one MachineUpgrade debit per upgrade");
    }

    [Spec("MCH-02", "A Machine track stops at its maximum level with LimitReached and nothing changes; unknown tracks are Validation and a config without a Machine is FeatureUnavailable")]
    public static async Task MaxLevel()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await Prepare(world, 100_000);
        Check.Ok(await Upgrade(world, "ChainMastery"), "level 1");
        Check.Ok(await Upgrade(world, "ChainMastery"), "level 2");
        var before = world.StateBytes();
        var error = Check.Fails(await Upgrade(world, "ChainMastery"), GameErrorCode.LimitReached, "beyond the maximum level 2");
        Check.Equal(2, Convert.ToInt32(error.Details!["maxLevel"]), "the error names the maximum");
        Check.Fails(await Upgrade(world, "Nope"), GameErrorCode.ValidationFailed, "unknown track");
        Check.True(before.SequenceEqual(world.StateBytes()), "rejections leave the saved state untouched");

        var view = (await world.BootstrapAsync()).Meta!.Machine!.Tracks.Single(t => t.Id == "ChainMastery");
        Check.Equal("2 2 MaxLevel False", $"{view.Level} {view.MaxLevel} {view.Blocked} {view.Affordable}", "the view shows the track as finished");
        Check.True(view.NextCost is null && view.BonusNext is null, "no next cost or bonus at the maximum");

        using var v4 = TestWorld.Create(ConfigEdit.UseV4);
        Check.Fails(await Upgrade(v4, "Capacity"), GameErrorCode.FeatureUnavailable, "v4 has no Machine");
        Check.True((await v4.BootstrapAsync()).Meta!.Machine is null && (await v4.BootstrapAsync()).Meta!.Empire is null, "v4 hides both screens");
    }

    [Spec("MCH-03", "Machine bonuses have diminishing returns and hard caps; MetaEffects.Compute adds Empire unlocks and clamps every bonus")]
    public static void DiminishingAndCaps()
    {
        var config = ShippedV5();
        foreach (var track in config.Machine!.Tracks)
        {
            var values = Enumerable.Range(0, track.MaxLevel + 1).Select(l => MachineMath.Effect(track.Effect, l)).ToList();
            var steps = values.Zip(values.Skip(1), (a, b) => b - a).ToList();
            Check.True(steps.All(s => s >= 1), $"{track.Id}: every level adds at least 1 ({string.Join(",", steps)})");
            Check.True(steps.Zip(steps.Skip(1), (a, b) => b <= a).All(x => x), $"{track.Id}: each level adds no more than the one before ({string.Join(",", steps)})");
            Check.True(values[^1] <= track.Effect.Cap, $"{track.Id}: the top level stays within the cap");
        }

        var effect = new MachineEffectRule(MetaEffectKinds.RewardBonusBasisPoints, 5_000, 10, 2_500);
        Check.Equal("0 454 2500 2500", $"{MachineMath.Effect(effect, 0)} {MachineMath.Effect(effect, 1)} {MachineMath.Effect(effect, 10)} {MachineMath.Effect(effect, 1_000)}", "the curve stops at its hard cap");

        // A config that bypasses the validator and a save with absurd levels still give bounded bonuses.
        var wild = config with
        {
            Machine = new MachineRules
            {
                Tracks = MetaEffectKinds.Machine.Select(k => new MachineTrackRule(k, k, 1, 10_000, 1_000, new MachineEffectRule(k, 1_000_000, 0, 1_000_000))).ToList(),
            },
        };
        var maxed = Fresh(wild) with
        {
            Machine = new MachineState { Tracks = MetaEffectKinds.Machine.Select(k => new TrackLevel(k, 1_000)).ToList() },
            Empire = new EmpireState { Buildings = config.Empire!.Buildings.Select(b => new BuildingLevel(b.Id, 1_000)).ToList() },
        };
        var bonus = MetaEffects.Compute(maxed, wild);
        var battle = config.Battle!;
        Check.Equal(
            $"{MetaEffects.MaxRewardBonusBasisPoints} {MetaEffects.MaxExtraChainReplays} {MetaEffects.MaxDiscoveryLevels} {MetaEffects.MaxExtraLegacySlots} {battle.Shield.Cap - battle.Shield.StartMax}",
            $"{bonus.RewardBonusBasisPoints} {bonus.ExtraChainReplays} {bonus.DiscoveryLevels} {bonus.ExtraLegacySlots} {bonus.ExtraShieldCapacity}",
            "every bonus is clamped");
        Check.Equal("5000 2 5 2 3", $"{bonus.RewardBonusBasisPoints} {bonus.ExtraChainReplays} {bonus.DiscoveryLevels} {bonus.ExtraLegacySlots} {bonus.ExtraShieldCapacity}", "the clamps of the brief");
        Check.Equal(battle.Shield.Cap, BattleMath.MaxShields(maxed, wild), "shields never exceed the shield cap");
        Check.True(bonus.ReactionBonuses.All(r => r.Percent <= MetaEffects.MaxReactionBonusPercent), "reaction bonuses are bounded");

        Check.Equal(MetaBonuses.None.RewardBonusBasisPoints, MetaEffects.Compute(Fresh(config), config).RewardBonusBasisPoints, "a new player has no bonus");
        var some = Fresh(config) with { Machine = new MachineState { Tracks = [new("RewardEngine", 2), new("ShieldCapacity", 1), new("Unknown", 9)] } };
        var computed = MetaEffects.Compute(some, config);
        Check.Equal("833 1 0", $"{computed.RewardBonusBasisPoints} {computed.ExtraShieldCapacity} {computed.ExtraChainReplays}", "levels map to their curve values; unknown tracks count for nothing");
        Check.Equal(battle.Shield.StartMax + 1, BattleMath.MaxShields(some, config), "Shield Capacity raises the shield maximum");
    }

    [Spec("MCH-04", "An upgrade the player cannot afford is NotEnoughCurrency and changes nothing")]
    public static async Task NotEnoughCurrency()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await Prepare(world, 299);
        var before = world.StateBytes();
        var error = Check.Fails(await Upgrade(world, "Capacity"), GameErrorCode.NotEnoughCurrency, "299 Coins for a 300 Coin upgrade");
        Check.Equal(300L, Convert.ToInt64(error.Details!["required"]), "the error names the price");
        Check.True(before.SequenceEqual(world.StateBytes()), "no Coins, level, capacity, ledger or revision change");
        Check.False((await world.BootstrapAsync()).Meta!.Machine!.Tracks.Single(t => t.Id == "Capacity").Affordable, "the view marks it unaffordable");
    }

    [Spec("MCH-05", "A replayed upgrade returns the stored answer and charges once; the same key with another track is a conflict")]
    public static async Task IdempotentReplay()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await Prepare(world, 10_000);
        long revision = world.State().Revision;
        var first = Check.Ok(await world.Host.MachineEmpire.UpgradeAsync(world.PlayerId, "mch05-key", revision, "RewardEngine", CancellationToken.None), "first");
        var again = Check.Ok(await world.Host.MachineEmpire.UpgradeAsync(world.PlayerId, "mch05-key", revision, "RewardEngine", CancellationToken.None), "retry");
        Check.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(again), "the retry gets the identical answer");
        Check.Fails(await world.Host.MachineEmpire.UpgradeAsync(world.PlayerId, "mch05-key", revision, "Capacity", CancellationToken.None), GameErrorCode.IdempotencyKeyConflict, "same key, other track");
        Check.Fails(await world.Host.MachineEmpire.UpgradeAsync(world.PlayerId, "mch05-stale", revision, "RewardEngine", CancellationToken.None), GameErrorCode.RevisionConflict, "a new key with a stale revision");

        var state = world.State();
        Check.Equal(1, state.Machine.LevelOf("RewardEngine"), "one level");
        Check.Equal(10_000 - first.CoinsSpent, state.Balance(Currencies.Coins), "charged once");
        Check.Equal(1, state.Ledger.Recent.Count(t => t.Reason == LedgerReasons.MachineUpgrade), "one MachineUpgrade transaction");
        Check.Equal(revision + 1, state.Revision, "one commit");
    }

    [Spec("MCH-06", "The Capacity track settles regeneration, raises capacity by its step without filling the new room, and never passes turns.maxCapacity (LimitReached)")]
    public static async Task CapacityTrack()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        var config = world.Host.Configs.Active;
        await Prepare(world, 1_000_000, s => s with { TurnWallet = s.TurnWallet with { Current = 10, LastRegenerationAt = world.Clock.UtcNow } });
        world.Clock.Advance(TimeSpan.FromSeconds((config.Turns.RegenerationIntervalSeconds * 2) + 5));

        var answer = Check.Ok(await Upgrade(world, "Capacity"), "Capacity level 1");
        var wallet = world.State().TurnWallet;
        Check.Equal("5 35 12", $"{answer.CapacityGained} {wallet.Capacity} {wallet.Current}", "+5 capacity; two regenerated turns settled; the new room stays empty");
        Check.Equal(world.Clock.UtcNow.AddSeconds(-5), wallet.LastRegenerationAt, "partial progress towards the next turn is kept");

        // Two turns of room left: the step is cut to the room, then the track is blocked.
        await Prepare(world, 0, s => s with { TurnWallet = s.TurnWallet with { Capacity = config.Turns.MaxCapacity!.Value - 2 } });
        var cut = Check.Ok(await Upgrade(world, "Capacity"), "a step cut to the room");
        Check.Equal($"2 {config.Turns.MaxCapacity!.Value}", $"{cut.CapacityGained} {world.State().TurnWallet.Capacity}", "never above maxCapacity");
        var before = world.StateBytes();
        Check.Fails(await Upgrade(world, "Capacity"), GameErrorCode.LimitReached, "capacity at the maximum");
        Check.True(before.SequenceEqual(world.StateBytes()), "the refusal changes nothing");
        Check.Equal("MaxCapacity", (await world.BootstrapAsync()).Meta!.Machine!.Tracks.Single(t => t.Id == "Capacity").Blocked, "the view explains the block");
    }

    [Spec("MCH-07", "Machine upgrades and Empire builds keep the audit intact and appear in bootstrap meta and the reads")]
    public static async Task AuditIntact()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await Prepare(world, 50_000);
        foreach (string track in new[] { "Capacity", "RewardEngine", "ShieldCapacity", "StoneDiscovery" })
        {
            Check.Ok(await Upgrade(world, track), track);
        }

        foreach (string building in new[] { "Palace", "Gardens", "Palace" })
        {
            Check.Ok(await Build(world, building), building);
        }

        Check.Fails(await Upgrade(world, "Nope"), GameErrorCode.ValidationFailed, "a rejection in between");
        await world.PlaceManyAsync(3);
        Check.Ok(await world.ToppleAsync(), "a TOPPLE after the upgrades");
        Check.Ok(await Upgrade(world, "RewardEngine"), "another upgrade");

        var report = await world.Host.AuditVerifier.VerifyAsync(world.PlayerId, CancellationToken.None);
        Check.True(report.IsIntact, "audit intact: " + string.Join("; ", report.Issues.Select(i => $"{i.Code} {i.Message}")));

        var boot = await world.BootstrapAsync();
        Check.Equal(5, boot.Meta!.Machine!.Power, "Machine Power is the sum of levels");
        Check.Equal(3, boot.Meta!.Empire!.TotalLevels, "Empire Prestige is the sum of building levels");
        var read = Check.Ok(await world.Host.MachineEmpire.EmpireAsync(world.PlayerId, CancellationToken.None), "empire read");
        Check.Equal(2, read.Buildings.Single(b => b.Id == "Palace").Level, "the read shows the committed level");
    }

    [Spec("MCH-08", "HTTP: POST /api/v1/machine/upgrade answers 200, 422 when unaffordable, 400 without an Idempotency-Key or trackId; bootstrap carries meta.machine and meta.empire")]
    public static async Task Http()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await using var server = await TestServer.StartAsync(world);
        var boot = await server.BootstrapAsync();
        Check.True(boot["meta"]!["machine"]!["tracks"]!.AsArray().Count == 6, "six Machine tracks in bootstrap");
        Check.Equal("Empire I", boot["meta"]!["empire"]!["tierName"]!.GetValue<string>(), "the Empire starts at tier I");
        long revision = boot["revision"]!.GetValue<long>();

        var poor = await server.SendAsync(() => server.PostAsync(UpgradePath, Body(revision, "Capacity"), "mch08-poor"));
        Check.True(poor.Status == 422 && poor.Body.Contains("NotEnoughCurrency", StringComparison.Ordinal), "422 NotEnoughCurrency: " + poor.Body);
        var noKey = await server.SendAsync(() => server.PostAsync(UpgradePath, Body(revision, "Capacity"), null));
        Check.Equal(400, noKey.Status, "no Idempotency-Key");
        var noTrack = await server.SendAsync(() => server.PostAsync(UpgradePath, $$"""{"expectedRevision":{{revision}}}""", "mch08-notrack"));
        Check.Equal(400, noTrack.Status, "no trackId");
        var extra = await server.SendAsync(() => server.PostAsync(UpgradePath, $$"""{"expectedRevision":{{revision}},"trackId":"Capacity","coins":1}""", "mch08-extra"));
        Check.Equal(400, extra.Status, "the client cannot send a price");

        await Prepare(world, 1_000);
        revision = world.State().Revision;
        var ok = await server.SendAsync(() => server.PostAsync(UpgradePath, Body(revision, "Capacity"), "mch08-ok"));
        Check.Equal(200, ok.Status, "upgrade " + ok.Body);
        var answer = JsonNode.Parse(ok.Body)!;
        Check.Equal("1 300 35", $"{answer["level"]} {answer["coinsSpent"]} {answer["turnWallet"]!["capacity"]}", "the answer carries the level, price and turns");
        var replay = await server.SendAsync(() => server.PostAsync(UpgradePath, Body(revision, "Capacity"), "mch08-ok"));
        Check.Equal(ok.Body, replay.Body, "a retry returns the same answer");

        var build = await server.SendAsync(() => server.PostAsync("/api/v1/empire/build", $$"""{"expectedRevision":{{revision + 1}},"buildingId":"Palace"}""", "mch08-build"));
        Check.Equal(200, build.Status, "empire build " + build.Body);
        var read = await server.Client.GetAsync("/api/v1/empire");
        Check.True((int)read.StatusCode == 200 && (await read.Content.ReadAsStringAsync()).Contains("\"tierName\":\"Empire I\"", StringComparison.Ordinal), "GET /api/v1/empire");
    }

    [Spec("MCH-09", "Config validation rejects bad Machine, Empire and generator sections (costs, growth, caps, kinds, useless levels, ids, tier references, pools)")]
    public static void Validation()
    {
        var config = ShippedV5();
        Check.Empty(GameConfigValidator.Validate(config), "the shipped v5 sections are valid");
        var track = config.Machine!.Tracks[0];
        var building = config.Empire!.Buildings[0];
        var tier = config.Empire.Tiers[0];

        Expect(config with { Machine = new MachineRules { Tracks = [track with { BaseCost = 0 }] } }, "machine.tracks[0].baseCost", "zero cost");
        Expect(config with { Machine = new MachineRules { Tracks = [track with { GrowthBasisPoints = 9_999 }] } }, "machine.tracks[0].growthBasisPoints", "growth below x1");
        Expect(config with { Machine = new MachineRules { Tracks = [track with { Effect = track.Effect with { Kind = "Teleport" } }] } }, "machine.tracks[0].effect.kind", "unknown effect");
        Expect(config with { Machine = new MachineRules { Tracks = [track with { Effect = new MachineEffectRule(MetaEffectKinds.ExtraChainReplays, 9, 0, 3), MaxLevel = 1 }] } }, "machine.tracks[0].effect.cap", "a cap above the hard bound");
        Expect(config with { Machine = new MachineRules { Tracks = [track with { MaxLevel = 40 }] } }, "machine.tracks[0].maxLevel", "levels that add nothing");
        Expect(config with { Machine = new MachineRules { Tracks = [track, track] } }, "machine.tracks[1]", "duplicate track ids");
        Expect(config with { Empire = config.Empire with { Buildings = [building, building] } }, "empire.buildings[1]", "duplicate building ids");
        Expect(config with { Empire = config.Empire with { Tiers = [tier with { Buildings = ["Palace", "Castle"] }] } }, "empire.tiers[0].buildings", "a tier with an unknown building");
        Expect(config with { Empire = config.Empire with { Tiers = [tier, config.Empire.Tiers[1] with { LevelCap = tier.LevelCap }] } }, "empire.tiers[1].levelCap", "a cap that does not rise");
        Expect(config with { Empire = config.Empire with { Tiers = [tier with { ThemeId = "underwater" }] } }, "empire.tiers[0].themeId", "a theme the renderer cannot draw");
        Expect(config with { Empire = config.Empire with { Buildings = [building with { Unlock = new EmpireUnlockRule(1, MetaEffectKinds.ReactionBonus, 5) { AbilityId = "BaseReward" } }] } }, "empire.buildings[0].unlock.abilityId", "a reaction bonus for a non-reaction");
        Expect(config with { Empire = config.Empire with { Buildings = [building with { Unlock = new EmpireUnlockRule(1, MetaEffectKinds.RewardBonusBasisPoints, 9_000) }] } }, "empire.buildings[0].unlock.amount", "an unbounded unlock");
        Expect(config with { Generator = config.Generator! with { Themes = [] } }, "generator.themes", "an empty theme pool");
        Expect(config with { Generator = config.Generator! with { BuildingVariants = ["classic", "gold-plated"] } }, "generator.buildingVariants", "an unprepared variant");
        Expect(config with { Generator = config.Generator! with { FirstLevelCap = 1 } }, "generator.firstLevelCap", "generated worlds that do not continue the tiers");
        Expect(config with { Generator = config.Generator! with { WorldCostGrowthBasisPoints = 10_000 } }, "generator.worldCostGrowthBasisPoints", "generated worlds cheaper than the last tier");

        var schema = ConfigCases.Validate(c =>
        {
            ConfigEdit.UseV5(c);
            c["machine"]!["tracks"]![0]!["price"] = 1;
        });
        ConfigCases.ExpectIssue(schema, "machine.tracks", "the strict schema rejects unknown properties");
        var growth = ConfigCases.Validate(c =>
        {
            ConfigEdit.UseV5(c);
            c["empire"]!["buildings"]![0]!["growthBasisPoints"] = 5_000;
        });
        ConfigCases.ExpectIssue(growth, "empire.buildings", "the schema rejects growth below x1");
    }

    [Spec("EMP-01", "Empire buildings level up for their formula cost, grow visual layers, wait for their tier (NotReady) and stop at the tier cap (LimitReached)")]
    public static async Task BuildingLevels()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await Prepare(world, 100_000);
        var palace = world.Host.Configs.Active.Empire!.FindBuilding("Palace")!;
        var costs = new List<long>();
        for (int level = 0; level < 3; level++)
        {
            var answer = Check.Ok(await Build(world, "Palace"), $"Palace level {level + 1}");
            costs.Add(answer.CoinsSpent);
            Check.Equal(MachineMath.Cost(palace.BaseCost, palace.GrowthBasisPoints, level), answer.CoinsSpent, "cost by formula");
        }

        Check.Equal("200 260 338", string.Join(' ', costs), "x1.3 per level in the first world");
        var view = (await world.BootstrapAsync()).Meta!.Empire!;
        var built = view.Buildings.Single(b => b.Id == "Palace");
        Check.Equal("3 3 base,towers", $"{built.Level} {built.MaxLevel} {string.Join(',', built.Layers)}", "layers grow with the level");
        Check.True(built.NextCost is null && !built.Affordable, "no next cost at the tier cap");
        Check.Equal("base,towers,statues,effects", string.Join(',', view.LayerOrder), "drawing order base, towers, statues, effects");

        var before = world.StateBytes();
        Check.Fails(await Build(world, "Palace"), GameErrorCode.LimitReached, "at the tier cap");
        Check.Fails(await Build(world, "LegacyTemple"), GameErrorCode.NotReady, "a building of a later tier");
        Check.Fails(await Build(world, "Castle"), GameErrorCode.ValidationFailed, "unknown building");
        Check.True(before.SequenceEqual(world.StateBytes()), "refusals change nothing");
        Check.False(view.Buildings.Single(b => b.Id == "LegacyTemple").InTier, "the view marks later buildings");
        Check.Equal(3, world.State().Ledger.Recent.Count(t => t.Reason == LedgerReasons.EmpireBuild), "one EmpireBuild transaction per level");
    }

    [Spec("EMP-02", "Empire unlocks are small and bounded: Lightning Tower level 3 adds 5% to LightningStrike, Chain Reactor's top level one Chain replay, never above the clamps")]
    public static async Task BoundedUnlocks()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await Prepare(world, 100_000);
        Check.Ok(await Build(world, "LightningTower"), "level 1");
        Check.Ok(await Build(world, "LightningTower"), "level 2");
        Check.Empty(MetaEffects.Compute(world.State(), world.Host.Configs.Active).ReactionBonuses, "no bonus before level 3");
        Check.Ok(await Build(world, "LightningTower"), "level 3");
        var bonus = MetaEffects.Compute(world.State(), world.Host.Configs.Active);
        Check.Equal("LightningStrike:5", string.Join(',', bonus.ReactionBonuses.Select(r => $"{r.AbilityId}:{r.Percent}")), "+5% Lightning");
        var tower = (await world.BootstrapAsync()).Meta!.Empire!.Buildings.Single(b => b.Id == "LightningTower");
        Check.Equal("True Level 3: +5% Lightning strikes", $"{tower.UnlockActive} {tower.UnlockText}", "the view explains the unlock");

        var config = ShippedV5();
        var reactor = Fresh(config) with { Empire = new EmpireState { Buildings = [new("ChainReactor", 5)] } };
        Check.Equal(1, MetaEffects.Compute(reactor, config).ExtraChainReplays, "Chain Reactor's top level adds one replay");
        var both = reactor with { Machine = new MachineState { Tracks = [new("ChainMastery", 2)] } };
        Check.Equal(MetaEffects.MaxExtraChainReplays, MetaEffects.Compute(both, config).ExtraChainReplays, "Machine plus Empire stays within the clamp");
    }

    [Spec("EMP-03", "Completing a tier prestiges automatically into the next world, keeps every level, raises the cap and continues into generated worlds")]
    public static async Task PrestigeKeepsProgress()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        await Prepare(world, 10_000_000);
        var config = world.Host.Configs.Active;
        var first = config.Empire!.Tiers[0];
        EmpireBuildResponse? last = null;
        foreach (string id in first.Buildings)
        {
            for (int level = 0; level < first.LevelCap; level++)
            {
                last = Check.Ok(await Build(world, id), $"{id} level {level + 1}");
                Check.Equal(id == first.Buildings[^1] && level == first.LevelCap - 1, last.Prestiged, $"prestige only on the build that completes the tier ({id} {level + 1})");
            }
        }

        var empire = world.State().Empire;
        Check.Equal("1 1", $"{empire.PrestigeTier} {empire.WorldIndex}", "tier II in the second world");
        Check.True(first.Buildings.All(b => empire.LevelOf(b) == first.LevelCap), "every level is kept");
        var view = last!.Empire;
        Check.Equal("Empire II golden-temple 5 False", $"{view.TierName} {view.World.ThemeId} {view.World.LevelCap} {view.World.Generated}", "the next tier's world raises the cap");
        Check.Equal(MachineMath.Cost(200, 13_000, 3, 15_000), view.Buildings.Single(b => b.Id == "Palace").NextCost, "costs continue from the kept level with the world multiplier");
        Check.True(view.Buildings.Single(b => b.Id == "LegacyTemple").InTier, "tier II opens new buildings");

        // Past the hand-made tiers the Empire continues with generated worlds.
        int handMade = config.Empire.Tiers.Count;
        await Prepare(world, 0, s => s with
        {
            Empire = new EmpireState
            {
                PrestigeTier = handMade,
                WorldIndex = handMade,
                WorldPlayerLevel = 1,
                Buildings = config.Empire.Buildings.Select(b => new BuildingLevel(b.Id, config.Empire.Tiers[^1].LevelCap)).ToList(),
            },
        });
        var generated = (await world.BootstrapAsync()).Meta!.Empire!;
        Check.True(generated.World.Generated && config.Generator!.Themes.Contains(generated.World.ThemeId), "a generated world from the theme pool");
        Check.Equal(ProgressionGenerator.LevelCap(config.Generator!, handMade), generated.World.LevelCap, "its cap follows the formula");
        Check.Equal("Empire IV", generated.TierName, "tier IV");
        Check.True(generated.NextWorld is { Generated: true }, "and another world follows");
        var built = Check.Ok(await Build(world, "Statues"), "build in a generated world");
        Check.Equal(config.Empire.Tiers[^1].LevelCap + 1, built.Level, "levels keep rising");

        var report = await world.Host.AuditVerifier.VerifyAsync(world.PlayerId, CancellationToken.None);
        Check.True(report.IsIntact, "audit intact: " + string.Join("; ", report.Issues.Select(i => $"{i.Code} {i.Message}")));
    }

    [Spec("GEN-01", "ProgressionGenerator.Generate is pure: the same (playerLevel, worldIndex, seed) gives an identical world")]
    public static void Deterministic()
    {
        var config = ShippedV5();
        var ids = config.Empire!.Buildings.Select(b => b.Id).ToList();
        foreach (var (level, index, seed) in new[] { (1, 3, 42L), (7, 12, -9_000_000_000L), (40, 250, long.MaxValue) })
        {
            string a = JsonSerializer.Serialize(ProgressionGenerator.Generate(config.Generator!, ids, level, index, seed));
            string b = JsonSerializer.Serialize(ProgressionGenerator.Generate(config.Generator!, ids.ToList(), level, index, seed));
            Check.Equal(a, b, $"same input ({level}, {index}, {seed})");
        }

        Check.Equal(EmpireRulesEngine.SeedOf("player-a"), EmpireRulesEngine.SeedOf("player-a"), "a player's seed is stable");
        Check.NotEqual(EmpireRulesEngine.SeedOf("player-a"), EmpireRulesEngine.SeedOf("player-b"), "players get their own worlds");
        Check.Equal(0xcbf29ce484222325UL, ProgressionGenerator.Hash(string.Empty), "FNV-1a offset basis: the hash never depends on the runtime");
    }

    [Spec("GEN-02", "Different seeds and world indexes give varied worlds (themes, palettes, names, building variants)")]
    public static void Varies()
    {
        var config = ShippedV5();
        var ids = config.Empire!.Buildings.Select(b => b.Id).ToList();
        var bySeed = Enumerable.Range(0, 60).Select(s => ProgressionGenerator.Generate(config.Generator!, ids, 5, 4, s * 7_919L)).ToList();
        Check.True(bySeed.Select(w => w.ThemeId).Distinct().Count() >= 4, "seeds vary the theme");
        Check.True(bySeed.Select(w => w.PaletteVariant).Distinct().Count() >= 3, "seeds vary the palette");
        Check.True(bySeed.Select(w => w.DisplayName).Distinct().Count() >= 20, "seeds vary the name");
        var byWorld = Enumerable.Range(3, 40).Select(i => ProgressionGenerator.Generate(config.Generator!, ids, 5, i, 12_345)).ToList();
        Check.True(byWorld.Select(w => w.ThemeId).Distinct().Count() >= 4, "worlds vary the theme");
        Check.True(byWorld.Select(w => string.Join(',', w.Buildings.Select(b => b.VariantId))).Distinct().Count() >= 30, "worlds vary the building variants");
    }

    [Spec("GEN-03", "Generated worlds only recombine configured ids: themes, palettes, building variants, name parts and the configured buildings")]
    public static void OnlyConfiguredIds()
    {
        var config = ShippedV5();
        var rules = config.Generator!;
        var ids = config.Empire!.Buildings.Select(b => b.Id).ToList();
        for (int seed = -50; seed < 50; seed++)
        {
            for (int index = 0; index < 30; index++)
            {
                var w = ProgressionGenerator.Generate(rules, ids, 1 + (seed & 15), index, seed * 1_000_003L);
                string[] name = w.DisplayName.Split(' ');
                Check.True(
                    rules.Themes.Contains(w.ThemeId)
                    && rules.PaletteVariants.Contains(w.PaletteVariant)
                    && GameConfigValidator.KnownThemes.Contains(w.ThemeId)
                    && w.Buildings.Select(b => b.BuildingId).SequenceEqual(ids)
                    && w.Buildings.All(b => rules.BuildingVariants.Contains(b.VariantId) && b.TargetLevel == w.LevelCap)
                    && name.Length == 2 && rules.NamePrefixes.Contains(name[0]) && rules.NameSuffixes.Contains(name[1]),
                    $"world {index} of seed {seed} uses only configured ids: {JsonSerializer.Serialize(w)}");
            }
        }
    }

    [Spec("GEN-04", "Generated costs and targets grow monotonically with worldIndex and continue the hand-made tiers")]
    public static void MonotonicCosts()
    {
        var config = ShippedV5();
        var rules = config.Generator!;
        var palace = config.Empire!.FindBuilding("Palace")!;
        foreach (int level in new[] { 1, 10, 60 })
        {
            int previous = 0;
            long previousCost = 0;
            for (int index = 0; index <= 300; index++)
            {
                int multiplier = ProgressionGenerator.CostMultiplier(rules, level, index);
                long cost = MachineMath.Cost(palace.BaseCost, palace.GrowthBasisPoints, 5, multiplier);
                Check.True(index > 30 ? multiplier >= previous : multiplier > previous, $"multiplier rises with the world (level {level}, world {index}: {previous} -> {multiplier})");
                Check.True(cost >= previousCost, "building costs never fall");
                Check.True(multiplier <= ProgressionGenerator.MaxCostMultiplierBasisPoints, "bounded");
                previous = multiplier;
                previousCost = cost;
            }
        }

        Check.True(Enumerable.Range(0, 50).All(i => ProgressionGenerator.LevelCap(rules, i + 1) > ProgressionGenerator.LevelCap(rules, i)), "targets rise with the world");
        Check.True(ProgressionGenerator.CostMultiplier(rules, 9, 3) > ProgressionGenerator.CostMultiplier(rules, 1, 3), "a higher player level scales costs");
        Check.Equal(ProgressionGenerator.CostMultiplier(rules, 31, 3), ProgressionGenerator.CostMultiplier(rules, 99, 3), "the level factor is capped");

        var tiers = config.Empire.Tiers;
        var worlds = Enumerable.Range(0, tiers.Count + 5).Select(i => EmpireRulesEngine.World(config, i, 1, 77)!).ToList();
        Check.True(worlds.Zip(worlds.Skip(1)).All(p => p.Second.LevelCap > p.First.LevelCap && p.Second.CostMultiplierBasisPoints >= p.First.CostMultiplierBasisPoints), "hand-made then generated worlds keep rising");
        Check.True(worlds.Take(tiers.Count).All(w => !w.Generated) && worlds.Skip(tiers.Count).All(w => w.Generated), "generated worlds start when the hand-made ones run out");
    }

    private static GameConfig ShippedV5() => ConfigCases.Repo.Find("v5")!;

    private static PlayerState Fresh(GameConfig config) =>
        PlayerFactory.Create("player_spec", "seq_spec", config, TestWorld.Epoch);

    private static void Expect(GameConfig config, string path, string what)
    {
        var issues = GameConfigValidator.Validate(config);
        Check.True(issues.Any(i => i.Path.StartsWith(path, StringComparison.Ordinal)), $"{what}: expected an issue at {path} but got: {ConfigCases.Format(issues)}");
    }

    private static Task<GameResult<MachineUpgradeResponse>> Upgrade(TestWorld world, string trackId) =>
        world.Host.MachineEmpire.UpgradeAsync(world.PlayerId, world.NextKey("upgrade"), world.State().Revision, trackId, CancellationToken.None);

    private static Task<GameResult<EmpireBuildResponse>> Build(TestWorld world, string buildingId) =>
        world.Host.MachineEmpire.BuildAsync(world.PlayerId, world.NextKey("build"), world.State().Revision, buildingId, CancellationToken.None);

    private static string Body(long revision, string trackId) => $$"""{"expectedRevision":{{revision}},"trackId":"{{trackId}}"}""";

    /// <summary>Grants Coins through the ledger (so the audit can explain them) and applies an optional edit, as one saved revision.</summary>
    private static async Task Prepare(TestWorld world, long coins, Func<PlayerState, PlayerState>? edit = null)
    {
        var document = (await world.Host.Repository.LoadAsync(world.PlayerId, CancellationToken.None))!;
        var state = document.State;
        if (coins > 0)
        {
            state = Check.Ok(Economy.Apply(state, [new CurrencyChange(Currencies.Coins, coins, LedgerReasons.Achievement, "spec")], world.NextKey("grant"), world.Clock.UtcNow), "grant Coins");
        }

        state = (edit?.Invoke(state) ?? state) with { Revision = document.State.Revision + 1 };
        await world.Host.Repository.SaveAsync(document with { State = state }, document.State.Revision, CancellationToken.None);
    }
}

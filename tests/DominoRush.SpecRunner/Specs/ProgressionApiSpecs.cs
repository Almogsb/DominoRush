using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Phase 4 over HTTP and in the audit ledger: progression in the API, the new routes, their audit rules and the dev tools.</summary>
internal static class ProgressionApiSpecs
{
    private const string UpgradePath = "/api/v1/upgrades/capacity";
    private const string LoadoutPath = "/api/v1/legacy-loadout";

    [Spec("API-09", "Bootstrap and TOPPLE carry the player's progression; the progression routes answer with the new state or structured 400, 409 and 422 errors")]
    public static async Task ProgressionOverHttp()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV4, start: false);
        await using var server = await TestServer.StartAsync(world);
        var boot = await server.BootstrapAsync();
        var flags = boot["featureFlags"]!;
        foreach (string flag in new[] { "toppleCharge", "perfectTopple", "legacy", "capacityUpgrades", "toppleMultiplier", "chainReactions", "combos" })
        {
            Check.True(flags[flag]!.GetValue<bool>(), $"flag {flag}");
        }

        var p = boot["progression"]!;
        Check.Equal("1 0 0 2 40", Text(p["level"], p["charge"], p["lifetimeCharge"], p["nextLevel"]!["level"], p["nextLevel"]!["lifetimeCharge"]), "level, Charge and the next threshold");
        Check.Equal("Legacy:2,Freeze:3,Magnet:4", string.Join(",", p["unlocks"]!.AsArray().Select(u => $"{u!["stoneId"]}:{u["unlockLevel"]}")), "stones still to unlock");
        Check.Equal("0 200 5000 Coins", Text(p["multiplierBonusBasisPoints"], p["multiplierStepBasisPoints"], p["multiplierMaxBonusBasisPoints"], string.Join(",", p["multiplierRewardTypes"]!.AsArray().Select(t => t!.GetValue<string>()))), "multiplier");
        var quote = p["capacityUpgrade"]!;
        Check.Equal("30 100 40 5 35 false false", Text(quote["capacity"], quote["maxCapacity"], quote["cost"], quote["step"], quote["capacityAfter"], quote["atMaximum"], quote["affordable"]), "the capacity upgrade quote");
        Check.Equal("perfect-0000", p["perfectTarget"]!["target"]!["targetId"]!.GetValue<string>(), "a Perfect target");
        Check.True(p["perfectTarget"]!["description"]!.GetValue<string>().Length > 0, "with its description");
        Check.Equal("0 0 3 true 0 Coins=45", Text(p["inventory"]!.AsArray().Count, p["loadout"]!.AsArray().Count, p["loadoutSlots"], p["loadoutEditable"], p["frozenBank"]!.AsArray().Count, string.Join(",", p["frozenBankCap"]!.AsArray().Select(a => $"{a!["rewardType"]}={a["amount"]}"))), "Legacy and Freeze");
        Check.True(boot["activeSequence"]!["preview"]!["progression"] is JsonObject, "the preview includes progression");

        var (status, body, _) = await server.SendAsync(() => server.PostAsync(UpgradePath, Revision(1), "api09-upgrade-poor"));
        Check.Equal("422 NotEnoughCharge", Text(status, ErrorCode(body)), "an upgrade without Charge");
        var unknown = await PutAsync(server, LoadoutPath, """{"expectedRevision":1,"items":["Nope"]}""", "api09-loadout-unknown");
        Check.Equal("400 ValidationFailed", Text(unknown.Status, ErrorCode(unknown.Body)), "an unknown item");
        var cleared = await PutAsync(server, LoadoutPath, """{"expectedRevision":1,"items":[]}""", "api09-loadout-empty");
        Check.Equal(200, cleared.Status, "an empty loadout: " + cleared.Body);
        var answer = JsonNode.Parse(cleared.Body)!;
        Check.Equal("2 30 0", Text(answer["revision"], answer["turnWallet"]!["capacity"], answer["progression"]!["loadout"]!.AsArray().Count), "the answer carries the new revision, turns and progression");
        var stale = await PutAsync(server, LoadoutPath, """{"expectedRevision":1,"items":[]}""", "api09-loadout-stale");
        Check.Equal("409 RevisionConflict", Text(stale.Status, ErrorCode(stale.Body)), "a stale revision");

        long revision = 2;
        for (int i = 0; i < 6; i++)
        {
            var placed = await server.SendAsync(() => server.PostAsync("/api/v1/place", Revision(revision), $"api09-place-{i:D2}"));
            Check.Equal(200, placed.Status, "place " + placed.Body);
            revision++;
        }

        var locked = await PutAsync(server, LoadoutPath, Revision(revision).Replace("}", ",\"items\":[]}", StringComparison.Ordinal), "api09-loadout-locked");
        Check.Equal("422 SequenceNotEmpty", Text(locked.Status, ErrorCode(locked.Body)), "the loadout is locked by the first PLACE");
        var sequence = (await server.BootstrapAsync())["activeSequence"]!["sequenceId"]!.GetValue<string>();
        string topple = new JsonObject { ["expectedRevision"] = revision, ["sequenceId"] = sequence, ["animationMode"] = AnimationModes.Skip }.ToJsonString();
        var run = await server.SendAsync(() => server.PostAsync("/api/v1/topple", topple, "api09-topple"));
        Check.Equal(200, run.Status, "topple " + run.Body);
        var progress = JsonNode.Parse(run.Body)!["progress"]!;
        int charge = progress["charge"]!["total"]!.GetValue<int>();
        Check.True(charge >= 9 && progress["charge"]!["qualifying"]!.GetValue<bool>(), "the TOPPLE response carries its Charge award");
        Check.True(progress["nextPerfectTarget"] is JsonObject && progress["frozen"] is JsonObject && progress["legacyDrops"] is JsonArray, "and the rest of its progression");
        Check.True(JsonNode.Parse(run.Body)!["ledgerSummary"]!["progressionTotals"] is JsonArray, "the ledger summary lists progression totals");
        Check.Equal(charge, (await server.BootstrapAsync())["progression"]!["charge"]!.GetValue<int>(), "the bootstrap shows the new Charge");
    }

    [Spec("SEC-05", "The progression routes enforce their method (405 with Allow), the Idempotency-Key header, JSON and strict intents; refused requests change nothing")]
    public static async Task ProgressionRoutesHardened()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV4, start: false);
        await using var server = await TestServer.StartAsync(world);
        string statePath = Directory.GetFiles(Path.Combine(world.DataDirectory, "players"), "state.json", SearchOption.AllDirectories).Single();
        byte[] before = File.ReadAllBytes(statePath);
        foreach (var (method, path, allow) in new[]
        {
            (HttpMethod.Get, UpgradePath, "POST"),
            (HttpMethod.Put, UpgradePath, "POST"),
            (HttpMethod.Delete, UpgradePath, "POST"),
            (HttpMethod.Post, LoadoutPath, "PUT"),
            (HttpMethod.Get, LoadoutPath, "PUT"),
            (HttpMethod.Patch, LoadoutPath, "PUT"),
        })
        {
            var response = await server.Client.SendAsync(new HttpRequestMessage(method, path));
            string body = await response.Content.ReadAsStringAsync();
            Check.Equal(405, (int)response.StatusCode, $"{method} {path}");
            Check.Equal(allow, string.Join(", ", response.Content.Headers.Allow), $"{method} {path}: Allow");
            Check.Equal("MethodNotAllowed", ErrorCode(body), $"{method} {path}: error code");
        }

        var cases = new (string What, HttpMethod Method, string Path, string Body, string? Key, string ContentType, int Status)[]
        {
            ("upgrade without a key", HttpMethod.Post, UpgradePath, Revision(1), null, "application/json", 400),
            ("loadout without a key", HttpMethod.Put, LoadoutPath, """{"expectedRevision":1,"items":[]}""", null, "application/json", 400),
            ("upgrade as text", HttpMethod.Post, UpgradePath, Revision(1), "sec05-text-key", "text/plain", 415),
            ("upgrade naming its own capacity", HttpMethod.Post, UpgradePath, """{"expectedRevision":1,"capacity":100}""", "sec05-extra-key", "application/json", 400),
            ("upgrade paying its own price", HttpMethod.Post, UpgradePath, """{"expectedRevision":1,"cost":0}""", "sec05-cost-key", "application/json", 400),
            ("loadout with ranks", HttpMethod.Put, LoadoutPath, """{"expectedRevision":1,"items":[],"ranks":{"GoldenLegacy":3}}""", "sec05-rank-key", "application/json", 400),
            ("loadout items not an array", HttpMethod.Put, LoadoutPath, """{"expectedRevision":1,"items":"GoldenLegacy"}""", "sec05-type-key", "application/json", 400),
            ("loadout items not strings", HttpMethod.Put, LoadoutPath, """{"expectedRevision":1,"items":[1]}""", "sec05-item-key", "application/json", 400),
            ("loadout of 17 items", HttpMethod.Put, LoadoutPath, "{\"expectedRevision\":1,\"items\":[" + string.Join(",", Enumerable.Range(0, 17).Select(i => $"\"I{i}\"")) + "]}", "sec05-many-key", "application/json", 400),
            ("loadout without items", HttpMethod.Put, LoadoutPath, Revision(1), "sec05-none-key", "application/json", 400),
        };
        foreach (var c in cases)
        {
            var request = new HttpRequestMessage(c.Method, c.Path) { Content = new StringContent(c.Body, Encoding.UTF8) };
            request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(c.ContentType);
            if (c.Key is not null)
            {
                request.Headers.TryAddWithoutValidation("Idempotency-Key", c.Key);
            }

            var response = await server.Client.SendAsync(request);
            Check.Equal(c.Status, (int)response.StatusCode, $"{c.What}: {await response.Content.ReadAsStringAsync()}");
        }

        Check.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(statePath)), "no refused request changed the state");
    }

    [Spec("AUD-08", "The audit records Charge, capacity, multiplier, Legacy and Freeze balances; TOPPLE Charge awards, capacity upgrades and loadout changes verify exactly, and tampering with them is detected")]
    public static async Task ProgressionAudited()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV4);
        var tools = new DevPlayerTools(world.Host.Context);
        await world.PlaceManyAsync(6);
        var topple = Check.Ok(await world.ToppleAsync(), "topple");
        Check.Ok(await tools.GrantChargeAsync(world.PlayerId, world.State().Revision, 100, CancellationToken.None), "dev: Charge");
        Check.Ok(await world.Host.UpgradeCapacity.ExecuteAsync(world.PlayerId, new UpgradeCapacityCommand("aud08-upgrade", world.State().Revision), CancellationToken.None), "upgrade");
        Check.Ok(await tools.GiveLegacyItemAsync(world.PlayerId, world.State().Revision, "GoldenLegacy", CancellationToken.None), "dev: Legacy item");
        Check.Ok(await world.Host.SetLegacyLoadout.ExecuteAsync(world.PlayerId, new SetLegacyLoadoutCommand("aud08-loadout", world.State().Revision, ["GoldenLegacy"]), CancellationToken.None), "loadout");
        await world.PlaceManyAsync(5);
        Check.Ok(await world.ToppleAsync(), "second topple");

        var records = AuditFile.Records(world).Select(r => r.Record).ToList();
        Check.Equal("Create Place*6 Topple Other Upgrade Other Loadout Place*5 Topple", Runs(records.Select(r => r.Kind)), "one record per commit, with its kind");
        Check.Equal("aud08-upgrade aud08-loadout", Text(records.Single(r => r.Kind == AuditKinds.Upgrade).Request!.IdempotencyKey, records.Single(r => r.Kind == AuditKinds.Loadout).Request!.IdempotencyKey), "upgrade and loadout records name their intent");

        var toppleRecord = records.First(r => r.Kind == AuditKinds.Topple);
        int award = topple.Progress!.Charge.Total;
        Check.Equal(Text(award, award, 0), Text(Delta(toppleRecord, AuditBalances.Charge, AuditBalances.ChargeBalance), Delta(toppleRecord, AuditBalances.Charge, AuditBalances.ChargeLifetime), Delta(toppleRecord, AuditBalances.Charge, AuditBalances.ChargeSpent)), "TOPPLE: Charge and lifetime rise by the award");
        var upgrade = records.Single(r => r.Kind == AuditKinds.Upgrade);
        Check.Equal(
            "-40 40 0 5 1 5 0",
            Text(
                Delta(upgrade, AuditBalances.Charge, AuditBalances.ChargeBalance), Delta(upgrade, AuditBalances.Charge, AuditBalances.ChargeSpent), Delta(upgrade, AuditBalances.Charge, AuditBalances.ChargeLifetime),
                Delta(upgrade, AuditBalances.Turns, AuditBalances.TurnsCapacity), Delta(upgrade, AuditBalances.Progression, AuditBalances.CapacityUpgrades), Delta(upgrade, AuditBalances.Progression, AuditBalances.CapacityGained),
                Delta(upgrade, AuditBalances.Wallet, "Coins")),
            "upgrade: -40 Charge for +5 capacity, wallet untouched");
        var loadout = records.Single(r => r.Kind == AuditKinds.Loadout);
        Check.Equal(SpecJson.Serialize(loadout.Before!.Balances), SpecJson.Serialize(loadout.After.Balances), "a loadout change changes no balance");
        Check.Equal(1L, AuditBalances.Amount(loadout.After, AuditBalances.Legacy, "GoldenLegacy"), "Legacy ranks are audited");
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "after progression mutations");

        string path = world.Host.Audit.PathFor(world.PlayerId);
        string original = File.ReadAllText(path);
        var lines = AuditFile.Lines(world);
        int Line(string kind) => records.FindIndex(r => r.Kind == kind);
        async Task ExpectAsync(string what, string kind, string balance, string key, long add, string code)
        {
            var edited = lines.ToList();
            int index = Line(kind);
            edited[index] = Reseal(edited[index], balance, key, add);
            File.WriteAllText(path, string.Join("\n", edited) + "\n");
            var report = await AuditFile.VerifyAsync(world);
            Check.True(report.Issues.Any(i => i.Code == code && i.Severity == AuditSeverity.Error), $"{what}: expected {code} but got {AuditFile.Describe(report)}");
            File.WriteAllText(path, original);
        }

        await ExpectAsync("an upgrade that also bought capacity", AuditKinds.Upgrade, AuditBalances.Turns, AuditBalances.TurnsCapacity, 5, "UpgradeMismatch");
        await ExpectAsync("an upgrade that cost less", AuditKinds.Upgrade, AuditBalances.Charge, AuditBalances.ChargeBalance, 10, "UpgradeMismatch");
        await ExpectAsync("an upgrade that filled the new room", AuditKinds.Upgrade, AuditBalances.Turns, AuditBalances.TurnsCurrent, 11, "UpgradeMismatch");
        await ExpectAsync("a TOPPLE with more Charge than its run", AuditKinds.Topple, AuditBalances.Charge, AuditBalances.ChargeBalance, 7, "ChargeMismatch");
        await ExpectAsync("a TOPPLE that raised the multiplier on its own", AuditKinds.Topple, AuditBalances.Progression, AuditBalances.MultiplierBonus, 400, "ProgressMismatch");
        await ExpectAsync("a loadout change that paid Coins", AuditKinds.Loadout, AuditBalances.Wallet, "Coins", 1, "LoadoutChangedBalances");
        await ExpectAsync("a PLACE that granted Charge", AuditKinds.Place, AuditBalances.Charge, AuditBalances.ChargeBalance, 1, "ProgressionChangedByPlace");
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "restored");
    }

    [Spec("AUD-09", "The audit records Legacy card copies: TOPPLE copies verify against the run, PLACE never changes them, and records written before copies were audited still verify")]
    public static async Task LegacyCopiesAudited()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV5);
        var tools = new DevPlayerTools(world.Host.Context);
        for (int i = 0; i < 3; i++)
        {
            Check.Ok(await tools.GiveLegacyItemAsync(world.PlayerId, world.State().Revision, "GoldenLegacy", CancellationToken.None), $"dev: Golden card {i + 1}");
        }

        Check.Equal(1, world.State().Inventory.Single(s => s.ItemId == "GoldenLegacy").Copies, "the third card is a copy");
        await world.PlaceManyAsync(6);
        Check.Ok(await world.ToppleAsync(), "topple");
        var stack = world.State().Inventory.Single(s => s.ItemId == "GoldenLegacy");
        var records = AuditFile.Records(world).Select(r => r.Record).ToList();
        Check.Equal(Text(stack.Rank, stack.Copies), Text(AuditBalances.Amount(records[^1].After, AuditBalances.Legacy, "GoldenLegacy"), AuditBalances.Amount(records[^1].After, AuditBalances.LegacyCopies, "GoldenLegacy")), "rank and copies are audited");
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "with card copies");

        string path = world.Host.Audit.PathFor(world.PlayerId);
        string original = File.ReadAllText(path);
        var lines = AuditFile.Lines(world);
        async Task ExpectAsync(string what, string kind, string code)
        {
            var edited = lines.ToList();
            int index = records.FindLastIndex(r => r.Kind == kind);
            edited[index] = Reseal(edited[index], AuditBalances.LegacyCopies, "GoldenLegacy", 1);
            File.WriteAllText(path, string.Join("\n", edited) + "\n");
            var report = await AuditFile.VerifyAsync(world);
            Check.True(report.Issues.Any(i => i.Code == code && i.Severity == AuditSeverity.Error), $"{what}: expected {code} but got {AuditFile.Describe(report)}");
            File.WriteAllText(path, original);
        }

        await ExpectAsync("a TOPPLE that added a copy its run does not record", AuditKinds.Topple, "ProgressMismatch");
        await ExpectAsync("a PLACE that added a copy", AuditKinds.Place, "ProgressionChangedByPlace");

        // Records written before copies were audited lack the group; the chain, re-sealed without it, still verifies.
        string prev = AuditLog.GenesisHash;
        var legacyFormat = new List<string>();
        foreach (string line in lines)
        {
            Check.True(AuditLog.TryReadSeal(line, out _, out _, out string body), "a sealed line");
            var record = AuditLog.Parse(body)!;
            AuditSnapshot? Strip(AuditSnapshot? s) => s is null ? null : s with { Balances = s.Balances.Where(b => b.Key != AuditBalances.LegacyCopies).ToDictionary(b => b.Key, b => b.Value, StringComparer.Ordinal) };
            legacyFormat.Add(AuditLog.SealRecord(record with { PrevHash = prev, Before = Strip(record.Before), After = Strip(record.After)! }, out prev));
        }

        File.WriteAllText(path, string.Join("\n", legacyFormat) + "\n");
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "records without card copies");
        File.WriteAllText(path, original);
    }

    [Spec("DEV-07", "The dev sandbox shows the draw per level, runs the bounded incentive simulation and has revision-checked progression shortcuts audited as Other; none exist on a normal server")]
    public static async Task DevProgressionTools()
    {
        using (var world = TestWorld.Create(ConfigEdit.UseV4, start: false))
        {
            await using var normal = await TestServer.StartAsync(world, devAdmin: true);
            foreach (string path in new[] { "/api/v1/dev/incentive", "/api/v1/dev/player/grant-charge", "/api/v1/dev/player/set-level", "/api/v1/dev/player/give-legacy", "/api/v1/dev/player/new-perfect-target" })
            {
                Check.Equal(404, (await PostJsonAsync(normal, path, "{}")).Status, $"normal server: {path}");
            }
        }

        using var devWorld = TestWorld.Create(ConfigEdit.UseV4, start: false);
        await using var dev = await TestServer.StartAsync(devWorld, devMode: true);
        var state = await GetJsonAsync(dev, "/api/v1/dev/state");
        var levels = state["analysis"]!["levels"]!.AsArray().Select(l => l!.AsObject()).ToList();
        Check.Equal("1:0 2:40 3:150 4:350", string.Join(" ", levels.Select(l => $"{l["level"]}:{l["lifetimeCharge"]}")), "every level with its threshold");
        string Stones(JsonObject level) => string.Join(",", level["stones"]!.AsArray().Select(s => s!["stoneId"]!.GetValue<string>()));
        Check.Equal("Chain,Fire,Gem,Gold,Lightning,Mystery,Wild", Stones(levels[0]), "level 1 draws");
        Check.Equal("Chain,Fire,Freeze,Gem,Gold,Legacy,Lightning,Magnet,Mystery,Wild", Stones(levels[3]), "level 4 draws");
        Check.True(levels.All(l => Math.Abs(l["stones"]!.AsArray().Sum(s => s!["probability"]!.GetValue<double>()) - 1) < 1e-9), "the chances of each level add up to 1");
        Check.Equal("gold-rush,gem-trio,twin-fire,rainbow", string.Join(",", levels[0]["perfectTargets"]!.AsArray().Select(t => t!.GetValue<string>())), "Perfect targets possible at level 1");

        string config = state["config"]!.ToJsonString();
        string request = $"{{\"config\":{config},\"cycles\":20,\"seed\":5}}";
        var incentive = await PostJsonAsync(dev, "/api/v1/dev/incentive", request);
        Check.Equal(200, incentive.Status, "incentive: " + incentive.Body);
        var result = JsonNode.Parse(incentive.Body)!["result"]!;
        Check.Equal("20 100 1x100,2x50,4x25,10x10,spam", Text(result["cycles"], result["stonesPerCycle"], string.Join(",", result["strategies"]!.AsArray().Select(s => s!["strategyId"]!.GetValue<string>()))), "the five strategies of spec 13.6");
        Check.True(result["acceptance"] is JsonObject && result["winners"]!.AsArray().Count > 0, "acceptance and winners");
        Check.Equal(incentive.Body, (await PostJsonAsync(dev, "/api/v1/dev/incentive", request)).Body, "a seed reproduces the simulation");
        Check.Equal(400, (await PostJsonAsync(dev, "/api/v1/dev/incentive", $"{{\"config\":{config},\"cycles\":{DevEndpointsLimit + 1},\"seed\":5}}")).Status, "the panel stays interactive: at most 5,000 cycles");
        Check.Equal(400, (await PostJsonAsync(dev, "/api/v1/dev/incentive", $"{{\"config\":{config},\"cycles\":0,\"seed\":5}}")).Status, "at least one cycle");
        var simulated = await PostJsonAsync(dev, "/api/v1/dev/simulate", $"{{\"config\":{config},\"topples\":40,\"stonesPerTopple\":10,\"seed\":3,\"level\":4}}");
        Check.Equal(200, simulated.Status, "simulate at level 4: " + simulated.Body);
        var simulation = JsonNode.Parse(simulated.Body)!["result"]!;
        Check.Equal(4, simulation["progression"]!["level"]!.GetValue<int>(), "the simulated player's level");
        Check.True(simulation["stones"]!.AsArray().Any(s => s!["stoneId"]!.GetValue<string>() == "Magnet" && s["count"]!.GetValue<long>() > 0), "level 4 draws Magnet stones");
        Check.Equal(400, (await PostJsonAsync(dev, "/api/v1/dev/simulate", $"{{\"config\":{config},\"topples\":4,\"stonesPerTopple\":10,\"seed\":3,\"level\":9}}")).Status, "a level the config does not have");

        long revision = state["player"]!["revision"]!.GetValue<long>();
        var granted = await PostJsonAsync(dev, "/api/v1/dev/player/grant-charge", Body(revision, "\"amount\":160"));
        Check.Equal(200, granted.Status, "grant Charge: " + granted.Body);
        Check.Equal("160 160 3", Text(JsonNode.Parse(granted.Body)!["progression"]!["charge"], JsonNode.Parse(granted.Body)!["progression"]!["lifetimeCharge"], JsonNode.Parse(granted.Body)!["progression"]!["level"]), "granted Charge counts as earned: level 3");
        Check.Equal(409, (await PostJsonAsync(dev, "/api/v1/dev/player/grant-charge", Body(revision, "\"amount\":160"))).Status, "a repeated shortcut is refused, never applied twice");
        Check.Equal(400, (await PostJsonAsync(dev, "/api/v1/dev/player/grant-charge", Body(revision + 1, "\"amount\":0"))).Status, "a non-positive grant");
        var level = await PostJsonAsync(dev, "/api/v1/dev/player/set-level", Body(revision + 1, "\"level\":4"));
        Check.Equal("200 4", Text(level.Status, JsonNode.Parse(level.Body)!["level"]), "set level 4");
        Check.Equal(400, (await PostJsonAsync(dev, "/api/v1/dev/player/set-level", Body(revision + 2, "\"level\":5"))).Status, "a level above the highest");
        var legacy = await PostJsonAsync(dev, "/api/v1/dev/player/give-legacy", Body(revision + 2, "\"itemId\":\"GoldenLegacy\""));
        Check.Equal(200, legacy.Status, "give a Legacy item: " + legacy.Body);
        Check.Equal("GoldenLegacy:1", string.Join(",", JsonNode.Parse(legacy.Body)!["progression"]!["inventory"]!.AsArray().Select(i => $"{i!["itemId"]}:{i["rank"]}")), "one rank");
        Check.Equal(400, (await PostJsonAsync(dev, "/api/v1/dev/player/give-legacy", Body(revision + 3, "\"itemId\":\"Nope\""))).Status, "an unknown item");
        string targetBefore = JsonNode.Parse(legacy.Body)!["progression"]!["perfectTarget"]!["target"]!["targetId"]!.GetValue<string>();
        var target = await PostJsonAsync(dev, "/api/v1/dev/player/new-perfect-target", Revision(revision + 3));
        Check.Equal(200, target.Status, "new Perfect target: " + target.Body);
        Check.NotEqual(targetBefore, JsonNode.Parse(target.Body)!["progression"]!["perfectTarget"]!["target"]!["targetId"]!.GetValue<string>(), "a new target replaces the old one");

        string audit = Directory.GetFiles(devWorld.DataDirectory, "audit.jsonl", SearchOption.AllDirectories).Single();
        var kinds = File.ReadAllLines(audit)
            .Select(line => AuditLog.TryReadSeal(line, out _, out _, out string body) ? AuditLog.Parse(body)?.Kind : null)
            .Where(kind => kind is not null)
            .ToList();
        Check.Equal("Other,Other,Other,Other", string.Join(",", kinds.TakeLast(4)), "the four dev shortcuts are audited as Other");
    }

    private const int DevEndpointsLimit = DominoRush.Server.Http.DevEndpoints.MaxPanelIncentiveCycles;

    private static string Reseal(string line, string balance, string key, long add)
    {
        Check.True(AuditLog.TryReadSeal(line, out _, out _, out string body), "a sealed line");
        var record = AuditLog.Parse(body)!;
        var balances = record.After.Balances.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, long>)p.Value.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal), StringComparer.Ordinal);
        var values = balances.GetValueOrDefault(balance)?.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal) ?? new Dictionary<string, long>(StringComparer.Ordinal);
        values[key] = values.GetValueOrDefault(key) + add;
        balances[balance] = values;
        return AuditLog.SealRecord(record with { After = record.After with { Balances = balances } }, out _);
    }

    private static long Delta(AuditRecord record, string balance, string key) =>
        AuditBalances.Amount(record.After, balance, key) - AuditBalances.Amount(record.Before, balance, key);

    /// <summary>"Place Place Place" becomes "Place*3", so a sequence of kinds reads at a glance.</summary>
    private static string Runs(IEnumerable<string> kinds)
    {
        var parts = new List<string>();
        foreach (string kind in kinds)
        {
            if (parts.Count > 0 && (parts[^1] == kind || parts[^1].StartsWith(kind + "*", StringComparison.Ordinal)))
            {
                int count = parts[^1] == kind ? 1 : int.Parse(parts[^1].AsSpan(kind.Length + 1), CultureInfo.InvariantCulture);
                parts[^1] = string.Create(CultureInfo.InvariantCulture, $"{kind}*{count + 1}");
            }
            else
            {
                parts.Add(kind);
            }
        }

        return string.Join(" ", parts);
    }

    private static string Revision(long revision) => string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{revision}}}");

    private static string Body(long revision, string fields) => string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{revision},{fields}}}");

    private static string ErrorCode(string body) => JsonNode.Parse(body)!["error"]!["code"]!.GetValue<string>();

    private static string Text(params object?[] values) =>
        string.Join(" ", values.Select(v => v is JsonNode node ? node.ToJsonString().Trim('"') : Convert.ToString(v, CultureInfo.InvariantCulture)));

    private static async Task<(int Status, string Body)> PutAsync(TestServer server, string path, string json, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        var response = await server.Client.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<(int Status, string Body)> PostJsonAsync(TestServer server, string path, string json)
    {
        var (status, body, _) = await server.SendAsync(() => server.PostAsync(path, json, null));
        return (status, body);
    }

    private static async Task<JsonObject> GetJsonAsync(TestServer server, string path)
    {
        var response = await server.Client.GetAsync(path);
        string body = await response.Content.ReadAsStringAsync();
        Check.Equal(200, (int)response.StatusCode, $"{path}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}

using System.Globalization;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Audit ledger of economy mutations (spec 11.3): <c>players/{id}/audit.jsonl</c>.</summary>
internal static class AuditSpecs
{
    [Spec("AUD-01", "Every committed PLACE and TOPPLE appends one hash-chained record with balances, run and clock time; the chain verifies")]
    public static async Task EveryCommitAudited()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV2);
        var expected = new List<(string Kind, DateTimeOffset At, string? Key)> { (AuditKinds.Create, TestWorld.Epoch, null) };
        var topples = new Dictionary<long, ToppleResponse>();
        foreach (int length in new[] { 5, 6, 7 })
        {
            for (int i = 0; i < length; i++)
            {
                world.Clock.Advance(TimeSpan.FromSeconds(7));
                string key = world.NextKey("aud01-place");
                Check.Ok(await world.PlaceAsync(key), "place");
                expected.Add((AuditKinds.Place, world.Clock.UtcNow, key));
            }

            world.Clock.Advance(TimeSpan.FromSeconds(11));
            string toppleKey = world.NextKey("aud01-topple");
            var response = Check.Ok(await world.ToppleAsync(toppleKey), "topple");
            topples[response.Revision] = response;
            expected.Add((AuditKinds.Topple, world.Clock.UtcNow, toppleKey));
        }

        var records = AuditFile.Records(world);
        Check.Equal(expected.Count, records.Count, "one record per commit");
        string previousHash = AuditLog.GenesisHash;
        for (int i = 0; i < records.Count; i++)
        {
            var (record, hash) = records[i];
            string where = $"record {i + 1}";
            Check.Equal(i + 1L, record.Seq, $"{where}: sequence number");
            Check.Equal(previousHash, record.PrevHash, $"{where}: chained to the previous record");
            Check.Equal(expected[i].Kind, record.Kind, $"{where}: kind");
            Check.Equal(expected[i].At, record.At, $"{where}: time from the injected clock");
            Check.Equal(expected[i].Key, record.Request?.IdempotencyKey, $"{where}: idempotency key of the intent");
            Check.Equal(i == 0 ? 1L : records[i - 1].Record.After.Revision + 1, record.After.Revision, $"{where}: revision after");
            if (i > 0)
            {
                Check.Equal(records[i - 1].Record.After.Revision, record.Before!.Revision, $"{where}: revision before");
            }

            if (record.Kind == AuditKinds.Topple)
            {
                var response = topples[record.After.Revision];
                Check.Equal(response.RunId, record.After.LastRun!.RunId, $"{where}: newest run");
                Check.Equal(response.OutcomeHash, record.After.LastRun.OutcomeHash, $"{where}: outcome hash");
                Check.Equal(record.Before!.Sequence.Length, response.StoneCount, $"{where}: consumed sequence length");
                Check.Equal(0, record.After.Sequence.Length, $"{where}: the new sequence is empty");
                foreach (var total in response.LedgerSummary.Totals)
                {
                    long delta = AuditBalances.Amount(record.After, AuditBalances.Wallet, total.RewardType) - AuditBalances.Amount(record.Before, AuditBalances.Wallet, total.RewardType);
                    Check.Equal(total.Amount, delta, $"{where}: {total.RewardType} delta equals the ledger");
                }
            }
            else if (record.Kind == AuditKinds.Place)
            {
                Check.Equal(record.Before!.Sequence.Length + 1, record.After.Sequence.Length, $"{where}: one stone placed");
                Check.Equal(record.Before.Sequence.Id, record.After.Sequence.Id, $"{where}: same sequence");
            }

            previousHash = hash;
        }

        var report = await AuditFile.VerifyAsync(world);
        AuditFile.ExpectComplete(report, "after three cycles");
        Check.Equal(records.Count, report.Records, "verified records");
        Check.Equal(previousHash, report.HeadHash, "head hash");
        Check.Equal(world.State().Revision, report.LastAuditedRevision, "the audit reaches the committed revision");
    }

    [Spec("AUD-02", "Idempotent retries, double submits and rejected intents append nothing")]
    public static async Task RetriesAppendNothing()
    {
        using var world = TestWorld.Create();
        Check.Ok(await world.PlaceAsync("aud02-place-a"), "place");
        int lines = AuditFile.Lines(world).Count;
        var retried = Check.Ok(await world.PlaceAsync("aud02-place-a", expectedRevision: 1), "PLACE retry");
        Check.Equal(2L, retried.Revision, "the retry returns the stored response");
        Check.Fails(await world.PlaceAsync(expectedRevision: 1), GameErrorCode.RevisionConflict, "stale revision");
        Check.Equal(lines, AuditFile.Lines(world).Count, "PLACE retry and conflict append nothing");

        await world.PlaceManyAsync(4);
        var before = world.State();
        var topple = Check.Ok(await world.ToppleAsync("aud02-topple"), "topple");
        lines = AuditFile.Lines(world).Count;
        var again = Check.Ok(await world.ToppleAsync("aud02-topple", expectedRevision: before.Revision, sequenceId: before.ActiveSequence.SequenceId), "TOPPLE retry");
        Check.Equal(topple.RunId, again.RunId, "the retry returns the stored run");
        Check.Fails(await world.ToppleAsync(), GameErrorCode.SequenceEmpty, "empty topple");
        Check.Equal(lines, AuditFile.Lines(world).Count, "TOPPLE retry and rejection append nothing");

        await world.PlaceManyAsync(3);
        var state = world.State();
        var command = new ToppleCommand("aud02-double", state.Revision, state.ActiveSequence.SequenceId, AnimationModes.Fast);
        lines = AuditFile.Lines(world).Count;
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => world.Host.ToppleSequence.ExecuteAsync(world.PlayerId, command, CancellationToken.None)));
        Check.Equal(1, results.Select(r => Check.Ok(r, "double submit").RunId).Distinct().Count(), "one run");
        Check.Equal(lines + 1, AuditFile.Lines(world).Count, "a triple submit appends one record");
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "after retries");
    }

    [Spec("AUD-03", "Tampering is detected: edited, re-sealed, removed or reordered records, an edited head and an edited run")]
    public static async Task TamperingDetected()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV2);
        await world.PlaceManyAsync(6);
        var topple = Check.Ok(await world.ToppleAsync(), "topple");
        await world.PlaceManyAsync(3);
        Check.Ok(await world.ToppleAsync(), "second topple");
        await world.PlaceManyAsync(2);
        string path = world.Host.Audit.PathFor(world.PlayerId);
        string original = File.ReadAllText(path);
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "untouched");
        var lines = AuditFile.Lines(world);
        int toppleLine = lines.FindIndex(l => l.Contains("\"kind\":\"Topple\"", StringComparison.Ordinal));

        async Task ExpectAsync(string what, Func<List<string>, List<string>> tamper, params string[] codes)
        {
            File.WriteAllText(path, string.Join("\n", tamper([.. lines])) + "\n");
            var report = await AuditFile.VerifyAsync(world);
            Check.False(report.IsIntact, $"{what}: the audit is no longer intact");
            foreach (string code in codes)
            {
                Check.True(report.Issues.Any(i => i.Code == code && i.Severity == AuditSeverity.Error), $"{what}: expected {code} but got {AuditFile.Describe(report)}");
            }

            File.WriteAllText(path, original);
        }

        await ExpectAsync("edited amount", l => Replace(l, toppleLine, AuditFile.WithCoins(l[toppleLine], +1000, reseal: false)), "HashMismatch", "LedgerMismatch");
        await ExpectAsync("edited and re-sealed", l => Replace(l, toppleLine, AuditFile.WithCoins(l[toppleLine], +1000, reseal: true)), "ChainBroken", "LedgerMismatch");
        await ExpectAsync("removed record", l => { l.RemoveAt(3); return l; }, "ChainBroken", "SequenceBroken");
        await ExpectAsync("reordered records", l => { (l[4], l[5]) = (l[5], l[4]); return l; }, "ChainBroken", "SequenceBroken");
        await ExpectAsync("edited newest record", l => Replace(l, l.Count - 1, AuditFile.WithTurns(l[^1], +5)), "HeadMismatch");

        string runFile = world.Host.FileRepository!.RunPath(world.PlayerId, topple.RunId);
        string run = File.ReadAllText(runFile);
        var node = JsonNode.Parse(run)!;
        node["rewardLedger"]![0]!["amount"] = node["rewardLedger"]![0]!["amount"]!.GetValue<long>() + 7;
        File.WriteAllText(runFile, node.ToJsonString());
        var runReport = await AuditFile.VerifyAsync(world);
        Check.True(runReport.Issues.Any(i => i.Code == "RunTampered"), "an edited run is detected: " + AuditFile.Describe(runReport));
        Check.True(runReport.Issues.Any(i => i.Code == "LedgerMismatch"), "the wallet no longer matches the edited ledger");
        File.WriteAllText(runFile, run);
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "restored");
    }

    [Spec("AUD-04", "A torn last line is reported, never stops a start, and the next record chains to the last complete one")]
    public static async Task TornLineReported()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(2);
        world.CrashOnce(AuditLog.FileName, AtomicWritePhase.TempPartiallyWritten);
        await Check.ThrowsAsync<SimulatedCrashException>(() => world.PlaceAsync(), "crash in the middle of an append");
        world.Restart();
        Check.Equal(4L, world.State().Revision, "the PLACE was committed before the append");

        var torn = await AuditFile.VerifyAsync(world);
        Check.True(torn.IsIntact, "a torn line is not tampering: " + AuditFile.Describe(torn));
        Check.False(torn.IsComplete, "but the audit is incomplete");
        Check.True(torn.Issues.Any(i => i.Code == "IncompleteRecord" && i.Line == 4), "the torn last line is reported: " + AuditFile.Describe(torn));
        Check.True(torn.Gaps.Any(g => g is { FromRevision: 3, ToRevision: 4, Where: "AfterLastRecord" }), "the missing revision is reported");

        Check.Ok(await world.PlaceAsync(), "play continues");
        var lines = AuditFile.Lines(world);
        Check.Equal(5, lines.Count, "the fragment keeps its own line");
        var records = AuditFile.Records(world);
        Check.Equal(4L, records[^1].Record.Seq, "the new record continues the sequence of complete records");
        Check.Equal(records[^2].Hash, records[^1].Record.PrevHash, "and chains to the last complete record");
        var report = await AuditFile.VerifyAsync(world);
        Check.True(report.IsIntact, "still intact: " + AuditFile.Describe(report));
        Check.True(report.Issues.Any(i => i.Code == "IncompleteRecord" && i.Line == 4), "the fragment is still reported");
        Check.True(report.Gaps.Any(g => g is { FromRevision: 3, ToRevision: 4, Where: "BetweenRecords" }), "the gap stays visible");

        await using var server = await TestServer.StartAsync(world, devAdmin: true);
        var http = await server.Client.GetAsync("/api/v1/admin/audit/verify");
        Check.Equal(200, (int)http.StatusCode, "the server starts and verifies with a torn line");
        var body = JsonNode.Parse(await http.Content.ReadAsStringAsync())!;
        Check.True(body["isIntact"]!.GetValue<bool>(), "reported intact over HTTP");
        Check.Equal(1, body["gaps"]!.AsArray().Count, "one gap over HTTP");
    }

    [Spec("AUD-05", "A crash between the state commit and the audit append leaves a reported revision gap; the retry does not append")]
    public static async Task CrashBeforeAppendIsAGap()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(5);
        var before = world.State();
        world.CrashOnce(AuditLog.FileName, AtomicWritePhase.BeforeTempWrite);
        await Check.ThrowsAsync<SimulatedCrashException>(() => world.ToppleAsync("aud05-topple"), "crash after the commit");
        world.Restart();
        Check.Equal(1, world.State().ToppleHistory.Count, "the TOPPLE was committed");

        var report = await AuditFile.VerifyAsync(world);
        Check.True(report.IsIntact, "intact: " + AuditFile.Describe(report));
        Check.True(report.Gaps.SequenceEqual([new AuditGap(before.Revision, before.Revision + 1, "AfterLastRecord")]), "the TOPPLE revision is the gap: " + AuditFile.Describe(report));

        int lines = AuditFile.Lines(world).Count;
        Check.Ok(await world.ToppleAsync("aud05-topple", expectedRevision: before.Revision, sequenceId: before.ActiveSequence.SequenceId), "retry");
        Check.Equal(lines, AuditFile.Lines(world).Count, "the idempotent retry does not append a second record");

        Check.Ok(await world.PlaceAsync(), "play continues");
        report = await AuditFile.VerifyAsync(world);
        Check.True(report.IsIntact, "intact after the next commit");
        Check.True(report.Gaps.SequenceEqual([new AuditGap(before.Revision, before.Revision + 1, "BetweenRecords")]), "the gap is kept, never filled in: " + AuditFile.Describe(report));
    }

    [Spec("AUD-06", "The audit verification endpoint exists only for local development admin and reports the ledger")]
    public static async Task VerifyEndpoint()
    {
        using (var world = TestWorld.Create(start: false))
        {
            await using var server = await TestServer.StartAsync(world);
            Check.Equal(404, (int)(await server.Client.GetAsync("/api/v1/admin/audit/verify")).StatusCode, "absent without dev admin");
        }

        using var devWorld = TestWorld.Create(start: false);
        await using var dev = await TestServer.StartAsync(devWorld, devAdmin: true);
        for (int i = 0; i < 5; i++)
        {
            long revision = (await dev.BootstrapAsync())["revision"]!.GetValue<long>();
            var (status, body, _) = await dev.SendAsync(() => dev.PostAsync("/api/v1/place", string.Create(CultureInfo.InvariantCulture, $"{{\"expectedRevision\":{revision}}}"), $"aud06-place-{i:D2}"));
            Check.Equal(200, status, "place " + body);
        }

        var boot = await dev.BootstrapAsync();
        string topple = new JsonObject
        {
            ["expectedRevision"] = boot["revision"]!.GetValue<long>(),
            ["sequenceId"] = boot["activeSequence"]!["sequenceId"]!.GetValue<string>(),
            ["animationMode"] = AnimationModes.Skip,
        }.ToJsonString();
        Check.Equal(200, (await dev.SendAsync(() => dev.PostAsync("/api/v1/topple", topple, "aud06-topple"))).Status, "topple");

        var response = await dev.Client.GetAsync("/api/v1/admin/audit/verify");
        Check.Equal(200, (int)response.StatusCode, "verify");
        Check.Equal("no-store", response.Headers.CacheControl?.ToString(), "never cached");
        var report = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Check.True(report["isIntact"]!.GetValue<bool>() && report["isComplete"]!.GetValue<bool>(), "intact and complete: " + report.ToJsonString());
        Check.Equal(7, report["records"]!.GetValue<int>(), "creation, five PLACEs and one TOPPLE");
        Check.Equal(7L, report["lastAuditedRevision"]!.GetValue<long>(), "the audit reaches the committed revision");
        Check.False(report.ToJsonString().Contains(devWorld.DataDirectory.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase), "no absolute paths in the report");
    }

    [Spec("AUD-07", "An audit file that cannot be written never fails a committed mutation; the verifier reports the gap")]
    public static async Task UnwritableAuditIsAGap()
    {
        using var world = TestWorld.Create();
        Check.Ok(await world.PlaceAsync(), "place");
        string path = world.Host.Audit.PathFor(world.PlayerId);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Check.Ok(await world.PlaceAsync(), "the commit succeeds while the audit file is locked");
        }

        Check.Equal(3L, world.State().Revision, "committed");
        Check.True(world.Diagnostics.Any(d => d.Contains("could not be written", StringComparison.Ordinal)), "the lost append is logged");
        var report = await AuditFile.VerifyAsync(world);
        Check.True(report.IsIntact, "intact");
        Check.True(report.Gaps.SequenceEqual([new AuditGap(2, 3, "AfterLastRecord")]), "the lost record is a gap: " + AuditFile.Describe(report));
    }

    private static List<string> Replace(List<string> lines, int index, string line)
    {
        lines[index] = line;
        return lines;
    }
}

internal static class AuditFile
{
    public static List<string> Lines(TestWorld world)
    {
        string text = File.ReadAllText(world.Host.Audit.PathFor(world.PlayerId));
        var lines = text.Split('\n').ToList();
        if (text.EndsWith('\n'))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    /// <summary>Complete records with their stated hash; torn lines are skipped.</summary>
    public static List<(AuditRecord Record, string Hash)> Records(TestWorld world) =>
        Lines(world)
            .Select(line => AuditLog.TryReadSeal(line, out string stated, out string computed, out string body) && AuditLog.Parse(body) is { } record
                ? (Record: record, Hash: stated, Valid: stated == computed)
                : (Record: null!, Hash: string.Empty, Valid: false))
            .Where(r => r.Valid)
            .Select(r => (r.Record, r.Hash))
            .ToList();

    public static Task<AuditReport> VerifyAsync(TestWorld world) => world.Host.AuditVerifier.VerifyAsync(world.PlayerId, CancellationToken.None);

    public static void ExpectComplete(AuditReport report, string what)
    {
        Check.True(report.IsIntact && report.IsComplete, $"{what}: the audit should be intact and complete but was {Describe(report)}");
    }

    public static string Describe(AuditReport report) =>
        $"intact={report.IsIntact}, complete={report.IsComplete}, records={report.Records}, issues=[{string.Join("; ", report.Issues.Select(i => $"{i.Severity} {i.Code} line {i.Line}: {i.Message}"))}], gaps=[{string.Join("; ", report.Gaps)}]";

    public static string WithCoins(string line, long add, bool reseal) => Edit(line, reseal, record => record with
    {
        After = record.After with { Balances = Changed(record.After.Balances, AuditBalances.Wallet, "Coins", add) },
    });

    public static string WithTurns(string line, long add) => Edit(line, reseal: true, record => record with
    {
        After = record.After with { Balances = Changed(record.After.Balances, AuditBalances.Turns, AuditBalances.TurnsCurrent, add) },
    });

    private static string Edit(string line, bool reseal, Func<AuditRecord, AuditRecord> change)
    {
        Check.True(AuditLog.TryReadSeal(line, out string stated, out _, out string body), "a sealed line");
        var changed = change(AuditLog.Parse(body)!);
        string sealedLine = AuditLog.SealRecord(changed, out _);
        if (reseal)
        {
            return sealedLine;
        }

        // Same content change, but the old seal kept: what a hand edit of the file looks like.
        AuditLog.TryReadSeal(sealedLine, out string newHash, out _, out _);
        return sealedLine.Replace(newHash, stated, StringComparison.Ordinal);
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, long>> Changed(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, long>> balances, string balance, string key, long add)
    {
        var copy = balances.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, long>)p.Value.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal), StringComparer.Ordinal);
        var values = copy[balance].ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal);
        values[key] = values.GetValueOrDefault(key) + add;
        copy[balance] = values;
        return copy;
    }
}

using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

internal static class ToppleSpecs
{
    internal static void CheckWalletDelta(IReadOnlyList<RewardAmount> before, IReadOnlyList<RewardAmount> after, IReadOnlyList<RewardAmount> granted, string what)
    {
        foreach (string type in before.Select(b => b.RewardType).Union(after.Select(a => a.RewardType)).Union(granted.Select(g => g.RewardType)))
        {
            long delta = WalletMath.AmountOf(after, type) - WalletMath.AmountOf(before, type);
            Check.Equal(WalletMath.AmountOf(granted, type), delta, $"{what}: {type} delta equals the ledger");
        }
    }

    [Spec("TOP-01", "An empty sequence cannot be toppled")]
    public static async Task EmptySequenceRejected()
    {
        using var world = TestWorld.Create();
        byte[] bytes = world.StateBytes();
        Check.Fails(await world.ToppleAsync(), GameErrorCode.SequenceEmpty, "empty topple");
        Check.True(bytes.AsSpan().SequenceEqual(world.StateBytes()), "unchanged");
    }

    [Spec("TOP-02", "Rewards are granted exactly once across retries and double submits")]
    public static async Task GrantedOnce()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(6);
        var before = world.State();
        var response = Check.Ok(await world.ToppleAsync("topple-once"), "topple");
        var after = world.State();
        CheckWalletDelta(before.Wallet, after.Wallet, response.LedgerSummary.Totals, "first topple");

        var retry = Check.Ok(await world.ToppleAsync("topple-once", expectedRevision: before.Revision, sequenceId: before.ActiveSequence.SequenceId), "retry");
        Check.Equal(SpecJson.Serialize(response), SpecJson.Serialize(retry), "the retry returns the stored run");
        Check.True(after.Wallet.SequenceEqual(world.State().Wallet), "the retry grants nothing");
        Check.Fails(await world.ToppleAsync(expectedRevision: before.Revision, sequenceId: before.ActiveSequence.SequenceId), GameErrorCode.RevisionConflict, "a new key with the stale revision");
        Check.Equal(1, world.State().ToppleHistory.Count, "one committed run");

        await world.PlaceManyAsync(5);
        var state = world.State();
        var command = new ToppleCommand("double-submit", state.Revision, state.ActiveSequence.SequenceId, AnimationModes.Normal);
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => world.Host.ToppleSequence.ExecuteAsync(world.PlayerId, command, CancellationToken.None)));
        var bodies = results.Select((r, i) => SpecJson.Serialize(Check.Ok(r, $"double submit #{i + 1}"))).Distinct().ToList();
        Check.Equal(1, bodies.Count, "every submit sees the same run");
        Check.Equal(2, world.State().ToppleHistory.Count, "the double submit committed once");
        CheckWalletDelta(state.Wallet, world.State().Wallet, results[0].Value!.LedgerSummary.Totals, "double submit");
    }

    [Spec("TOP-03", "The sequence resets only together with the ledger commit")]
    public static async Task ResetOnlyWithCommit()
    {
        foreach (var phase in Enum.GetValues<AtomicWritePhase>())
        {
            using var world = TestWorld.Create();
            await world.PlaceManyAsync(5);
            var before = world.State();
            world.CrashOnce("state.json", phase);
            await Check.ThrowsAsync<SimulatedCrashException>(() => world.ToppleAsync("crash-key"), $"crash at {phase}");
            world.Restart();
            var after = world.State();
            bool committed = after.ToppleHistory.Count == 1;
            Check.Equal(phase == AtomicWritePhase.Replaced, committed, $"{phase}: committed");
            if (committed)
            {
                Check.Equal(0, after.ActiveSequence.Stones.Count, $"{phase}: reset together with the commit");
                CheckWalletDelta(before.Wallet, after.Wallet, after.ToppleHistory[0].Totals, phase.ToString());
            }
            else
            {
                Check.Equal(before.ActiveSequence.SequenceId, after.ActiveSequence.SequenceId, $"{phase}: sequence kept");
                Check.Equal(5, after.ActiveSequence.Stones.Count, $"{phase}: stones kept");
                Check.True(before.Wallet.SequenceEqual(after.Wallet), $"{phase}: no partial balance");
            }

            Check.Empty(StateInvariants.Check(after), $"{phase}: invariants");
            var retry = Check.Ok(await world.ToppleAsync("crash-key", expectedRevision: before.Revision, sequenceId: before.ActiveSequence.SequenceId), $"{phase}: retry");
            var final = world.State();
            Check.Equal(1, final.ToppleHistory.Count, $"{phase}: one run after the retry");
            CheckWalletDelta(before.Wallet, final.Wallet, retry.LedgerSummary.Totals, $"{phase}: retry");
        }
    }

    [Spec("TOP-04", "The saved replay equals the original result and uses no randomness")]
    public static async Task ReplayIdentical()
    {
        using var world = TestWorld.Create(c => ConfigEdit.Stone(c, "Mystery")["weight"] = 60);
        await world.PlaceManyAsync(12);
        var response = Check.Ok(await world.ToppleAsync(), "topple");
        string original = SpecJson.Serialize(response);
        var counting = new CountingRandomFactory(new HmacRandomStreamFactory(world.Key));
        var replay = new GetToppleReplay(world.Host.Context with { Random = counting });
        Check.Equal(original, SpecJson.Serialize(Check.Ok(await replay.ExecuteAsync(world.PlayerId, response.RunId, CancellationToken.None), "replay")), "replay JSON");
        Check.Equal(0, counting.StreamsCreated, "a replay creates no random stream");
        world.Restart();
        var afterRestart = Check.Ok(await world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, response.RunId, CancellationToken.None), "replay after restart");
        Check.Equal(original, SpecJson.Serialize(afterRestart), "replay JSON after restart");
    }

    [Spec("TOP-05", "Normal, Fast and Skip produce the same outcome hash")]
    public static async Task ModesSameOutcome()
    {
        var hashes = new List<string>();
        var outcomes = new List<string>();
        foreach (string mode in AnimationModes.All)
        {
            using var world = TestWorld.Create(c => ConfigEdit.Stone(c, "Mystery")["weight"] = 40);
            await world.PlaceManyAsync(15);
            var response = Check.Ok(await world.ToppleAsync("mode-key", mode), mode);
            Check.Equal(mode, response.AnimationMode, "the mode is stored as presentation metadata only");
            hashes.Add(response.OutcomeHash);
            outcomes.Add(SpecJson.Serialize(new { response.Ledger, response.MysteryReveals, response.Timeline, response.Wallet }));
        }

        Check.Equal(1, hashes.Distinct().Count(), "outcome hashes " + string.Join(", ", hashes));
        Check.Equal(1, outcomes.Distinct().Count(), "ledger, reveals, timeline and wallet are identical");
    }

    [Spec("TOP-06", "A run keeps the config version its sequence started with")]
    public static async Task ConfigVersionSaved()
    {
        using var world = TestWorld.Create(c => ConfigEdit.Stone(c, "Mystery")["weight"] = 200);
        await world.PlaceManyAsync(8);
        Check.Equal("v1", world.State().ActiveSequence.ConfigVersion, "the sequence started on v1");

        var v2 = SpecJson.LoadRepoConfig();
        v2["configVersion"] = "v2";
        ConfigEdit.Stone(v2, "Mystery")["weight"] = 200;
        foreach (var outcome in v2["mysteryPools"]![0]!["outcomes"]!.AsArray())
        {
            outcome!["minimumValue"] = 5000;
            outcome["maximumValue"] = 5000;
        }

        world.WriteConfig(v2);
        world.Restart();
        Check.Equal("v2", world.Host.Configs.Active.ConfigVersion, "v2 is active for new sequences");

        var response = Check.Ok(await world.ToppleAsync(), "topple");
        Check.Equal("v1", response.ConfigVersion, "run config version");
        Check.True(response.MysteryReveals.Count > 0, "Mystery stones were resolved");
        Check.True(response.MysteryReveals.All(m => m.Amount <= 40), "resolved with the v1 pool, not v2");
        world.Restart();
        var replay = Check.Ok(await world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, response.RunId, CancellationToken.None), "replay");
        Check.Equal("v1", replay.ConfigVersion, "config version after restart");
        Check.Ok(await world.PlaceAsync(), "first stone of the next sequence");
        Check.Equal("v2", world.State().ActiveSequence.ConfigVersion, "the next sequence uses v2");
    }

    [Spec("TOP-07", "A failure mid-write never leaves a partial balance")]
    public static async Task NoPartialBalance()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(7);
        var before = world.State();
        world.CrashOnce("state.json", AtomicWritePhase.TempPartiallyWritten);
        await Check.ThrowsAsync<SimulatedCrashException>(() => world.ToppleAsync("torn-write"), "torn write");
        Check.True(File.Exists(world.StatePath + AtomicFileWriter.TempSuffix), "a partial temporary file was left behind");
        world.Restart();
        Check.True(File.Exists(world.StatePath + AtomicFileWriter.TempSuffix), "reading leaves the temporary file alone: it may belong to a save in progress");
        var after = world.State();
        Check.True(before.Wallet.SequenceEqual(after.Wallet), "balances unchanged");
        Check.Equal(before.ActiveSequence.Stones.Count, after.ActiveSequence.Stones.Count, "sequence intact");
        Check.Equal(0, after.ToppleHistory.Count, "nothing committed");
        var response = Check.Ok(await world.ToppleAsync(), "topple after recovery");
        CheckWalletDelta(before.Wallet, world.State().Wallet, response.LedgerSummary.Totals, "granted once after recovery");
        Check.False(File.Exists(world.StatePath + AtomicFileWriter.TempSuffix), "the next save overwrites the partial file");
    }

    [Spec("TOP-08", "TOPPLE is free: the turn wallet is untouched")]
    public static async Task ToppleIsFree()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(4);
        world.Clock.Advance(TimeSpan.FromSeconds(500));
        var before = world.State().TurnWallet;
        var viewBefore = (await world.BootstrapAsync()).TurnWallet;
        Check.Ok(await world.ToppleAsync(), "topple");
        Check.Equal(before, world.State().TurnWallet, "stored turn wallet");
        Check.Equal(viewBefore, (await world.BootstrapAsync()).TurnWallet, "regenerated view");
    }

    [Spec("TOP-09", "A consumed sequence cannot be toppled again")]
    public static async Task ConsumedSequenceRejected()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(5);
        string consumed = world.State().ActiveSequence.SequenceId;
        Check.Ok(await world.ToppleAsync(), "topple");
        var state = world.State();
        Check.NotEqual(consumed, state.ActiveSequence.SequenceId, "a new sequence is active");
        Check.Fails(await world.ToppleAsync(expectedRevision: state.Revision, sequenceId: consumed), GameErrorCode.SequenceConflict, "topple the consumed sequence");
        Check.Ok(await world.PlaceAsync(), "place on the new sequence");
        Check.Fails(await world.ToppleAsync(sequenceId: consumed), GameErrorCode.SequenceConflict, "topple the consumed sequence again");
        Check.Equal(1, world.State().ToppleHistory.Count, "still one run");
    }

    [Spec("TOP-10", "Safety caps stop new events gracefully and keep every computed reward")]
    public static void SafetyCapsAreGraceful()
    {
        // Caps this small are rejected by the validator; the resolver must still behave if they occur.
        var config = ConfigCases.Shipped with { Caps = new SafetyCaps(20, 3, 2) };
        var snapshot = SpecData.Snapshot(config, SpecData.Mixed(6));
        var outcome = ToppleResolver.Resolve(snapshot, config, "run_cap", new HmacRandomStreamFactory(TestWorld.DefaultKey));
        Check.True(outcome.SafetyLimitReached, "the safety limit is flagged");
        Check.True(outcome.RewardLedger.Count <= 2, "reward events capped");
        Check.True(outcome.AbilityEvents.Count <= 3, "ability executions capped");
        var totals = WalletMath.Sum(outcome.RewardLedger.Select(e => new RewardAmount(e.RewardType, e.Amount)));
        Check.True(totals.SequenceEqual(outcome.Totals), "totals equal the kept ledger");
        Check.Equal(TimelineEventKinds.Summary, outcome.AnimationTimeline.Events[^1].Kind, "the run still reaches its summary");
    }
}

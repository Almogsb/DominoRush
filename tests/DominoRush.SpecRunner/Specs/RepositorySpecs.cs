using System.Text.Json.Nodes;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

internal static class RepositorySpecs
{
    [Spec("REPO-01", "A crash at any atomic-write phase leaves the old or the new file, never a partial one")]
    public static async Task AtomicWritePhases()
    {
        foreach (var phase in Enum.GetValues<AtomicWritePhase>())
        {
            string directory = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string target = Path.Combine(directory, "target.json");
                new AtomicFileWriter().WriteAllBytes(target, "\"old-content\""u8, keepBackup: true);
                var writer = new AtomicFileWriter((_, current) =>
                {
                    if (current == phase)
                    {
                        throw new SimulatedCrashException(phase.ToString());
                    }
                });
                Check.Throws<SimulatedCrashException>(() => writer.WriteAllBytes(target, "\"new-content\""u8, keepBackup: true), phase.ToString());
                string expected = phase == AtomicWritePhase.Replaced ? "\"new-content\"" : "\"old-content\"";
                Check.Equal(expected, File.ReadAllText(target), $"{phase}: target content");
                if (phase >= AtomicWritePhase.BackupWritten)
                {
                    Check.Equal("\"old-content\"", File.ReadAllText(target + AtomicFileWriter.BackupSuffix), $"{phase}: backup content");
                }
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        foreach (var phase in Enum.GetValues<AtomicWritePhase>())
        {
            using var world = TestWorld.Create();
            world.CrashOnce("state.json", phase);
            await Check.ThrowsAsync<SimulatedCrashException>(() => world.PlaceAsync("crash-place"), $"PLACE crash at {phase}");
            world.Restart();
            var state = world.State();
            bool committed = state.ActiveSequence.Stones.Count == 1;
            Check.Equal(phase == AtomicWritePhase.Replaced, committed, $"{phase}: PLACE committed");
            Check.Equal(committed ? 29 : 30, state.TurnWallet.Current, $"{phase}: turns match the stones");
            Check.Empty(StateInvariants.Check(state), $"{phase}: invariants");
        }
    }

    [Spec("REPO-02", "A leftover temporary file is ignored and overwritten by the next save, and a reader never deletes the temporary file of a save in progress")]
    public static async Task LeftoverTempIgnored()
    {
        using var world = TestWorld.Create();
        Check.Ok(await world.PlaceAsync(), "place");
        File.WriteAllText(world.StatePath + AtomicFileWriter.TempSuffix, "{ \"schemaVersion\": 1, \"state\": { truncated");
        world.Restart();
        Check.Equal(1, world.State().ActiveSequence.Stones.Count, "the committed state is used");

        // Another player's screen (rivals, leaderboard) reads this player without the lock while the save is about to rename.
        var reader = new FileGameRepository(world.DataDirectory, new AtomicFileWriter());
        int reads = 0;
        world.FaultHook = (path, phase) =>
        {
            if (phase is AtomicWritePhase.TempWritten or AtomicWritePhase.BackupWritten && path == world.StatePath)
            {
                reads++;
                reader.LoadAsync(world.PlayerId, CancellationToken.None).GetAwaiter().GetResult();
            }
        };
        Check.Ok(await world.PlaceAsync(), "a save survives an unlocked read just before its rename");
        world.FaultHook = null;
        Check.Equal(2, reads, "the reads happened inside the save");
        Check.Equal(2, world.State().ActiveSequence.Stones.Count, "the save is committed");
        Check.False(File.Exists(world.StatePath + AtomicFileWriter.TempSuffix), "the save replaced the leftover");
    }

    [Spec("REPO-03", "A corrupt state file is restored from the single backup")]
    public static async Task CorruptMainUsesBackup()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(2);
        File.WriteAllText(world.StatePath, "{ this is not json");
        world.Restart();
        var state = world.State();
        Check.Equal(2L, state.Revision, "the backup revision is restored");
        Check.Equal(1, state.ActiveSequence.Stones.Count, "backup content");
        Check.True(File.Exists(world.StatePath + ".corrupt"), "the corrupt file is kept for inspection");
        Check.True(world.Diagnostics.Any(d => d.Contains("restoring the last backup", StringComparison.Ordinal)), "a diagnostic is emitted");
        Check.Empty(StateInvariants.Check(state), "invariants");
        Check.Ok(await world.PlaceAsync(), "play continues after recovery");

        File.WriteAllText(world.StatePath, "garbage");
        File.WriteAllText(world.StatePath + AtomicFileWriter.BackupSuffix, "garbage");
        Check.Throws<InvalidDataException>(world.Restart, "both copies unreadable: refuse instead of creating a new player");
    }

    [Spec("REPO-04", "A future schema version is refused and never overwritten")]
    public static void FutureSchemaRefused()
    {
        using var world = TestWorld.Create();
        var node = JsonNode.Parse(File.ReadAllText(world.StatePath))!;
        node["schemaVersion"] = 99;
        File.WriteAllText(world.StatePath, node.ToJsonString());
        byte[] bytes = world.StateBytes();
        var error = Check.Throws<UnsupportedSchemaVersionException>(world.Restart, "future schema");
        Check.Equal(99, error.SchemaVersion, "reported version");
        Check.True(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(world.StatePath)), "file untouched");
        Check.False(File.Exists(world.StatePath + ".corrupt"), "not treated as corruption");
    }

    [Spec("REPO-05", "An orphan run from a failed commit is never served and grants nothing")]
    public static async Task OrphanRunNeverServed()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(5);
        var before = world.State();
        world.CrashOnce("state.json", AtomicWritePhase.BeforeTempWrite);
        await Check.ThrowsAsync<SimulatedCrashException>(() => world.ToppleAsync("orphan-key"), "crash before the commit");
        world.Restart();
        string runs = Path.Combine(Path.GetDirectoryName(world.StatePath)!, "runs");
        string orphan = Path.GetFileNameWithoutExtension(Directory.GetFiles(runs, "*.json").Single());
        Check.Fails(await world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, orphan, CancellationToken.None), GameErrorCode.NotFound, "orphan replay");
        Check.True(before.Wallet.SequenceEqual(world.State().Wallet), "the orphan granted nothing");

        var committed = Check.Ok(await world.ToppleAsync(), "topple after the crash");
        Check.NotEqual(orphan, committed.RunId, "a new run is committed");
        Check.Fails(await world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, orphan, CancellationToken.None), GameErrorCode.NotFound, "the orphan is still not served");
        Check.Ok(await world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, committed.RunId, CancellationToken.None), "the committed run is served");
        ToppleSpecs.CheckWalletDelta(before.Wallet, world.State().Wallet, committed.LedgerSummary.Totals, "granted once");
    }

    [Spec("REPO-06", "Invalid run ids are rejected before any file access")]
    public static async Task PathTraversalRejected()
    {
        using var world = TestWorld.Create();
        foreach (string runId in new[] { "../state", "..\\state", "runs/../../x", "a.b", string.Empty, "run_1:2", new string('a', 81) })
        {
            Check.Fails(await world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, runId, CancellationToken.None), GameErrorCode.ValidationFailed, $"run id '{runId}'");
            Check.True(await world.Host.Repository.LoadRunAsync(world.PlayerId, runId, CancellationToken.None) is null, $"repository returns nothing for '{runId}'");
        }

        Check.Throws<ArgumentException>(() => world.Host.FileRepository!.RunPath(world.PlayerId, "../escape"), "the path guard rejects traversal");
    }

    [Spec("REPO-07", "A saved run whose contents were altered is never served")]
    public static async Task TamperedRunRefused()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(5);
        var before = world.State();
        var response = Check.Ok(await world.ToppleAsync("tamper-key"), "topple");
        string runFile = world.Host.FileRepository!.RunPath(world.PlayerId, response.RunId);
        var node = JsonNode.Parse(File.ReadAllText(runFile))!;
        node["rewardLedger"]![0]!["amount"] = 999_999;
        File.WriteAllText(runFile, node.ToJsonString());

        await Check.ThrowsAsync<InvalidOperationException>(
            () => world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, response.RunId, CancellationToken.None),
            "replay of an altered run");
        await Check.ThrowsAsync<InvalidOperationException>(
            () => world.ToppleAsync("tamper-key", expectedRevision: before.Revision, sequenceId: before.ActiveSequence.SequenceId),
            "idempotent retry that would return an altered run");
    }

    [Spec("REPO-08", "A state file that parses but violates invariants is treated as corrupt")]
    public static async Task InvariantViolationUsesBackup()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(2);
        var node = JsonNode.Parse(File.ReadAllText(world.StatePath))!;
        node["state"]!["wallet"]![0]!["amount"] = -50;
        File.WriteAllText(world.StatePath, node.ToJsonString());
        world.Restart();
        var state = world.State();
        Check.Equal(2L, state.Revision, "the backup revision is restored");
        Check.True(state.Wallet.All(b => b.Amount >= 0), "no negative balance is loaded");
        Check.True(world.Diagnostics.Any(d => d.Contains("restoring the last backup", StringComparison.Ordinal)), "a diagnostic is emitted");
    }
}

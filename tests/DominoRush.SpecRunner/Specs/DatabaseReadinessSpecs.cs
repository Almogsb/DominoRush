using System.Collections.Concurrent;
using System.Globalization;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>
/// Phase 6 database readiness (ADR-0011): the persistence contract every adapter honours, and two server instances
/// sharing one store through it.
/// </summary>
internal static class DatabaseReadinessSpecs
{
    private static readonly TimeSpan RaceTimeout = TimeSpan.FromSeconds(10);

    [Spec("REPO-09", "Every repository honours the contract a database adapter must keep: create-only, compare-and-swap on the loaded revision, insert-only runs, the local player pointer")]
    public static async Task RepositoryContract()
    {
        var config = ConfigCases.Shipped;
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        try
        {
            var file = new FileGameRepository(root, new AtomicFileWriter());
            await ConformsAsync("file", file, config);
            await ConformsAsync("reference", new ReferenceRepository(new ReferenceStore(), "a"), config);

            // A damaged main file: the file store compares with its backup, which is exactly what a load would recover.
            var ct = CancellationToken.None;
            var current = (await file.LoadAsync(SpecData.PlayerId, ct))!;
            File.WriteAllText(file.StatePath(SpecData.PlayerId), "{ damaged");
            var next = current with { State = current.State with { Revision = current.State.Revision + 1 } };
            var conflict = await Check.ThrowsAsync<PlayerConflictException>(() => file.SaveAsync(next, current.State.Revision, ct), "file: the damaged main file's revision is not the stored one");
            Check.Equal(current.State.Revision - 1, conflict.StoredRevision, "file: the backup holds the previous commit");
            Check.Equal(current.State.Revision - 1, (await file.LoadAsync(SpecData.PlayerId, ct))!.State.Revision, "file: a load recovers that backup");
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // Best effort.
            }
        }
    }

    [Spec("DBR-01", "Two server instances sharing one store: a lost compare-and-swap is retried from a fresh load, so a double submit gets one answer, a stale intent gets 409 and nothing is granted twice")]
    public static async Task TwoInstances()
    {
        using var world = TestWorld.Create();
        var store = new ReferenceStore();
        var snapshots = new ReferenceSnapshotStore(world.Host.Context.Configs);
        var a = Instance(world, store, snapshots, "a");
        var b = Instance(world, store, snapshots, "b");
        var ct = CancellationToken.None;
        string playerId = await new EnsureLocalPlayer(a).ExecuteAsync(ct);
        Check.Equal(playerId, await new EnsureLocalPlayer(b).ExecuteAsync(ct), "both instances serve the one player");
        var start = store.Player(playerId)!.State;

        // 1. Two different intents on one revision: a commits first, b loses the compare-and-swap, reloads and refuses.
        var (placedByA, refusedOnB) = await RaceAsync(
            store,
            () => new PlaceStone(a).ExecuteAsync(playerId, new PlaceCommand("place-on-a", start.Revision), ct),
            () => new PlaceStone(b).ExecuteAsync(playerId, new PlaceCommand("place-on-b", start.Revision), ct));
        Check.Ok(placedByA, "a commits");
        Check.Fails(refusedOnB, GameErrorCode.RevisionConflict, "b reloads after losing the race and refuses its now stale intent");
        Check.Equal(1, store.Conflicts, "one lost compare-and-swap");
        Check.Equal(start.Revision + 1, store.Player(playerId)!.State.Revision, "one commit");

        // 2. One intent delivered to both instances (a double submit behind a load balancer): one commit, one answer.
        long revision = store.Player(playerId)!.State.Revision;
        var (onA, onB) = await RaceAsync(
            store,
            () => new PlaceStone(a).ExecuteAsync(playerId, new PlaceCommand("place-twice", revision), ct),
            () => new PlaceStone(b).ExecuteAsync(playerId, new PlaceCommand("place-twice", revision), ct));
        Check.Equal(SpecJson.Serialize(Check.Ok(onA, "a")), SpecJson.Serialize(Check.Ok(onB, "b")), "both instances answer with the one committed PLACE");
        Check.Equal(2, store.Conflicts, "b lost the race and found the stored answer on its retry");
        var placed = store.Player(playerId)!.State;
        Check.Equal("2 2", $"{placed.ActiveSequence.Stones.Count} {start.TurnWallet.Current - placed.TurnWallet.Current}", "two stones placed, two turns spent");

        // 3. One TOPPLE on both instances: one ledger, one answer; the losing attempt's run is an orphan nobody serves.
        var (toppledOnA, toppledOnB) = await RaceAsync(
            store,
            () => new ToppleSequence(a).ExecuteAsync(playerId, new ToppleCommand("topple-twice", placed.Revision, placed.ActiveSequence.SequenceId, AnimationModes.Skip), ct),
            () => new ToppleSequence(b).ExecuteAsync(playerId, new ToppleCommand("topple-twice", placed.Revision, placed.ActiveSequence.SequenceId, AnimationModes.Skip), ct));
        var committed = Check.Ok(toppledOnA, "a topples");
        Check.Equal(SpecJson.Serialize(committed), SpecJson.Serialize(Check.Ok(toppledOnB, "b")), "both instances answer with the committed run");
        var toppled = store.Player(playerId)!.State;
        Check.Equal(committed.RunId, toppled.ToppleHistory.Single().RunId, "one TOPPLE committed");
        Check.Equal(Amounts(WalletMath.Sum(placed.Wallet.Concat(committed.LedgerSummary.Totals))), Amounts(toppled.Wallet), "the wallet gained the committed ledger once");
        string orphan = store.RunIds(playerId).Single(id => id != committed.RunId);
        Check.Fails(await new GetToppleReplay(b).ExecuteAsync(playerId, orphan, ct), GameErrorCode.NotFound, "the orphan run of the losing attempt is never served");
        Check.Ok(await new GetToppleReplay(b).ExecuteAsync(playerId, committed.RunId, ct), "the committed run replays on the other instance");

        // 4. No forcing: workers on both instances keep placing at the revision they last read; most of them lose races.
        var outcomes = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        int conflictsBefore = store.Conflicts;
        var before = store.Player(playerId)!.State;
        await Task.WhenAll(Enumerable.Range(0, 12).Select(worker => Task.Run(async () =>
        {
            var context = worker % 2 == 0 ? a : b;
            for (int i = 0; i < 8; i++)
            {
                long seen = store.Player(playerId)!.State.Revision;
                var result = await new PlaceStone(context).ExecuteAsync(playerId, new PlaceCommand(string.Create(CultureInfo.InvariantCulture, $"load-{worker}-{i}"), seen), ct);
                outcomes.AddOrUpdate(result.IsSuccess ? "ok" : result.Error.Code.ToString(), 1, (_, n) => n + 1);
            }
        })));
        int ok = outcomes.GetValueOrDefault("ok");
        Check.Empty(outcomes.Keys.Where(k => k is not ("ok" or nameof(GameErrorCode.RevisionConflict) or nameof(GameErrorCode.NoTurnsAvailable))), "only commits, stale revisions and an empty turn wallet");
        var final = store.Player(playerId)!.State;
        Check.Equal(before.Revision + ok, final.Revision, "every successful PLACE is exactly one commit");
        Check.Equal(before.ActiveSequence.Stones.Count + ok, final.ActiveSequence.Stones.Count, "and exactly one stone");
        Check.Equal(before.TurnWallet.Current - ok, final.TurnWallet.Current, "and exactly one turn");
        Check.Empty(StateInvariants.Check(final), "state invariants");
        Measurements.Record("DBR-01", string.Create(
            CultureInfo.InvariantCulture,
            $"forced races: 3 lost compare-and-swaps, each retried correctly; free contention: 12 workers x 8 PLACEs on 2 instances -> {string.Join(", ", outcomes.OrderBy(o => o.Key, StringComparer.Ordinal).Select(o => $"{o.Key} {o.Value}"))}, {store.Conflicts - conflictsBefore} lost compare-and-swaps retried"));
    }

    private static async Task ConformsAsync(string name, IGameRepository repository, GameConfig config)
    {
        var ct = CancellationToken.None;
        string playerId = SpecData.PlayerId;
        Check.True(await repository.LoadAsync(playerId, ct) is null, $"{name}: a missing player loads as null");
        Check.True(await repository.GetLocalPlayerIdAsync(ct) is null, $"{name}: no local player yet");

        var state = PlayerFactory.Create(playerId, "seq_conformance", config, TestWorld.Epoch);
        var created = new PlayerDocument(PlayerDocument.CurrentSchemaVersion, state, []);
        await repository.SaveAsync(created, expectedRevision: null, ct);
        Check.Equal(state.Revision, (await repository.LoadAsync(playerId, ct))!.State.Revision, $"{name}: created");
        var duplicate = await Check.ThrowsAsync<PlayerConflictException>(() => repository.SaveAsync(created, expectedRevision: null, ct), $"{name}: creation is create-only");
        Check.Equal(state.Revision, duplicate.StoredRevision, $"{name}: the conflict reports the stored revision");

        var next = created with { State = state with { Revision = state.Revision + 1 } };
        await repository.SaveAsync(next, state.Revision, ct);
        Check.Equal(state.Revision + 1, (await repository.LoadAsync(playerId, ct))!.State.Revision, $"{name}: replaced at the loaded revision");
        var stale = next with { State = state with { Revision = state.Revision + 5 } };
        await Check.ThrowsAsync<PlayerConflictException>(() => repository.SaveAsync(stale, state.Revision, ct), $"{name}: a stale revision is refused");
        Check.Equal(state.Revision + 1, (await repository.LoadAsync(playerId, ct))!.State.Revision, $"{name}: a refused save changes nothing");

        var snapshot = SpecData.Snapshot(config, ["Gold", "Gem", "Gold"], "seq_conformance");
        var outcome = ToppleResolver.Resolve(snapshot, config, "run_conformance", new HmacRandomStreamFactory(TestWorld.DefaultKey));
        var run = ToppleCommit.Apply(state with { ActiveSequence = snapshot.Sequence }, outcome, "seq_conformance_next", TestWorld.Epoch, AnimationModes.Normal).Run;
        await repository.SaveRunAsync(run, ct);
        Check.Equal(SpecJson.Serialize(run), SpecJson.Serialize(await repository.LoadRunAsync(playerId, run.RunId, ct)), $"{name}: a run reads back unchanged");
        await Check.ThrowsAsync<IOException>(() => repository.SaveRunAsync(run with { RequestedAnimationMode = AnimationModes.Skip }, ct), $"{name}: runs are insert-only");
        Check.Equal(SpecJson.Serialize(run), SpecJson.Serialize(await repository.LoadRunAsync(playerId, run.RunId, ct)), $"{name}: the first run is kept");
        Check.True(await repository.LoadRunAsync("player_other", run.RunId, ct) is null, $"{name}: runs belong to their player");

        await repository.SetLocalPlayerIdAsync(playerId, ct);
        Check.Equal(playerId, await repository.GetLocalPlayerIdAsync(ct), $"{name}: the local player pointer");
    }

    [Spec("REPO-10", "SQLite repository honours the same contract: create-only, compare-and-swap, insert-only runs and the local pointer")]
    public static async Task SqliteContract()
    {
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var sqlite = new SqliteGameRepository(Path.Combine(root, "store.db"));
            await ConformsAsync("sqlite", sqlite, ConfigCases.Shipped);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Spec("DBR-02", "Two server instances sharing one SQLite database: one commit per revision, one stone and one turn per success, never a lost update")]
    public static async Task SqliteTwoInstances()
    {
        using var world = TestWorld.Create();
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            string database = Path.Combine(root, "store.db");
            var a = new SqliteGameRepository(database);
            var b = new SqliteGameRepository(database);
            var snapshotsA = new ReferenceSnapshotStore(world.Host.Context.Configs);
            var snapshotsB = new ReferenceSnapshotStore(world.Host.Context.Configs);
            var contextA = new GameContext(a, world.Host.Context.Configs, world.Clock, new HmacRandomStreamFactory(world.Key), world.Ids, new GameOptions(), snapshotsA);
            var contextB = new GameContext(b, world.Host.Context.Configs, world.Clock, new HmacRandomStreamFactory(world.Key), world.Ids, new GameOptions(), snapshotsB);
            var ct = CancellationToken.None;
            string playerId = await new EnsureLocalPlayer(contextA).ExecuteAsync(ct);
            Check.Equal(playerId, await new EnsureLocalPlayer(contextB).ExecuteAsync(ct), "both instances serve the one player");

            var start = (await a.LoadAsync(playerId, ct))!.State;
            var outcomes = new List<GameResult<PlaceResponse>>();
            for (int i = 0; i < 20; i++)
            {
                long revision = (await a.LoadAsync(playerId, ct))!.State.Revision;
                outcomes.AddRange(await Task.WhenAll(
                    new PlaceStone(contextA).ExecuteAsync(playerId, new PlaceCommand($"sqlite-a-{i}", revision), ct),
                    new PlaceStone(contextB).ExecuteAsync(playerId, new PlaceCommand($"sqlite-b-{i}", revision), ct)));
            }

            Check.Equal(20, outcomes.Count(r => r.IsSuccess), "one commit per race");
            Check.Equal(20, outcomes.Count(r => !r.IsSuccess && r.Error.Code == GameErrorCode.RevisionConflict), "the loser reloads and refuses the stale intent");
            var final = (await b.LoadAsync(playerId, ct))!.State;
            Check.Equal(start.Revision + 20, final.Revision, "exactly twenty commits");
            Check.Equal(start.ActiveSequence.Stones.Count + 20, final.ActiveSequence.Stones.Count, "exactly twenty stones");
            Check.Equal(start.TurnWallet.Current - 20, final.TurnWallet.Current, "exactly twenty turns");
            Check.Empty(StateInvariants.Check(final), "state invariants");
            Check.Equal(playerId, await b.GetLocalPlayerIdAsync(ct), "the shared local pointer");
            Check.Equal(1, (await b.ListPlayerIdsAsync(ct)).Count, "one stored player");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Spec("REPO-12", "A host on the SQLite store keeps the same audit ledger: every commit chains, the verifier reports intact and complete, and a restart serves the player from the database")]
    public static async Task SqliteAuditLedger()
    {
        using var world = TestWorld.Create(start: false);
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string database = Path.Combine(root, "pilot.db");
        var ct = CancellationToken.None;
        try
        {
            var host = new LocalGameHost(new LocalGameHostOptions(
                world.DataDirectory,
                world.ConfigDirectory,
                world.Clock,
                world.Ids,
                world.Key,
                Diagnostics: world.Diagnostics.Add,
                Store: PlayerStoreKind.Sqlite,
                DatabasePath: database));
            Check.True(host.FileRepository is null, "the host runs the SQLite store, not the file store");
            string playerId = await host.EnsureLocalPlayer.ExecuteAsync(ct);
            for (int i = 0; i < 3; i++)
            {
                long revision = (await host.Repository.LoadAsync(playerId, ct))!.State.Revision;
                Check.Ok(await host.PlaceStone.ExecuteAsync(playerId, new PlaceCommand($"sqlite-audit-{i}", revision), ct), $"place #{i + 1}");
            }

            var state = (await host.Repository.LoadAsync(playerId, ct))!.State;
            Check.Ok(await host.ToppleSequence.ExecuteAsync(playerId, new ToppleCommand("sqlite-audit-topple", state.Revision, state.ActiveSequence.SequenceId, AnimationModes.Skip), ct), "topple");
            var report = await host.AuditVerifier.VerifyAsync(playerId, ct);
            Check.True(report.IsIntact, "every record is unchanged, chained and consistent with its run and the state");
            Check.True(report.IsComplete, "every committed revision has its record");
            Check.True(File.Exists(host.Audit.PathFor(playerId)), "the ledger is a file beside the database, through the storage layout");
            long committedRevision = (await host.Repository.LoadAsync(playerId, ct))!.State.Revision;

            var restarted = new LocalGameHost(new LocalGameHostOptions(
                world.DataDirectory,
                world.ConfigDirectory,
                world.Clock,
                world.Ids,
                world.Key,
                Diagnostics: world.Diagnostics.Add,
                Store: PlayerStoreKind.Sqlite,
                DatabasePath: database));
            Check.Equal(playerId, await restarted.EnsureLocalPlayer.ExecuteAsync(ct), "the local pointer survives in the database");
            Check.Equal(committedRevision, (await restarted.Repository.LoadAsync(playerId, ct))!.State.Revision, "a restart serves the committed revision from SQLite");
            Check.Equal(1, (await restarted.Repository.ListPlayerIdsAsync(ct)).Count, "one stored player");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    private static GameContext Instance(TestWorld world, ReferenceStore store, IConfigSnapshotStore snapshots, string name) =>
        new(new ReferenceRepository(store, name), world.Host.Context.Configs, world.Clock, new HmacRandomStreamFactory(world.Key), world.Ids, new GameOptions(), snapshots);

    /// <summary>
    /// Runs <paramref name="onA"/> on instance a and <paramref name="onB"/> on instance b so that both load the same
    /// revision and a commits before b saves: b's first save always loses the compare-and-swap.
    /// </summary>
    private static async Task<(TA, TB)> RaceAsync<TA, TB>(ReferenceStore store, Func<Task<TA>> onA, Func<Task<TB>> onB)
    {
        var bLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var aSaved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.Hook = async (instance, step) =>
        {
            switch ((instance, step))
            {
                case ("b", "loaded"):
                    bLoaded.TrySetResult();
                    break;
                case ("a", "saving"):
                    await bLoaded.Task.WaitAsync(RaceTimeout);
                    break;
                case ("a", "saved"):
                    aSaved.TrySetResult();
                    break;
                case ("b", "saving"):
                    await aSaved.Task.WaitAsync(RaceTimeout);
                    break;
            }
        };

        try
        {
            var first = Task.Run(onA);
            var second = Task.Run(onB);
            await Task.WhenAll(first, second).WaitAsync(RaceTimeout * 2);
            return (first.Result, second.Result);
        }
        finally
        {
            store.Hook = null;
        }
    }

    [Spec("MIG-01", "A file data directory migrates into SQLite byte-for-byte: players, runs, build state, the pointer and the audit ledger; the command also moves identities and build ledgers, can run again, and refuses instead of reporting clean")]
    public static async Task FileToSqliteMigration()
    {
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var ct = CancellationToken.None;
            var source = new FileGameRepository(Path.Combine(root, "data"), new AtomicFileWriter());
            var target = new SqliteGameRepository(Path.Combine(root, "store.db"));
            var config = ConfigCases.Shipped;
            var state = PlayerFactory.Create(SpecData.PlayerId, "seq_migrate", config, TestWorld.Epoch);
            var document = new PlayerDocument(PlayerDocument.CurrentSchemaVersion, state, []);
            await source.SaveAsync(document, null, ct);
            var snapshot = SpecData.Snapshot(config, ["Gold", "Gem", "Gold"], "seq_migrate");
            var outcome = ToppleResolver.Resolve(snapshot, config, "run_migrate", new HmacRandomStreamFactory(TestWorld.DefaultKey));
            var run = ToppleCommit.Apply(state with { ActiveSequence = snapshot.Sequence }, outcome, "seq_migrate_next", TestWorld.Epoch, AnimationModes.Normal).Run;
            await source.SaveRunAsync(run, ct);
            await source.SetLocalPlayerIdAsync(SpecData.PlayerId, ct);
            var sourceAudit = new AuditLog(source, new SystemClock());
            sourceAudit.Append(null, document);

            var sourceBuild = new FileBuildStore(Path.Combine(root, "data"), new AtomicFileWriter());
            var targetBuild = new SqliteBuildStore(Path.Combine(root, "store.db"));
            var level = BuildLevelCodec.Parse(File.ReadAllText(Path.Combine(RepoPaths.ConfigDirectory, "build", "levels", "sunny-valley-01.json")));
            var placements = new List<BuildPlacement>
            {
                new(0, BuildStones.Gold), new(1, BuildStones.Gem), new(2, BuildStones.Gold), new(3, BuildStones.Fire), new(4, BuildStones.Wild),
            };
            const string buildSeed = "migration-build-seed";
            const string buildRunId = "build_migrate_1";
            var buildResult = BuildSolver.Resolve(level, placements, buildSeed, buildRunId);
            await sourceBuild.SaveSessionAsync(
                SpecData.PlayerId,
                new BuildSessionDocument(BuildSessionDocument.CurrentSchemaVersion, SpecData.PlayerId, buildRunId, level.LevelId, level.LevelVersion, buildSeed, 5, placements, []),
                ct);
            await sourceBuild.SaveProgressAsync(
                SpecData.PlayerId,
                BuildProgressDocument.Initial(SpecData.PlayerId) with
                {
                    Stars = new Dictionary<string, int>(StringComparer.Ordinal) { [level.LevelId] = buildResult.Stars },
                    Commits = [new BuildCommitRecord("migration-build-commit", "fingerprint", 6, buildRunId)],
                },
                ct);
            await sourceBuild.SaveRunAsync(
                SpecData.PlayerId,
                new BuildRunDocument(BuildRunDocument.CurrentSchemaVersion, SpecData.PlayerId, buildResult),
                ct);

            var report = await new PlayerStoreMigrator(source, target, null, sourceBuild, targetBuild).CopyAsync(ct);
            Check.True(report.Clean && report.Players == 1 && report.Runs == 1, $"migration report: {report}");
            Check.Equal(1, report.BuildSessions, "the build session migrates");
            Check.Equal(1, report.BuildRuns, "the committed build run migrates");
            Check.Equal(3, (await targetBuild.LoadProgressAsync(SpecData.PlayerId, ct)).Stars[level.LevelId], "the build stars migrate");
            Check.Equal(buildResult.Hash, (await targetBuild.LoadRunAsync(SpecData.PlayerId, buildRunId, ct))!.Result.Hash, "the build run migrates byte-for-byte");
            Check.Equal(5L, (await targetBuild.LoadSessionAsync(SpecData.PlayerId, ct))!.Revision, "the build session migrates");
            Check.Equal(1, report.AuditsVerified, "the migrated audit ledger is verified, not just copied");
            var verification = await new AuditVerifier(target, new AuditLog(target, new SystemClock())).VerifyAsync(SpecData.PlayerId, ct);
            Check.True(verification.IsIntact && verification.IsComplete, $"the migrated ledger is intact and complete (issues: {verification.Issues.Count}, gaps: {verification.Gaps.Count})");
            Check.Equal(SpecJson.Serialize(run), SpecJson.Serialize((await target.LoadRunAsync(SpecData.PlayerId, run.RunId, ct))!), "the run migrates byte-for-byte");
            Check.Equal(SpecData.PlayerId, await target.GetLocalPlayerIdAsync(ct), "the pointer migrates");
            Check.True(File.Exists(Path.Combine(Path.GetDirectoryName(target.StatePath(SpecData.PlayerId))!, "audit.jsonl")), "the audit ledger is copied");

            // The command line, into another data directory. The second player has crowns but no star and no commit.
            string from = Path.Combine(root, "data");
            string to = Path.Combine(root, "moved");
            const string crownsOnly = "player_crowns_only";
            var second = new PlayerDocument(PlayerDocument.CurrentSchemaVersion, PlayerFactory.Create(crownsOnly, "seq_crowns", config, TestWorld.Epoch), []);
            await source.SaveAsync(second, null, ct);
            sourceAudit.Append(null, second);
            await sourceBuild.SaveProgressAsync(crownsOnly, BuildProgressDocument.Initial(crownsOnly) with { Crowns = 70, LastDailyDay = "2026-01-01" }, ct);
            await new FileBuildEconomyAudit(from, new SystemClock()).AppendAsync(crownsOnly, "daily", 70, 70, ct);
            await new FileBuildAudit(from, new SystemClock()).AppendAsync(SpecData.PlayerId, buildResult, ct);
            var identity = new PlayerIdentity("dev", "alice");
            await new FilePlayerDirectory(from, new SystemClock()).BindPlayerAsync(identity, crownsOnly, ct);

            string Fingerprint() => string.Join("\n", Directory.GetFiles(from, "*", SearchOption.AllDirectories)
                .Order(StringComparer.Ordinal).Select(f => f + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))));
            string before = Fingerprint();
            string[] command = ["--migrate-from", from, "--store", "sqlite", "--data", to];

            Check.Equal(0, await DominoRush.Server.MigrationCli.RunAsync(command), "the migration is clean");
            Check.Equal(crownsOnly, await new FilePlayerDirectory(to, new SystemClock()).FindPlayerAsync(identity, ct), "the identity still names its player");
            Check.Equal(1, (await new FileBuildEconomyAudit(to, new SystemClock()).ReadAsync(crownsOnly, ct)).Count, "the crown ledger moves");
            Check.Equal(1, (await new FileBuildAudit(to, new SystemClock()).ReadAsync(SpecData.PlayerId, ct)).Count, "the build ledger moves");
            var movedBuild = new SqliteBuildStore(Path.Combine(to, "dominorush.db"));
            Check.Equal(70, (await movedBuild.LoadProgressAsync(crownsOnly, ct)).Crowns, "crowns without stars or commits move");

            Check.Equal(0, await DominoRush.Server.MigrationCli.RunAsync(command), "the same migration can run again");
            await new FilePlayerDirectory(from, new SystemClock()).BindPlayerAsync(new PlayerIdentity("dev", "bob"), SpecData.PlayerId, ct);
            Check.Equal(0, await DominoRush.Server.MigrationCli.RunAsync(command), "a repeated migration picks up what was added");
            Check.Equal(SpecData.PlayerId, await new FilePlayerDirectory(to, new SystemClock()).FindPlayerAsync(new PlayerIdentity("dev", "bob"), ct), "the later identity moves too");
            File.Delete(new FilePlayerDirectory(from, new SystemClock()).PathFor(new PlayerIdentity("dev", "bob")));
            Check.Equal(before, Fingerprint(), "the source is untouched");

            await movedBuild.SaveProgressAsync(crownsOnly, BuildProgressDocument.Initial(crownsOnly) with { Crowns = 5 }, ct);
            Check.Equal(1, await DominoRush.Server.MigrationCli.RunAsync(command), "a target with other build progress is not reported clean");
            Check.Equal(5, (await movedBuild.LoadProgressAsync(crownsOnly, ct)).Crowns, "and is not overwritten");

            string movedLedger = Path.Combine(to, "players", crownsOnly, "build", "economy.jsonl");
            File.AppendAllText(movedLedger, "other\n");
            Check.Equal(1, await DominoRush.Server.MigrationCli.RunAsync(command), "a target file with other content is refused");
            Check.True(File.ReadAllText(movedLedger).EndsWith("other\n", StringComparison.Ordinal), "and is not overwritten");

            using (DataDirectoryLock.Acquire(from))
            {
                Check.Equal(2, await DominoRush.Server.MigrationCli.RunAsync(command), "a source that a server is using is refused");
            }

            string orphan = Path.Combine(root, "orphan");
            Directory.CreateDirectory(Path.Combine(orphan, "players", "player_orphan", "build"));
            Check.Equal(1, await DominoRush.Server.MigrationCli.RunAsync(["--migrate-from", orphan, "--store", "sqlite"]), "build data without a player document is not reported clean");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }


    [Spec("REPO-11", "PostgreSQL repository honours the same contract when DOMINORUSH_POSTGRES names a test database")]
    public static async Task PostgresContract()
    {
        string? connectionString = Environment.GetEnvironmentVariable("DOMINORUSH_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Measurements.Record("REPO-11", "skipped: set DOMINORUSH_POSTGRES to a test database");
            return;
        }

        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            await ResetPostgresAsync(connectionString);
            var postgres = new PostgresGameRepository(connectionString, root);
            await ConformsAsync("postgres", postgres, ConfigCases.Shipped);
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Spec("REPO-14", "PostgreSQL startup applies the embedded migrations once and enables RLS on the implemented tables")]
    public static async Task PostgresMigrationsAndRls()
    {
        string? connectionString = Environment.GetEnvironmentVariable("DOMINORUSH_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Measurements.Record("REPO-14", "skipped: set DOMINORUSH_POSTGRES to a test database");
            return;
        }

        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            await ResetPostgresAsync(connectionString);

            _ = new PostgresGameRepository(connectionString, root);
            await using var connection = new Npgsql.NpgsqlConnection(connectionString);
            await connection.OpenAsync();

            await using (var migrations = connection.CreateCommand())
            {
                migrations.CommandText = "SELECT count(*) FROM schema_migrations WHERE version = 1;";
                Check.Equal(1L, (long)(await migrations.ExecuteScalarAsync())!, "migration 0001 is recorded once");
            }

            await using (var rls = connection.CreateCommand())
            {
                rls.CommandText = "SELECT relname, relrowsecurity FROM pg_class WHERE relname IN ('players', 'topple_runs', 'meta') ORDER BY relname;";
                var state = new Dictionary<string, bool>(StringComparer.Ordinal);
                await using var reader = await rls.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    state[reader.GetString(0)] = reader.GetBoolean(1);
                }
                Check.Equal(3, state.Count, "all implemented tables exist");
                Check.True(state.Values.All(enabled => enabled), "RLS is enabled on players, topple_runs and meta");
            }

            await using (var history = connection.CreateCommand())
            {
                history.CommandText = "SELECT string_agg(version || ' ' || applied_at, ', ' ORDER BY version) FROM schema_migrations;";
                string first = (string)(await history.ExecuteScalarAsync())!;
                _ = new PostgresGameRepository(connectionString, root);
                Check.Equal(first, (string)(await history.ExecuteScalarAsync())!, "a second startup does not re-apply a migration");
            }
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Spec("DBR-03", "Two server instances on one PostgreSQL database: one commit per revision, never a lost update")]
    public static async Task PostgresTwoInstances()
    {
        string? connectionString = Environment.GetEnvironmentVariable("DOMINORUSH_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Measurements.Record("DBR-03", "skipped: set DOMINORUSH_POSTGRES to a test database");
            return;
        }

        using var world = TestWorld.Create();
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            await ResetPostgresAsync(connectionString);
            var a = new PostgresGameRepository(connectionString, Path.Combine(root, "a"));
            var b = new PostgresGameRepository(connectionString, Path.Combine(root, "b"));
            var contextA = new GameContext(a, world.Host.Context.Configs, world.Clock, new HmacRandomStreamFactory(world.Key), world.Ids, new GameOptions(), new ReferenceSnapshotStore(world.Host.Context.Configs));
            var contextB = new GameContext(b, world.Host.Context.Configs, world.Clock, new HmacRandomStreamFactory(world.Key), world.Ids, new GameOptions(), new ReferenceSnapshotStore(world.Host.Context.Configs));
            var ct = CancellationToken.None;
            string playerId = await new EnsureLocalPlayer(contextA).ExecuteAsync(ct);
            Check.Equal(playerId, await new EnsureLocalPlayer(contextB).ExecuteAsync(ct), "both instances serve the one player");
            var start = (await a.LoadAsync(playerId, ct))!.State;
            var outcomes = new List<GameResult<PlaceResponse>>();
            for (int i = 0; i < 20; i++)
            {
                long revision = (await a.LoadAsync(playerId, ct))!.State.Revision;
                outcomes.AddRange(await Task.WhenAll(
                    new PlaceStone(contextA).ExecuteAsync(playerId, new PlaceCommand($"pg-a-{i:D3}", revision), ct),
                    new PlaceStone(contextB).ExecuteAsync(playerId, new PlaceCommand($"pg-b-{i:D3}", revision), ct)));
            }

            Check.Equal(20, outcomes.Count(r => r.IsSuccess), "one commit per race");
            Check.Equal(20, outcomes.Count(r => !r.IsSuccess && r.Error.Code == GameErrorCode.RevisionConflict), "the loser refuses the stale intent");
            var final = (await b.LoadAsync(playerId, ct))!.State;
            Check.Equal(start.Revision + 20, final.Revision, "exactly twenty commits");
            Check.Equal(start.ActiveSequence.Stones.Count + 20, final.ActiveSequence.Stones.Count, "exactly twenty stones");
            Check.Equal(start.TurnWallet.Current - 20, final.TurnWallet.Current, "exactly twenty turns");
            Check.Empty(StateInvariants.Check(final), "state invariants");
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Spec("REPO-13", "A store created by the first adapter is upgraded in place: schema_version and updated_at are added, runs becomes topple_runs and its outcome hash is backfilled")]
    public static async Task PostgresLegacyUpgrade()
    {
        string? connectionString = Environment.GetEnvironmentVariable("DOMINORUSH_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Measurements.Record("REPO-13", "skipped: set DOMINORUSH_POSTGRES to a test database");
            return;
        }

        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            await ResetPostgresAsync(connectionString);
            await using (var connection = new Npgsql.NpgsqlConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var legacy = connection.CreateCommand();
                legacy.CommandText = """
                    CREATE TABLE players (player_id TEXT PRIMARY KEY, revision BIGINT NOT NULL, document JSONB NOT NULL);
                    CREATE TABLE runs (player_id TEXT NOT NULL, run_id TEXT NOT NULL, document JSONB NOT NULL, PRIMARY KEY (player_id, run_id));
                    CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
                    INSERT INTO runs (player_id, run_id, document) VALUES ('player_legacy', 'run_legacy', '{"outcomeHash":"legacy-hash"}'::jsonb);
                    """;
                await legacy.ExecuteNonQueryAsync();
            }

            var upgraded = new PostgresGameRepository(connectionString, root);
            await ConformsAsync("upgraded", upgraded, ConfigCases.Shipped);

            await using (var connection = new Npgsql.NpgsqlConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var query = connection.CreateCommand();
                query.CommandText = """
                    SELECT
                        (SELECT count(*) FROM information_schema.columns WHERE table_name = 'players' AND column_name IN ('schema_version', 'updated_at'))::int,
                        COALESCE(to_regclass('topple_runs')::text, ''),
                        COALESCE(to_regclass('runs')::text, ''),
                        (SELECT outcome_hash FROM topple_runs WHERE player_id = 'player_legacy');
                    """;
                await using var reader = await query.ExecuteReaderAsync();
                Check.True(await reader.ReadAsync(), "the upgrade query returns a row");
                Check.Equal(2, reader.GetInt32(0), "players gained schema_version and updated_at");
                Check.Equal("topple_runs", reader.GetString(1), "runs was renamed to topple_runs");
                Check.Equal(string.Empty, reader.GetString(2), "the legacy runs table is gone");
                Check.Equal("legacy-hash", reader.GetString(3), "the outcome hash is backfilled from the run document");
            }
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    internal static async Task ResetPostgresAsync(string connectionString)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DROP TABLE IF EXISTS topple_runs, runs, players, meta, schema_migrations CASCADE;";
        await command.ExecuteNonQueryAsync();
    }
    private static string Amounts(IEnumerable<RewardAmount> amounts) =>
        string.Join(",", amounts.Where(a => a.Amount != 0).OrderBy(a => a.RewardType, StringComparer.Ordinal).Select(a => $"{a.Amount} {a.RewardType}"));
}


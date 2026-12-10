using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Backup, restore and recovery of every persisted file (Phase 5).</summary>
internal static class BackupSpecs
{
    [Spec("BAK-01", "Backup and restore round trip: hot backup in commit-protocol order, every run replays byte-identically, the audit verifies, the same next draw")]
    public static async Task RoundTrip()
    {
        using var original = TestWorld.Create(ConfigEdit.UseV2, start: false);
        var host = Hosts.WithKeyFile(original);
        string playerId = await host.EnsureLocalPlayer.ExecuteAsync(CancellationToken.None);
        foreach (int length in new[] { 6, 9, 4 })
        {
            await Hosts.PlaceAsync(host, playerId, length);
            await Hosts.ToppleAsync(host, playerId);
        }

        await Hosts.PlaceAsync(host, playerId, 3);
        var history = Hosts.State(host, playerId).ToppleHistory;
        var replays = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in history)
        {
            replays[entry.RunId] = SpecJson.Serialize(Check.Ok(await host.GetToppleReplay.ExecuteAsync(playerId, entry.RunId, CancellationToken.None), "replay"));
        }

        string bootstrap = SpecJson.Serialize(Check.Ok(await host.GetBootstrapState.ExecuteAsync(playerId, CancellationToken.None), "bootstrap"));
        string backupRoot = Path.Combine(original.Root, "backups");
        string output;
        using (DataDirectoryLock.Acquire(original.DataDirectory))
        {
            (int code, output) = Scripts.Run("backup-data.ps1", "-DataDirectory", original.DataDirectory, "-BackupRoot", backupRoot);
            Check.Equal(0, code, "backup while a server holds the data lock: " + output);
        }

        string backup = Scripts.Value(output, "Backup directory");
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(backup, "backup-manifest.json")))!;
        Check.True(manifest["serverRunning"]!.GetValue<bool>(), "the manifest records the hot backup");
        var files = manifest["files"]!.AsArray().Select(f => (Path: f!["path"]!.GetValue<string>(), Phase: f["phase"]!.GetValue<int>(), Sha: f["sha256"]!.GetValue<string>())).ToList();
        var onDisk = Directory.GetFiles(original.DataDirectory, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(original.DataDirectory, f).Replace('\\', '/'))
            .Where(f => !f.EndsWith(".server.lock", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        Check.Equal(string.Join(",", onDisk), string.Join(",", files.Select(f => f.Path).Order(StringComparer.Ordinal)), "every data file except the lock is in the manifest");
        foreach (var file in files)
        {
            Check.Equal(Sha256(Path.Combine(original.DataDirectory, file.Path)), file.Sha, $"{file.Path}: SHA-256");
        }

        Check.True(files.Select(f => f.Phase).SequenceEqual(files.Select(f => f.Phase).Order()), "files are copied phase by phase");
        int PhaseOf(string pattern) => files.First(f => Regex.IsMatch(f.Path, pattern)).Phase;
        int[] phases = [PhaseOf("^local-player\\.json$"), PhaseOf("/audit\\.jsonl$"), PhaseOf("/state\\.json$"), PhaseOf("/runs/"), PhaseOf("^config-snapshots/"), PhaseOf("^secrets/rng\\.key$")];
        Check.True(phases.SequenceEqual(phases.Order()) && phases.Distinct().Count() == phases.Length, $"pointer, audit, states, then runs, snapshots and secrets: {string.Join(",", phases)}");

        using var restored = TestWorld.Create(ConfigEdit.UseV2, start: false);
        var (restoreCode, restoreOutput) = Scripts.Run("restore-data.ps1", "-Backup", backup, "-DataDirectory", restored.DataDirectory);
        Check.Equal(0, restoreCode, "restore into a fresh directory: " + restoreOutput);
        restored.Clock.Set(original.Clock.UtcNow);
        var copy = Hosts.WithKeyFile(restored);
        Check.Equal(playerId, await copy.EnsureLocalPlayer.ExecuteAsync(CancellationToken.None), "the restored pointer names the same player");
        foreach (var (runId, json) in replays)
        {
            Check.Equal(json, SpecJson.Serialize(Check.Ok(await copy.GetToppleReplay.ExecuteAsync(playerId, runId, CancellationToken.None), "restored replay")), $"run {runId} replays byte-identically");
        }

        Check.Equal(bootstrap, SpecJson.Serialize(Check.Ok(await copy.GetBootstrapState.ExecuteAsync(playerId, CancellationToken.None), "restored bootstrap")), "the restored state is the same");
        AuditFile.ExpectComplete(await copy.AuditVerifier.VerifyAsync(playerId, CancellationToken.None), "restored audit");

        // Same state and same restored key: the next PLACE draws exactly what the original would have drawn.
        var next = await Hosts.PlaceOnceAsync(host, playerId, "bak01-next-place");
        var restoredNext = await Hosts.PlaceOnceAsync(copy, playerId, "bak01-next-place");
        Check.Equal(SpecJson.Serialize(next), SpecJson.Serialize(restoredNext), "the restored random key gives the same draw");
    }

    [Spec("BAK-02", "Restore refuses, changing nothing, while a server holds the data lock or when the backup fails its manifest")]
    public static async Task RestoreRefusals()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(3);
        var (code, output) = Scripts.Run("backup-data.ps1", "-DataDirectory", world.DataDirectory, "-BackupRoot", Path.Combine(world.Root, "backups"));
        Check.Equal(0, code, "backup: " + output);
        string backup = Scripts.Value(output, "Backup directory");
        await world.PlaceManyAsync(2);
        string data = Snapshot(world.DataDirectory);

        void ExpectRefused(string what, string reason)
        {
            var (refusedCode, refusedOutput) = Scripts.Run("restore-data.ps1", "-Backup", backup, "-DataDirectory", world.DataDirectory);
            Check.NotEqual(0, refusedCode, $"{what}: refused");
            Check.True(refusedOutput.Contains(reason, StringComparison.Ordinal), $"{what}: the reason is given: {refusedOutput}");
            Check.Equal(data, Snapshot(world.DataDirectory), $"{what}: data unchanged");
            Check.Empty(Directory.GetDirectories(world.Root).Where(d => Path.GetFileName(d).StartsWith("data.", StringComparison.Ordinal)), $"{what}: no staging or moved directory left");
        }

        using (DataDirectoryLock.Acquire(world.DataDirectory))
        {
            Check.Throws<IOException>(() => DataDirectoryLock.Acquire(world.DataDirectory), "a second server cannot use the same data directory");
            ExpectRefused("server running", "a server is running");
        }

        string state = Directory.GetFiles(backup, "state.json", SearchOption.AllDirectories).Single();
        byte[] bytes = File.ReadAllBytes(state);
        File.WriteAllBytes(state, [.. bytes[..^2], (byte)'x', bytes[^1]]);
        ExpectRefused("changed file", "does not match its manifest");
        File.WriteAllBytes(state, bytes);

        File.WriteAllText(Path.Combine(backup, "players", "extra.json"), "{}");
        ExpectRefused("extra file", "does not match its manifest");
        File.Delete(Path.Combine(backup, "players", "extra.json"));

        string manifestPath = Path.Combine(backup, "backup-manifest.json");
        string manifest = File.ReadAllText(manifestPath);
        File.WriteAllText(manifestPath, manifest.Replace("\"secrets/rng.key\"", "\"../outside/rng.key\"", StringComparison.Ordinal).Replace("\"local-player.json\"", "\"../local-player.json\"", StringComparison.Ordinal));
        ExpectRefused("path outside the data directory", "does not match its manifest");
        File.WriteAllText(manifestPath, manifest);

        var (restoreCode, restoreOutput) = Scripts.Run("restore-data.ps1", "-Backup", backup, "-DataDirectory", world.DataDirectory);
        Check.Equal(0, restoreCode, "a verified backup restores: " + restoreOutput);
        string previous = Scripts.Value(restoreOutput, "Previous data kept in");
        Check.Equal(data, Snapshot(previous), "the replaced data directory is kept intact");
        world.Restart();
        Check.Equal(4L, world.State().Revision, "the backup's revision is back");
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "restored audit");
    }

    [Spec("BAK-03", "A missing or damaged player pointer adopts the only stored player instead of starting a new one; with several players the start is refused")]
    public static async Task PointerRecovery()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(4);
        string playerId = world.PlayerId;
        string pointer = Path.Combine(world.DataDirectory, LocalPlayerRecovery.PointerFileName);

        File.Delete(pointer);
        world.Restart();
        Check.Equal(playerId, world.PlayerId, "missing pointer: the stored player is adopted");
        Check.Equal(5L, world.State().Revision, "with its progress");
        Check.True(File.Exists(pointer), "the pointer is written again");
        Check.True(world.Diagnostics.Any(d => d.Contains("adopted the only stored player", StringComparison.Ordinal)), "the recovery is logged");

        File.WriteAllText(pointer, "{ \"playerId\": ");
        world.Restart();
        Check.Equal(playerId, world.PlayerId, "unreadable pointer: the stored player is adopted");
        Check.True(File.Exists(pointer + ".corrupt"), "the damaged pointer is kept for inspection");
        Check.Ok(await world.PlaceAsync(), "play continues");

        string players = Path.Combine(world.DataDirectory, "players");
        Directory.CreateDirectory(Path.Combine(players, "player_second"));
        File.Copy(world.StatePath, Path.Combine(players, "player_second", "state.json"));
        File.Delete(pointer);
        var refused = Check.Throws<InvalidDataException>(world.Restart, "two stored players and no pointer");
        Check.True(refused.Message.Contains("2 players", StringComparison.Ordinal), "the refusal explains why: " + refused.Message);
        Check.Equal(2, Directory.GetDirectories(players).Length, "no third player was created");
    }

    [Spec("BAK-04", "A missing run file and a damaged random key are refused and reported, never silently replaced")]
    public static async Task DamagedRunAndKey()
    {
        using var world = TestWorld.Create();
        await world.PlaceManyAsync(5);
        var before = world.State();
        var topple = Check.Ok(await world.ToppleAsync("bak04-topple"), "topple");
        string runFile = world.Host.FileRepository!.RunPath(world.PlayerId, topple.RunId);
        string run = File.ReadAllText(runFile);
        File.Delete(runFile);
        await Check.ThrowsAsync<InvalidOperationException>(() => world.Host.GetToppleReplay.ExecuteAsync(world.PlayerId, topple.RunId, CancellationToken.None), "replay of a missing run");
        await Check.ThrowsAsync<InvalidOperationException>(() => world.ToppleAsync("bak04-topple", expectedRevision: before.Revision, sequenceId: before.ActiveSequence.SequenceId), "retry that would serve a missing run");
        var report = await AuditFile.VerifyAsync(world);
        Check.True(report.Issues.Any(i => i.Code == "RunMissing"), "the audit reports the missing run: " + AuditFile.Describe(report));
        File.WriteAllText(runFile, run);
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "after restoring the run file");

        using var keyed = TestWorld.Create(start: false);
        Hosts.WithKeyFile(keyed);
        string key = Path.Combine(keyed.DataDirectory, "secrets", "rng.key");
        byte[] keyBytes = File.ReadAllBytes(key);
        Check.True(keyBytes.Length > 40 && keyBytes[0] == (byte)'D' && keyBytes[1] == (byte)'R' && keyBytes[5] == (byte)'2', "an encrypted key envelope is created at the first start");
        File.WriteAllBytes(key, new byte[31]);
        Check.Throws<InvalidDataException>(() => Hosts.WithKeyFile(keyed), "a damaged key stops the start instead of being replaced");
        Check.Equal(31L, new FileInfo(key).Length, "and is left for recovery from the backup");
    }

    private static string Sha256(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>Relative path and hash of every file but the server lock, to prove a directory did not change.</summary>
    private static string Snapshot(string directory) =>
        string.Join("\n", Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
            .Where(f => !string.Equals(Path.GetFileName(f), ".server.lock", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(f => Path.GetRelativePath(directory, f) + " " + Sha256(f)));
}

/// <summary>Hosts that keep their random key in <c>data/secrets</c> like the server, unlike <see cref="TestWorld"/>.</summary>
internal static class Hosts
{
    public static LocalGameHost WithKeyFile(TestWorld world) =>
        new(new LocalGameHostOptions(world.DataDirectory, world.ConfigDirectory, world.Clock, world.Ids, RandomKey: null, Diagnostics: world.Diagnostics.Add));

    public static PlayerState State(LocalGameHost host, string playerId) =>
        host.Repository.LoadAsync(playerId, CancellationToken.None).GetAwaiter().GetResult()!.State;

    public static async Task<PlaceResponse> PlaceOnceAsync(LocalGameHost host, string playerId, string key) =>
        Check.Ok(await host.PlaceStone.ExecuteAsync(playerId, new PlaceCommand(key, State(host, playerId).Revision), CancellationToken.None), "place");

    public static async Task PlaceAsync(LocalGameHost host, string playerId, int count)
    {
        for (int i = 0; i < count; i++)
        {
            await PlaceOnceAsync(host, playerId, $"hosts-place-{Guid.NewGuid():N}");
        }
    }

    public static async Task<ToppleResponse> ToppleAsync(LocalGameHost host, string playerId)
    {
        var state = State(host, playerId);
        var command = new ToppleCommand($"hosts-topple-{Guid.NewGuid():N}", state.Revision, state.ActiveSequence.SequenceId, AnimationModes.Normal);
        return Check.Ok(await host.ToppleSequence.ExecuteAsync(playerId, command, CancellationToken.None), "topple");
    }
}

/// <summary>Runs repository scripts with the approved Windows PowerShell 5.1, as a user would.</summary>
internal static class Scripts
{
    public static (int ExitCode, string Output) Run(string script, params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = RepoPaths.Root,
        };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(RepoPaths.Root, "scripts", script) }.Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new SpecFailedException($"{script} could not be started.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            throw new SpecFailedException($"{script} did not finish within two minutes.");
        }

        return (process.ExitCode, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
    }

    /// <summary>The value printed after "<paramref name="label"/>:" on its own line.</summary>
    public static string Value(string output, string label)
    {
        var match = Regex.Match(output, "^" + Regex.Escape(label) + ":\\s*(?<value>.+?)\\s*$", RegexOptions.Multiline);
        Check.True(match.Success, $"'{label}:' in the script output: {output}");
        return match.Groups["value"].Value;
    }
}

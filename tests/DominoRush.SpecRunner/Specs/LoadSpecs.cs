using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Infrastructure;
using DominoRush.Server;
using DominoRush.Server.Auth;

namespace DominoRush.SpecRunner;

/// <summary>Phase 6 load (ADR-0013): twice the 25-player pilot plays at the same time through the real HTTP server.</summary>
internal static class LoadSpecs
{
    public const int PilotPlayers = 25;
    private const int Players = PilotPlayers * 2;
    private const int Rounds = 3;
    private const int PlacesPerRound = 4;
    private const int LatencyAttempts = 3;

    [Spec("LOAD-01", "50 concurrent dev-user players (2x the 25-player pilot) bootstrap, PLACE and TOPPLE over HTTP: no 5xx or lost update, every audit ledger verifies, latency percentiles recorded")]
    public static async Task ConcurrentPilotPlayers()
    {
        // The latency ceiling is hardware dependent: keep 2 s on a developer machine and allow a
        // larger ceiling on a shared CI runner. Correctness checks never relax, on any attempt.
        int limitMs = int.TryParse(Environment.GetEnvironmentVariable("DOMINORUSH_LOAD_P95_MS"), out int configured) && configured > 0 ? configured : 2000;

        // Every commit waits for the disk, and a disk shared with other programs pauses for a second now and then.
        // A pause spoils one attempt; a slow server fails all of them.
        var attempts = new List<double>();
        while (attempts.Count < LatencyAttempts && !attempts.Any(p95 => p95 < limitMs))
        {
            attempts.Add(await PilotLoadAsync());
        }

        Check.True(attempts.Any(p95 => p95 < limitMs), $"p95 latency with twice the pilot stays under {limitMs} ms in one of {LatencyAttempts} attempts: {string.Join(", ", attempts.Select(Measurements.Ms))}");
    }

    /// <summary>Plays the whole load once, checks every commit and returns the p95 latency in milliseconds.</summary>
    private static async Task<double> PilotLoadAsync()
    {
        using var world = TestWorld.Create(start: false);
        string? postgres = Environment.GetEnvironmentVariable("DOMINORUSH_POSTGRES");
        var store = string.IsNullOrWhiteSpace(postgres) ? PlayerStoreKind.File : PlayerStoreKind.Postgres;
        if (store == PlayerStoreKind.Postgres)
        {
            await DatabaseReadinessSpecs.ResetPostgresAsync(postgres!);
        }

        var names = Enumerable.Range(1, Players).Select(i => string.Create(CultureInfo.InvariantCulture, $"load{i:D2}")).ToList();
        var latencies = new ConcurrentBag<double>();
        var failures = new ConcurrentQueue<string>();
        var revisions = new ConcurrentDictionary<string, (long Start, long End)>();
        var watch = Stopwatch.StartNew();
        await using (var server = await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.DevUsers, store: store, database: postgres)))
        {
            await Task.WhenAll(names.Select(name => Task.Run(() => PlayAsync(server, name, latencies, failures, revisions))));
        }

        double seconds = watch.Elapsed.TotalSeconds;
        Check.Empty(failures, "every request of every player succeeded");
        Check.Equal(Players * (1 + (Rounds * (PlacesPerRound + 2))), latencies.Count, "requests sent");

        // The data now belongs to dev users only, so it is opened without the local player (whose guard would refuse).
        var host = new LocalGameHost(new LocalGameHostOptions(world.DataDirectory, world.ConfigDirectory, world.Clock, world.Ids, world.Key, null, _ => { }, world.IdempotencyRetention, Store: store, DatabasePath: postgres));
        foreach (string name in names)
        {
            var (start, end) = revisions[name];
            Check.Equal(start + (Rounds * (PlacesPerRound + 1)), end, name + ": every PLACE and TOPPLE committed exactly once");
            string? playerId = await host.PlayerDirectory.FindPlayerAsync(new PlayerIdentity(RequestAuthenticator.DevProvider, name), CancellationToken.None);
            Check.True(playerId is not null, name + " is bound");
            var audit = await host.AuditVerifier.VerifyAsync(playerId!, CancellationToken.None);
            Check.True(audit.IsIntact && audit.IsComplete, $"{name}: audit {string.Join("; ", audit.Issues)} gaps {audit.Gaps.Count}");
            Check.Equal<long?>(end, audit.StateRevision, name + ": the audit ends at the committed state");
        }

        Check.Equal(Players, Directory.GetFiles(Path.Combine(world.DataDirectory, FilePlayerDirectory.DirectoryName, RequestAuthenticator.DevProvider), "*.json").Length, "one binding per player");
        var samples = latencies.ToList();
        double p95 = Measurements.Percentile(samples, 95);
        Measurements.Record("LOAD-01", string.Create(CultureInfo.InvariantCulture,
            $"{Players} players x {Rounds} rounds, {samples.Count} requests in {seconds:F1} s ({samples.Count / seconds:F0}/s): p50 {Measurements.Ms(Measurements.Percentile(samples, 50))}, p95 {Measurements.Ms(p95)}, p99 {Measurements.Ms(Measurements.Percentile(samples, 99))}, max {Measurements.Ms(samples.Max())}"));
        return p95;
    }

    [Spec("LOAD-02", "Load ladder: escalating dev-user player counts (rungs 50..top, top from DOMINORUSH_LOAD_LADDER_TOP, default 200) bootstrap, 3 rounds of 4 PLACE and 1 TOPPLE per player over HTTP; no 5xx or lost update, every audit ledger verifies, latency percentiles recorded per rung")]
    public static async Task LoadLadder()
    {
        int top = int.TryParse(Environment.GetEnvironmentVariable("DOMINORUSH_LOAD_LADDER_TOP"), out int configured) && configured > 0 ? configured : 200;
        int[] rungs = new[] { 50, 100, 200, 500, 1000, 2500, 5000, 10000 }.Where(n => n <= top).ToArray();

        using var world = TestWorld.Create(start: false);
        string? postgres = Environment.GetEnvironmentVariable("DOMINORUSH_POSTGRES");
        var store = string.IsNullOrWhiteSpace(postgres) ? PlayerStoreKind.File : PlayerStoreKind.Postgres;
        if (store == PlayerStoreKind.Postgres)
        {
            await DatabaseReadinessSpecs.ResetPostgresAsync(postgres!);
        }

        var latencies = new ConcurrentBag<double>();
        var failures = new ConcurrentQueue<string>();
        await using (var server = await SharedServer.StartAsync(SharedServer.Options(world, AuthMode.DevUsers, store: store, database: postgres)))
        {
            foreach (int rung in rungs)
            {
                var names = Enumerable.Range(1, rung).Select(i => string.Create(CultureInfo.InvariantCulture, $"load2{rung:D4}-{i:D2}")).ToList();
                var revisions = new ConcurrentDictionary<string, (long Start, long End)>();
                var watch = Stopwatch.StartNew();
                await Task.WhenAll(names.Select(name => Task.Run(() => PlayAsync(server, name, latencies, failures, revisions))));

                Check.Empty(failures, "every request of every player succeeded");
                Check.Equal(rung * (1 + (Rounds * (PlacesPerRound + 2))), latencies.Count, "requests sent");

                // The data now belongs to dev users only, so it is opened without the local player (whose guard would refuse).
                var host = new LocalGameHost(new LocalGameHostOptions(world.DataDirectory, world.ConfigDirectory, world.Clock, world.Ids, world.Key, null, _ => { }, world.IdempotencyRetention, Store: store, DatabasePath: postgres));
                foreach (string name in names)
                {
                    var (start, end) = revisions[name];
                    Check.Equal(start + (Rounds * (PlacesPerRound + 1)), end, name + ": every PLACE and TOPPLE committed exactly once");
                    string? playerId = await host.PlayerDirectory.FindPlayerAsync(new PlayerIdentity(RequestAuthenticator.DevProvider, name), CancellationToken.None);
                    Check.True(playerId is not null, name + " is bound");
                    var audit = await host.AuditVerifier.VerifyAsync(playerId!, CancellationToken.None);
                    Check.True(audit.IsIntact && audit.IsComplete, $"{name}: audit {string.Join("; ", audit.Issues)} gaps {audit.Gaps.Count}");
                    Check.Equal<long?>(end, audit.StateRevision, name + ": the audit ends at the committed state");
                }

                var samples = latencies.ToList();
                double p95 = Measurements.Percentile(samples, 95);
                Measurements.Record("LOAD-02", string.Create(CultureInfo.InvariantCulture,
                    $"{rung} players, {samples.Count} requests in {watch.Elapsed.TotalSeconds:F1} s ({samples.Count / Math.Max(watch.Elapsed.TotalSeconds, 0.0001):F0}/s): p50 {Measurements.Ms(Measurements.Percentile(samples, 50))}, p95 {Measurements.Ms(p95)}, p99 {Measurements.Ms(Measurements.Percentile(samples, 99))}, max {Measurements.Ms(samples.Max())}"));
                latencies.Clear();
            }
        }

        var allNames = new List<string>();
        foreach (int rung in rungs)
        {
            allNames.AddRange(Enumerable.Range(1, rung).Select(i => string.Create(CultureInfo.InvariantCulture, $"load2{rung:D4}-{i:D2}")));
        }
        Check.Equal(allNames.Count, Directory.GetFiles(Path.Combine(world.DataDirectory, FilePlayerDirectory.DirectoryName, RequestAuthenticator.DevProvider), "*.json").Length, "one binding per player");
    }

    private static async Task PlayAsync(SharedServer server, string name, ConcurrentBag<double> latencies, ConcurrentQueue<string> failures, ConcurrentDictionary<string, (long Start, long End)> revisions)
    {
        async Task<JsonObject?> SendAsync(HttpMethod method, string path, string? json = null, string? key = null)
        {
            var watch = Stopwatch.StartNew();
            var reply = await server.SendAsync(method, path, devUser: name, json: json, key: key);
            latencies.Add(watch.Elapsed.TotalMilliseconds);
            if (reply.Status != 200)
            {
                failures.Enqueue($"{name} {method} {path}: {reply.Status} {reply.Body}");
                return null;
            }

            return reply.Json;
        }

        var boot = await SendAsync(HttpMethod.Get, "/api/v1/bootstrap");
        if (boot is null)
        {
            return;
        }

        long start = boot["revision"]!.GetValue<long>();
        long revision = start;
        string sequence = boot["activeSequence"]!["sequenceId"]!.GetValue<string>();
        for (int round = 0; round < Rounds; round++)
        {
            for (int i = 0; i < PlacesPerRound; i++)
            {
                var placed = await SendAsync(HttpMethod.Post, "/api/v1/place", $"{{\"expectedRevision\":{revision}}}", $"load-{name}-r{round}-p{i}");
                if (placed is null)
                {
                    return;
                }

                revision = placed["revision"]!.GetValue<long>();
            }

            var topple = await SendAsync(HttpMethod.Post, "/api/v1/topple", $"{{\"expectedRevision\":{revision},\"sequenceId\":\"{sequence}\",\"animationMode\":\"Skip\"}}", $"load-{name}-r{round}-t");
            if (topple is null)
            {
                return;
            }

            revision = topple["revision"]!.GetValue<long>();
            var next = await SendAsync(HttpMethod.Get, "/api/v1/bootstrap");
            if (next is null)
            {
                return;
            }

            if (next["revision"]!.GetValue<long>() != revision)
            {
                failures.Enqueue($"{name}: bootstrap shows revision {next["revision"]} after TOPPLE committed {revision}");
                return;
            }

            sequence = next["activeSequence"]!["sequenceId"]!.GetValue<string>();
        }

        revisions[name] = (start, revision);
    }
}


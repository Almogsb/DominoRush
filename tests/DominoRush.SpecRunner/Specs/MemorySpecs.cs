using System.Diagnostics;
using System.Globalization;

namespace DominoRush.SpecRunner;

/// <summary>Spec 13.8: no memory growth between 100 consecutive topples.</summary>
internal static class MemorySpecs
{
    private const int WarmupCycles = 20;
    private const int MeasuredCycles = 100;
    private const int SampleEvery = 10;
    private const int StonesPerCycle = 3;

    /// <summary>
    /// The idempotency log is capped during the warm-up, so the state file only grows by its topple history and
    /// the runtime's shared buffer pool stays at the size of the largest document (it keeps buffers rounded up to
    /// a power of two, which is a step, not a trend: docs/performance-report.md). Nothing in the host should
    /// outlive a request. One retained player document per cycle would add several MiB over 100 cycles, one
    /// retained run or ledger per cycle about 1-2 MiB; 512 KiB allows one pool step at this state size and
    /// stays far below any per-cycle leak.
    /// </summary>
    private const long GrowthLimitBytes = 512 * 1024;

    private const int IdempotencyRetention = 20;

    [Spec("PERF-05", "No memory growth over 100 consecutive PLACE+TOPPLE cycles through the use cases on file-backed storage")]
    public static async Task NoMemoryGrowth()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV2);
        world.IdempotencyRetention = IdempotencyRetention;
        world.Restart();
        int interval = (await world.BootstrapAsync()).TurnWallet.RegenerationIntervalSeconds;

        async Task CyclesAsync(int count)
        {
            for (int cycle = 0; cycle < count; cycle++)
            {
                for (int i = 0; i < StonesPerCycle; i++)
                {
                    world.Clock.Advance(TimeSpan.FromSeconds(interval));
                    Check.Ok(await world.PlaceAsync(), "place");
                }

                Check.Ok(await world.ToppleAsync(), "topple");
            }
        }

        // Warm-up: JIT, config snapshot and audit caches, file system caches.
        await CyclesAsync(WarmupCycles);
        var samples = new List<long> { LiveHeap() };
        var watch = Stopwatch.StartNew();
        for (int done = 0; done < MeasuredCycles; done += SampleEvery)
        {
            await CyclesAsync(SampleEvery);
            samples.Add(LiveHeap());
        }

        watch.Stop();

        // Only increases count: the runtime trims buffers that earlier specs left in the shared pool while this
        // runs, and such drops must not hide a leak.
        long growth = samples.Zip(samples.Skip(1), (a, b) => Math.Max(0, b - a)).Sum();
        long net = samples[^1] - samples[0];
        long stateBytes = new FileInfo(world.StatePath).Length;
        Measurements.Record("PERF-05", string.Create(
            CultureInfo.InvariantCulture,
            $"live managed heap {samples[0] / 1024} KiB after {WarmupCycles} warm-up cycles, {samples[^1] / 1024} KiB after {MeasuredCycles} more PLACE x{StonesPerCycle} + TOPPLE cycles (net {net / 1024} KiB); summed increases between the {samples.Count} samples {growth / 1024} KiB (limit {GrowthLimitBytes / 1024} KiB, idempotency retention {IdempotencyRetention}); {MeasuredCycles} cycles took {watch.ElapsedMilliseconds} ms including sampling; state.json {stateBytes / 1024} KiB with {world.State().ToppleHistory.Count} history entries"));
        Check.Equal(WarmupCycles + MeasuredCycles, world.State().ToppleHistory.Count, "every cycle committed");
        Check.True(growth < GrowthLimitBytes, string.Create(CultureInfo.InvariantCulture, $"the live heap grew by {growth / 1024} KiB over {MeasuredCycles} cycles (limit {GrowthLimitBytes / 1024} KiB); samples: {string.Join(", ", samples.Select(s => s / 1024))} KiB"));
        AuditFile.ExpectComplete(await AuditFile.VerifyAsync(world), "audit after 120 cycles");
    }

    /// <summary>Live managed bytes after a full, compacting collection, once finalizers have run.</summary>
    private static long LiveHeap()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        return GC.GetTotalMemory(forceFullCollection: true);
    }
}

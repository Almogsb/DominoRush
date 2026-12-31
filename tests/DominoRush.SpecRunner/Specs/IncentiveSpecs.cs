using System.Diagnostics;
using System.Globalization;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>Spec 13.6, the exit criterion of Phase 4: TOPPLE habits are compared with the real rules (see docs/economy-report.md).</summary>
internal static class IncentiveSpecs
{
    private const int Cycles = 400;
    private const long Seed = 1;

    [Spec("INC-01", "Incentive simulation (spec 13.6) with the newest linear config (v14): spam below the minimum is not the best way to Charge, no strategy wins every metric, long sequences win rare potential, medium TOPPLEs win frequent progression")]
    public static void IncentiveAcceptance()
    {
        // v15+ is the endless-line core with its own economy; this simulation is the linear game's acceptance test.
        var config = ConfigCases.Repo.Find("v14") ?? ConfigCases.Shipped;
        var request = new IncentiveRequest(Cycles, Seed);
        Check.True(IncentiveSimulator.CheckRequest(config, request) is null, "a valid request");
        var watch = Stopwatch.StartNew();
        var result = IncentiveSimulator.Run(config, request, DevRandom.ForSeed(Seed));
        watch.Stop();
        var metrics = result.Strategies.ToDictionary(m => m.StrategyId, StringComparer.Ordinal);
        Check.Equal("1x100,2x50,4x25,10x10,spam", string.Join(",", result.Strategies.Select(s => s.StrategyId)), "the strategies of spec 13.6");
        Check.Equal("1 2 4 10", string.Join(" ", new[] { "1x100", "2x50", "4x25", "10x10" }.Select(id => metrics[id].Topples.ToString(CultureInfo.InvariantCulture))), "TOPPLEs per 100 stones");
        Check.True(metrics["spam"].QualifyingTopples == 0 && metrics["spam"].Charge == 0, "spam of 1-4 stones never qualifies, so it earns no Charge");
        string winners = string.Join(", ", result.Winners.Select(w => $"{w.Metric} {w.StrategyId}"));
        Check.True(result.Acceptance.SpamNotBestForCharge, "spam is not the best way to Charge: " + winners);
        Check.True(result.Acceptance.NoSingleWinner, "no single strategy wins every metric: " + winners);
        Check.True(result.Acceptance.LongWinsRarePotential, "the longest sequences win the rare potential: " + winners);
        Check.True(result.Acceptance.MediumWinsProgression, "a medium strategy wins Charge and Perfect claims: " + winners);
        Check.True(result.Strategies.All(m => m.Coins > 0 && m.Value > 0), "every strategy earns rewards");

        var again = IncentiveSimulator.Run(config, request, DevRandom.ForSeed(Seed));
        Check.Equal(SpecJson.Serialize(result), SpecJson.Serialize(again), "the same seed reproduces the simulation exactly (any thread count)");
        Check.True(IncentiveSimulator.CheckRequest(config, request with { Cycles = 0 }) is { Code: GameErrorCode.ValidationFailed }, "at least one cycle");
        Check.True(IncentiveSimulator.CheckRequest(config, request with { Cycles = IncentiveSimulator.MaxCycles + 1 }) is { Code: GameErrorCode.ValidationFailed }, "a bounded cycle count");
        Measurements.Record("INC-01", string.Create(CultureInfo.InvariantCulture, $"{Cycles} cycles x 5 strategies in {watch.ElapsedMilliseconds} ms; winners: {winners}"));
    }
}

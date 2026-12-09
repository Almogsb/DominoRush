using System.Diagnostics;
using System.Globalization;
using System.Text;
using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>
/// <c>--incentive &lt;cycles&gt;</c>: the reproducible incentive simulation of spec 13.6 with the active installed config,
/// outside the spec run. It prints the comparison and, with <c>--report</c>, writes it into a markdown file between
/// the markers <c>&lt;!-- incentive:begin --&gt;</c> and <c>&lt;!-- incentive:end --&gt;</c>, keeping the rest of the file.
/// The exit code is 0 only when the acceptance criteria hold.
/// </summary>
internal static class IncentiveCli
{
    public const string BeginMarker = "<!-- incentive:begin -->";
    public const string EndMarker = "<!-- incentive:end -->";

    internal sealed class Options
    {
        public int? Cycles { get; private set; }

        public long Seed { get; private set; } = 1;

        public int? Level { get; private set; }

        public string? Report { get; private set; }

        public bool TryParse(string[] args, ref int index)
        {
            if (index + 1 >= args.Length)
            {
                return false;
            }

            switch (args[index])
            {
                case "--incentive":
                    Cycles = int.Parse(args[++index], NumberStyles.None, CultureInfo.InvariantCulture);
                    return true;
                case "--seed":
                    Seed = long.Parse(args[++index], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                    return true;
                case "--level":
                    Level = int.Parse(args[++index], NumberStyles.None, CultureInfo.InvariantCulture);
                    return true;
                case "--report":
                    Report = args[++index];
                    return true;
                default:
                    return false;
            }
        }
    }

    public static int Run(Options options)
    {
        var config = new FileGameConfigProvider(RepoPaths.ConfigDirectory).Active;
        var request = new IncentiveRequest(options.Cycles!.Value, options.Seed, options.Level);
        if (IncentiveSimulator.CheckRequest(config, request) is { } error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Incentive simulation: config {config.ConfigVersion}, {request.Cycles:N0} cycles per strategy, seed {request.Seed}, {Environment.ProcessorCount} threads"));
        var watch = Stopwatch.StartNew();
        var result = IncentiveSimulator.Run(config, request, DevRandom.ForSeed(request.Seed));
        watch.Stop();
        string markdown = Markdown(result, watch.Elapsed);
        Console.WriteLine(markdown);
        if (options.Report is { } report)
        {
            WriteReport(Path.GetFullPath(report), markdown);
            Console.WriteLine($"Report written to {report}");
        }

        return result.Acceptance.Passed ? 0 : 1;
    }

    public static string Markdown(IncentiveResult result, TimeSpan elapsed)
    {
        string F(double value, int digits = 1) => value.ToString("N" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        var text = new StringBuilder();
        text.AppendLine(BeginMarker);
        text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"Config `{result.ConfigVersion}`, {result.Cycles:N0} cycles per strategy ({result.Cycles * 5L:N0} in total, {result.Cycles * 5L * result.StonesPerCycle:N0} stones), seed {result.Seed}, starting level {result.Level}; run time {elapsed.TotalSeconds:N1} s on {Environment.ProcessorCount} threads."));
        text.AppendLine();
        text.AppendLine("Averages per cycle of 100 placed stones (one new player per cycle):");
        text.AppendLine();
        text.AppendLine("| Strategy | Topples | Qualifying | Charge | Coins | Gems | Value | Progression Coins | Perfect claims | Multiplier gain (bp) | Levels gained | Legacy drops | Surplus Charge | Freeze bank left | Best run (avg) | Best run (max) | Top-tier combos | Depth >= 3 | Max depth |");
        text.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var m in result.Strategies)
        {
            text.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"| {m.Label} | {F(m.Topples)} | {F(m.QualifyingTopples)} | {F(m.Charge)} | {F(m.Coins)} | {F(m.Gems, 2)} | {F(m.Value)} | {F(m.ProgressionCoins)} | {F(m.PerfectClaims, 2)} | {F(m.MultiplierGainBasisPoints)} | {F(m.LevelsGained, 2)} | {F(m.LegacyDrops, 2)} | {F(m.SurplusCharge, 2)} | {F(m.FrozenBankLeft)} | {F(m.BestRunValue)} | {m.MaxRunValue:N0} | {F(m.TopTierCombos, 2)} | {m.DeepChainShare:P1} | {m.MaxReactionDepth} |"));
        }

        text.AppendLine();
        text.AppendLine("Best strategy per metric: " + string.Join(", ", result.Winners.Select(w => string.Create(CultureInfo.InvariantCulture, $"{w.Metric} {w.StrategyId}"))) + ".");
        text.AppendLine();
        var a = result.Acceptance;
        text.AppendLine("Acceptance (spec 13.6):");
        text.AppendLine();
        text.AppendLine($"- Spam below the qualifying length is not the best way to Charge: {Verdict(a.SpamNotBestForCharge)}");
        text.AppendLine($"- No single strategy wins every metric: {Verdict(a.NoSingleWinner)}");
        text.AppendLine($"- Long sequences give the rare potential (best run, top combo tiers): {Verdict(a.LongWinsRarePotential)}");
        text.AppendLine($"- Medium TOPPLEs give the frequent progression (Charge, Perfect claims): {Verdict(a.MediumWinsProgression)}");
        text.AppendLine(EndMarker);
        return text.ToString();
    }

    private static string Verdict(bool passed) => passed ? "PASS" : "FAIL";

    private static void WriteReport(string path, string block)
    {
        string existing = File.Exists(path) ? File.ReadAllText(path) : "# Economy report\r\n\r\n";
        string normalized = block.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);
        int begin = existing.IndexOf(BeginMarker, StringComparison.Ordinal);
        int end = existing.IndexOf(EndMarker, StringComparison.Ordinal);
        string updated = begin >= 0 && end > begin
            ? string.Concat(existing.AsSpan(0, begin), normalized.TrimEnd('\r', '\n'), existing.AsSpan(end + EndMarker.Length))
            : existing.TrimEnd('\r', '\n') + "\r\n\r\n" + normalized;
        File.WriteAllText(path, updated, new UTF8Encoding(false));
    }
}

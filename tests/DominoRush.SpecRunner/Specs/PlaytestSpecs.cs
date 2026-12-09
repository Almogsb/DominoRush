using System.Globalization;
using System.Text.Json.Nodes;
using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.SpecRunner;

/// <summary>Local 100-cycle playtest instrumentation (Phase 5): <c>scripts/playtest-report.ps1</c>.</summary>
internal static class PlaytestSpecs
{
    [Spec("PLAY-01", "The playtest report reads committed runs: cycles, stone buckets, rewards by type and ledger source, safety limits and timing; it tolerates new and missing run fields")]
    public static async Task PlaytestReport()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV2);
        int interval = (await world.BootstrapAsync()).TurnWallet.RegenerationIntervalSeconds;
        int[] lengths = [1, 4, 6, 12, 26, 55, 101];
        var runs = new List<ToppleResponse>();
        foreach (int length in lengths)
        {
            world.Clock.Advance(TimeSpan.FromMinutes(30));
            for (int i = 0; i < length; i++)
            {
                // One regeneration interval per stone gives a turn back each time, so turns never run out.
                world.Clock.Advance(TimeSpan.FromSeconds(interval));
                Check.Ok(await world.PlaceAsync(), "place");
            }

            world.Clock.Advance(TimeSpan.FromSeconds(42));
            runs.Add(Check.Ok(await world.ToppleAsync(), "topple"));
        }

        // Later phases add fields (reaction ledger entries, ability depth, progression) and may drop others.
        string runsDirectory = Path.GetDirectoryName(world.Host.FileRepository!.RunPath(world.PlayerId, runs[^1].RunId))!;
        EditRun(runsDirectory, runs[^1].RunId, run =>
        {
            run["progression"] = new JsonObject { ["charge"] = 12, ["perfectTopple"] = true };
            run["rewardLedger"]!.AsArray().Add(new JsonObject
            {
                ["entryId"] = "reaction-1", ["rewardType"] = "Coins", ["amount"] = 5, ["sourceType"] = "Reaction",
                ["sourceId"] = "s", ["ruleId"] = "reaction:fire", ["isGuaranteed"] = false, ["chainDepth"] = 2,
            });
            run["abilityEvents"]!.AsArray().Add(new JsonObject { ["sequence"] = 999, ["abilityId"] = "Fire", ["depth"] = 1 });
        });
        EditRun(runsDirectory, runs[3].RunId, run =>
        {
            run.Remove("comboAchievements");
            run.Remove("wildAssignments");
            run.Remove("safetyLimitReached");
        });

        string orphan = Path.Combine(runsDirectory, "run_orphan000001.json");
        var orphanRun = JsonNode.Parse(File.ReadAllText(Path.Combine(runsDirectory, runs[2].RunId + ".json")))!;
        orphanRun["runId"] = "run_orphan000001";
        File.WriteAllText(orphan, orphanRun.ToJsonString());

        var (code, output) = Scripts.Run("playtest-report.ps1", "-DataDirectory", world.DataDirectory);
        Check.Equal(0, code, "report: " + output);
        string reportPath = Scripts.Value(output, "Report");
        Check.True(reportPath.StartsWith(Path.Combine(world.DataDirectory, "reports"), StringComparison.OrdinalIgnoreCase), "the report is written under data\\reports");
        string report = File.ReadAllText(reportPath);
        Expect(report, "7 committed runs read, 1 orphan runs skipped, 0 unreadable runs skipped");
        Expect(report, "| TOPPLE cycles | 7 |");
        Expect(report, $"| Stones placed | {lengths.Sum()} |");
        Expect(report, "| Safety limits reached | 0 |");
        Expect(report, string.Create(CultureInfo.InvariantCulture, $"| 1 | 12.0 | {lengths.Average():N1} | 101 |"));
        foreach (string bucket in new[] { "| 1-4 | 2 | 28.6 % |", "| 5-9 | 1 | 14.3 % |", "| 10-24 | 1 |", "| 25-49 | 1 |", "| 50-99 | 1 |", "| 100+ | 1 |" })
        {
            Expect(report, bucket);
        }

        var ledger = runs.SelectMany(r => r.Ledger).ToList();
        long coins = ledger.Where(e => e.RewardType == "Coins").Sum(e => e.Amount) + 5;
        Expect(report, string.Create(CultureInfo.InvariantCulture, $"| Coins | {coins:N0} |"));
        foreach (string source in new[] { LedgerSourceTypes.Stone, LedgerSourceTypes.Mystery, LedgerSourceTypes.Combo })
        {
            var entries = ledger.Where(e => e.SourceType == source).ToList();
            if (entries.Count > 0)
            {
                long amount = entries.Where(e => e.RewardType == "Coins").Sum(e => e.Amount);
                Expect(report, string.Create(CultureInfo.InvariantCulture, $"| {source} | {entries.Count:N0} | {amount:N0} ("));
            }
        }

        Expect(report, "| Reaction | 1 | 5 (");
        Expect(report, "- Share from Combo: Coins ");
        Expect(report, "depth 1 = 1");
        Expect(report, "| First PLACE to TOPPLE | 7 | 42.0s |");
        Expect(report, "| Between TOPPLEs | 6 |");

        var (newestCode, newestOutput) = Scripts.Run("playtest-report.ps1", "-DataDirectory", world.DataDirectory, "-Newest", "3");
        Check.Equal(0, newestCode, "newest 3: " + newestOutput);
        string newest = File.ReadAllText(Scripts.Value(newestOutput, "Report"));
        Expect(newest, "| TOPPLE cycles | 3 |");
        Expect(newest, $"| Stones placed | {lengths[^3..].Sum()} |");
    }

    private static void Expect(string report, string fragment) =>
        Check.True(report.Contains(fragment, StringComparison.Ordinal), $"the report contains '{fragment}':\n{report}");

    /// <summary>Edits a run file and keeps its time stamp, which is what "newest" is based on.</summary>
    private static void EditRun(string directory, string runId, Action<JsonObject> edit)
    {
        string path = Path.Combine(directory, runId + ".json");
        var written = File.GetLastWriteTimeUtc(path);
        var run = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        edit(run);
        File.WriteAllText(path, run.ToJsonString());
        File.SetLastWriteTimeUtc(path, written);
    }
}

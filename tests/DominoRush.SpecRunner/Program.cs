using System.Diagnostics;
using System.Globalization;
using System.Reflection;

namespace DominoRush.SpecRunner;

internal static class Program
{
    private static readonly string[] GroupOrder = ["DOM", "CFG", "TURN", "PLACE", "TOP", "BLD", "MYS", "CMB", "WILD", "RCT", "CHG", "LVL", "UPG", "PFT", "LEG", "FRZ", "MAG", "MUL", "PRV", "DET", "SNAP", "REPO", "DBR", "AUD", "BAK", "API", "SEC", "AUTH", "HOST", "SCN", "VIS", "PWA", "A11Y", "DEV", "INC", "ECO", "BAT", "TIM", "DAY", "NOT", "MCH", "EMP", "GEN", "SEA", "PLAY", "PERF", "LOAD", "MON", "OPS", "DEP", "JS", "DOC", "I18N"];

    private static async Task<int> Main(string[] args)
    {
        string? filter = null;
        var incentive = new IncentiveCli.Options();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--filter" && i + 1 < args.Length)
            {
                filter = args[++i];
            }
            else if (args[i] == "--repo" && i + 1 < args.Length)
            {
                RepoPaths.Override(args[++i]);
            }
            else if (incentive.TryParse(args, ref i))
            {
                continue;
            }
            else
            {
                Console.Error.WriteLine("Usage: DominoRush.SpecRunner [--filter <id prefix>] [--repo <repository root>]");
                Console.Error.WriteLine("       DominoRush.SpecRunner --incentive <cycles> [--seed <n>] [--level <n>] [--report <markdown file>] [--repo <repository root>]");
                return 2;
            }
        }

        if (incentive.Cycles is not null)
        {
            return IncentiveCli.Run(incentive);
        }

        var specs = typeof(Program).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Select(m => (Method: m, Spec: m.GetCustomAttribute<SpecAttribute>()))
            .Where(x => x.Spec is not null)
            .Select(x => (x.Method, Spec: x.Spec!))
            .OrderBy(x => GroupIndex(x.Spec.Id))
            .ThenBy(x => x.Spec.Id, StringComparer.Ordinal)
            .ToList();

        var duplicates = specs.GroupBy(s => s.Spec.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0)
        {
            Console.Error.WriteLine("Duplicate spec ids: " + string.Join(", ", duplicates));
            return 2;
        }

        if (filter is not null)
        {
            specs = specs.Where(s => s.Spec.Id.StartsWith(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        Console.WriteLine($"Domino Rush spec runner: {specs.Count} spec(s), repository {RepoPaths.Root}");
        int passed = 0;
        int failed = 0;
        var total = Stopwatch.StartNew();
        foreach (var (method, spec) in specs)
        {
            var watch = Stopwatch.StartNew();
            string? failure = null;
            try
            {
                if (method.Invoke(null, null) is Task task)
                {
                    await task;
                }
            }
            catch (Exception ex)
            {
                failure = Describe(ex);
            }

            watch.Stop();
            string line = string.Create(CultureInfo.InvariantCulture, $"{spec.Id,-9} {spec.Title} ({watch.ElapsedMilliseconds} ms)");
            if (failure is null)
            {
                passed++;
                Console.WriteLine("PASS  " + line);
            }
            else
            {
                failed++;
                Console.WriteLine("FAIL  " + line);
                Console.WriteLine("      " + failure.Replace("\n", "\n      ", StringComparison.Ordinal));
            }
        }

        var measurements = Measurements.All;
        if (measurements.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Measurements:");
            foreach (string measurement in measurements)
            {
                Console.WriteLine("  " + measurement);
            }
        }

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Specs: {passed} passed, {failed} failed, {specs.Count} total ({total.Elapsed.TotalSeconds:F1} s)"));
        return failed == 0 && specs.Count > 0 ? 0 : 1;
    }

    private static int GroupIndex(string id)
    {
        int index = Array.IndexOf(GroupOrder, id.Split('-')[0]);
        return index < 0 ? GroupOrder.Length : index;
    }

    private static string Describe(Exception exception)
    {
        var ex = exception;
        while (ex is TargetInvocationException { InnerException: { } inner })
        {
            ex = inner;
        }

        return ex is SpecFailedException ? ex.Message : $"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}";
    }
}


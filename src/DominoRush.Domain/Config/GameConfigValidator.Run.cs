namespace DominoRush.Domain;

public static partial class GameConfigValidator
{
    static partial void ValidateRun(GameConfig config, Action<string, string> add)
    {
        var run = config.Run;
        if (run is null)
        {
            return;
        }

        if (!string.Equals(run.Mode, RunModes.Linear, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(run.Mode, RunModes.Graph, StringComparison.OrdinalIgnoreCase))
        {
            add("run.mode", "must be 'linear' or 'graph'.");
        }

        if (run.MaxNodeCount is < 1 or > 10_000)
        {
            add("run.maxNodeCount", "must be between 1 and 10000.");
        }

        if (run.NodeCount < 1 || run.NodeCount > run.MaxNodeCount)
        {
            add("run.nodeCount", "must be between 1 and maxNodeCount.");
        }

        if (run.JunctionEvery < 1 || run.JunctionEvery > run.MaxNodeCount)
        {
            add("run.junctionEvery", "must be between 1 and maxNodeCount.");
        }

        if (run.ModifierEvery < 1 || run.ModifierEvery > run.MaxNodeCount)
        {
            add("run.modifierEvery", "must be between 1 and maxNodeCount.");
        }

        if (run.LineLength is < 2 or > 100)
        {
            add("run.lineLength", "must be between 2 and 100.");
        }

        if (run.CornerWindow is < 2 or > 100)
        {
            add("run.cornerWindow", "must be between 2 and 100.");
        }

        CheckBonus(run.LineBonusBasisPoints, "run.lineBonusBasisPoints", add);
        CheckBonus(run.CornerBonusBasisPoints, "run.cornerBonusBasisPoints", add);
        CheckBonus(run.LoopBonusBasisPoints, "run.loopBonusBasisPoints", add);

        if (run.Modifiers.Count == 0)
        {
            add("run.modifiers", "must not be empty.");
            return;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < run.Modifiers.Count; i++)
        {
            var modifier = run.Modifiers[i];
            string path = $"run.modifiers[{i}]";
            if (!IsRunModifier(modifier.Id))
            {
                add(path + ".id", "must be Gate, Crystal or TowerGate.");
            }
            else if (!ids.Add(modifier.Id))
            {
                add(path + ".id", "must be unique.");
            }

            if (modifier.Weight is < 1 or > 1_000_000)
            {
                add(path + ".weight", "must be between 1 and 1000000.");
            }

            if (modifier.MultiplierBasisPoints is < 10_000 or > 100_000)
            {
                add(path + ".multiplierBasisPoints", "must be between 10000 and 100000.");
            }
        }
    }

    private static void CheckBonus(int value, string path, Action<string, string> add)
    {
        if (value is < 0 or > 100_000)
        {
            add(path, "must be between 0 and 100000 basis points.");
        }
    }

    private static bool IsRunModifier(string id) =>
        string.Equals(id, RunModifiers.Gate, StringComparison.Ordinal)
        || string.Equals(id, RunModifiers.Crystal, StringComparison.Ordinal)
        || string.Equals(id, RunModifiers.TowerGate, StringComparison.Ordinal);
}

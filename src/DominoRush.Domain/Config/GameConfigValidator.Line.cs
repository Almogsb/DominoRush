namespace DominoRush.Domain;

public static partial class GameConfigValidator
{
    /// <summary>The nine line stones of v15 plus the three v16 stones, and the families they must carry.</summary>
    private static readonly IReadOnlyDictionary<string, string> LineStoneFamilies = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Gold"] = StoneFamilies.Value,
        ["Gem"] = StoneFamilies.Value,
        ["Mystery"] = StoneFamilies.Value,
        ["Wild"] = StoneFamilies.Bridge,
        ["Fire"] = StoneFamilies.Reaction,
        ["Chain"] = StoneFamilies.Reaction,
        ["Attack"] = StoneFamilies.Trigger,
        ["Shield"] = StoneFamilies.Defense,
        ["Key"] = StoneFamilies.Save,
        ["Echo"] = StoneFamilies.Reaction,
        ["Bomb"] = StoneFamilies.Reaction,
        ["Skip"] = StoneFamilies.Save,
    };

    /// <summary>The nine core line stones every line config must carry, including frozen v15.</summary>
    private static readonly string[] CoreLineStones = ["Gold", "Gem", "Mystery", "Wild", "Fire", "Chain", "Attack", "Shield", "Key"];

    static partial void ValidateLine(GameConfig config, Action<string, string> add)
    {
        var core = config.Core;
        if (core is null)
        {
            if (config.Line is not null || config.Tower is not null)
            {
                add("core", "The line and tower sections require a core section.");
            }

            return;
        }

        if (!CoreRules.All.Contains(core.Mode, StringComparer.Ordinal))
        {
            add("core.mode", "must be 'line' or 'sequence'.");
            return;
        }

        if (core.KnockCostTurns != 1)
        {
            add("core.knockCostTurns", "STRIKE consumes exactly one turn; must be 1.");
        }

        if (core.AutoKnockMs is < 100 or > 5000)
        {
            add("core.autoKnockMs", "must be between 100 and 5000 milliseconds.");
        }

        if (!core.IsLine)
        {
            if (config.Line is not null || config.Tower is not null)
            {
                add("core.mode", "A sequence core must not configure line or tower rules.");
            }

            return;
        }

        if (config.Line is not { } line)
        {
            add("line", "is required when core.mode is 'line'.");
            return;
        }

        if (config.Tower is not { } tower)
        {
            add("tower", "is required when core.mode is 'line'.");
        }

        if (config.Stoke is null)
        {
            add("stoke", "the attack side game reuses StokeMath; the Stoke bar is required in line mode.");
        }

        ValidateLineStones(config, add);
        ValidateLineRules(line, add);
        if (config.Tower is { } towerRules)
        {
            ValidateTower(towerRules, add);
        }
    }

    private static void ValidateLineStones(GameConfig config, Action<string, string> add)
    {
        var enabled = config.Stones.Where(s => s.Enabled).ToList();
        foreach (string id in CoreLineStones)
        {
            if (!enabled.Any(s => string.Equals(s.Id, id, StringComparison.Ordinal)))
            {
                add("stones", $"line mode requires the enabled stone '{id}'.");
            }
        }

        // The line stream is a weighted draw over the known line stones only; v15 enables nine, v16 enables twelve.
        foreach (var stone in enabled)
        {
            if (!LineStoneFamilies.TryGetValue(stone.Id, out string? family))
            {
                add("stones", $"line mode draws only from the line stones; '{stone.Id}' is not one.");
            }
            else if (!string.Equals(stone.Family, family, StringComparison.Ordinal))
            {
                add($"stones[{stone.Id}].family", $"must be '{family}'.");
            }
        }
    }

    private static void ValidateLineRules(LineRules line, Action<string, string> add)
    {
        if (line.Pips is < 2 or > 6)
        {
            add("line.pips", "must be between 2 and 6.");
        }

        if (line.Bets is { Count: > 0 } bets)
        {
            if (bets.Count > 6)
            {
                add("line.bets", "must list at most 6 bet levels.");
            }

            if (!bets.Contains(1))
            {
                add("line.bets", "must contain 1.");
            }

            if (bets.Max() > 10)
            {
                add("line.bets", "bet levels must be at most 10.");
            }

            for (int i = 0; i < bets.Count; i++)
            {
                if (bets[i] < 1)
                {
                    add($"line.bets[{i}]", "bet levels must be positive.");
                }

                if (i > 0 && bets[i] <= bets[i - 1])
                {
                    add($"line.bets[{i}]", "bet levels must be strictly ascending and distinct.");
                }
            }
        }

        if (line.BetGrowth && (line.Bets is null || line.Bets.Count == 0))
        {
            add("line.betGrowth", "requires line.bets to list the base levels.");
        }

        if (line.Effects is { } effects)
        {
            if (effects.EchoTargets is < 0 or > 10)
            {
                add("line.effects.echoTargets", "must be between 0 and 10.");
            }

            if (effects.BombTargets is < 0 or > 10)
            {
                add("line.effects.bombTargets", "must be between 0 and 10.");
            }

            if (effects.ChainTargets is < 0 or > 10)
            {
                add("line.effects.chainTargets", "must be between 0 and 10.");
            }

            if (effects.EchoShareBp is < 100 or > 10000 || effects.BombShareBp is < 100 or > 10000
                || effects.ChainShareBp is < 100 or > 10000 || effects.KeyBridgeShareBp is < 100 or > 10000)
            {
                add("line.effects", "shares must be between 100 and 10000 basis points.");
            }

            if (effects.GraceSaves is < 0 or > 5)
            {
                add("line.effects.graceSaves", "must be between 0 and 5.");
            }
        }

        var multiplier = line.Multiplier;
        if (multiplier.BaseBp is < 10000 or > 100000)
        {
            add("line.multiplier.baseBp", "must be between 10000 and 100000.");
        }

        if (multiplier.SqrtStepBp is < 0 or > 10000)
        {
            add("line.multiplier.sqrtStepBp", "must be between 0 and 10000.");
        }

        if (multiplier.CapBp < multiplier.BaseBp || multiplier.CapBp > 100000)
        {
            add("line.multiplier.capBp", "must be at least baseBp and at most 100000.");
        }

        if (line.Tokens.PerfectLineAt is < 2 or > 50 || line.Tokens.RevealsPerToken is < 2 or > 100)
        {
            add("line.tokens", "perfectLineAt must be 2-50 and revealsPerToken 2-100.");
        }

        if (line.Tokens.MaxPerKnock is < 0 or > 1)
        {
            add("line.tokens.maxPerKnock", "must be 0 or 1; a knock never mints more than one token.");
        }

        if (line.Shields.RevealsPerShield is < 2 or > 100)
        {
            add("line.shields.revealsPerShield", "must be between 2 and 100.");
        }

        if (line.Shields.MaxPerKnock is < 0 or > 1)
        {
            add("line.shields.maxPerKnock", "must be 0 or 1; a knock never grants more than one shield.");
        }

        if (line.Safety.MaxRewardEvents is < 1 or > 1000 || line.Safety.MaxCascadeTiles is < 1 or > 1000)
        {
            add("line.safety", "caps must be between 1 and 1000.");
        }

        var patterns = line.Patterns;
        if (patterns.ValueRuns.Count == 0)
        {
            add("line.patterns.valueRuns", "must not be empty.");
        }

        var seen = new HashSet<int>();
        for (int i = 0; i < patterns.ValueRuns.Count; i++)
        {
            var step = patterns.ValueRuns[i];
            if (step.Count is < 2 or > 50 || !seen.Add(step.Count))
            {
                add($"line.patterns.valueRuns[{i}].count", "must be unique and between 2 and 50.");
            }

            if (step.Coins is < 0 or > 1_000_000 || step.Gems is < 0 or > 1_000)
            {
                add($"line.patterns.valueRuns[{i}]", "rewards are out of range.");
            }
        }

        if (patterns.ReactionDuo.Amount <= 0 || !Economy.IsAllowed(patterns.ReactionDuo.RewardType, LedgerReasons.LinePattern, 1))
        {
            add("line.patterns.reactionDuo", "must be a positive reward in a currency the ledger allows for LinePattern.");
        }

        if (patterns.ArmedRunStreak is < 1 or > 100)
        {
            add("line.patterns.armedRunStreak", "must be between 1 and 100.");
        }

        if (patterns.ArmedDamageBp is < 10000 or > 100000)
        {
            add("line.patterns.armedDamageBp", "must be between 10000 and 100000.");
        }

        if (patterns.MysteryStreakBp is < 0 or > 10000)
        {
            add("line.patterns.mysteryStreakBp", "must be between 0 and 10000.");
        }

        if (patterns.MysteryCap is < 0 or > MaxRewardAmount)
        {
            add("line.patterns.mysteryCap", "is out of range.");
        }
    }

    private static void ValidateTower(TowerRules tower, Action<string, string> add)
    {
        if (tower.Levels is < 1 or > MaxLevels)
        {
            add("tower.levels", $"must be between 1 and {MaxLevels}.");
        }

        if (tower.Zones.Count != 5)
        {
            add("tower.zones", "must define exactly five zones.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        int visible = 0;
        for (int i = 0; i < tower.Zones.Count; i++)
        {
            var zone = tower.Zones[i];
            if (!IsId(zone.Id) || !ids.Add(zone.Id))
            {
                add($"tower.zones[{i}].id", "must be a unique identifier.");
            }

            if (string.IsNullOrWhiteSpace(zone.DisplayName))
            {
                add($"tower.zones[{i}].displayName", "must not be empty.");
            }

            visible += zone.AttackerVisible ? 1 : 0;
        }

        if (visible != 3)
        {
            add("tower.zones", "exactly three zones are visible to an attacker.");
        }

        if (tower.Upgrade.CoinsBase < 0 || tower.Upgrade.CoinsStep < 0 || tower.Upgrade.GemsBase < 0 || tower.Upgrade.GemsStep < 0)
        {
            add("tower.upgrade", "costs must not be negative.");
        }

        if (tower.ShieldSlotsBase < 0 || tower.ShieldSlotsPerLevel < 0)
        {
            add("tower.shieldSlots", "must not be negative.");
        }

        if (tower.TributeCapBase < 0 || tower.TributeCapPerLevel < 0 || tower.DailyGrant < 0)
        {
            add("tower.tribute", "tribute values must not be negative.");
        }

        if (tower.LootShareBp is < 0 or > 10000)
        {
            add("tower.lootShareBp", "must be between 0 and 10000.");
        }

        if (tower.DailyCap < 0 || tower.ProtectedFloor < 0)
        {
            add("tower.dailyCap", "must not be negative.");
        }
    }
}

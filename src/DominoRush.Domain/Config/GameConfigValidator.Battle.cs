namespace DominoRush.Domain;

/// <summary>Validation of the economy and battle sections (continuation spec 2-5).</summary>
public static partial class GameConfigValidator
{
    public const int MaxAttackMultiplierLimit = 20;

    public const int MaxStoredCharges = 20;

    public const int MaxShieldCap = 50;

    public const int BasisPoints = 10_000;

    private static void ValidateEconomy(GameConfig config, HashSet<string> rewardTypes, Action<string, string> add)
    {
        if (config.Economy is not { } economy)
        {
            return;
        }

        if (economy.LedgerRecentLimit is < 1 or > 1_000)
        {
            add("economy.ledgerRecentLimit", "must be between 1 and 1000.");
        }

        UniqueIds(economy.GemPacks.Select(p => p.Id), "economy.gemPacks", add);
        for (int i = 0; i < economy.GemPacks.Count; i++)
        {
            var pack = economy.GemPacks[i];
            string path = F($"economy.gemPacks[{i}]");
            if (!rewardTypes.Contains(Currencies.Gems) || (pack.Coins > 0 && !rewardTypes.Contains(Currencies.Coins)))
            {
                add(path, "needs the Coins and Gems reward types.");
            }

            if (pack.Gems is < 1 or > MaxRewardAmount || pack.Coins is < 0 or > MaxRewardAmount || pack.Turns is < 0 or > 10_000)
            {
                add(path, "needs 1 or more Gems and non-negative Coins and turns within limits.");
            }

            if (pack.Coins == 0 && pack.Turns == 0)
            {
                add(path, "must give Coins or turns.");
            }
        }
    }

    private static void ValidateBattle(GameConfig config, Action<string, string> add)
    {
        bool battleStones = config.Stones.Any(s => s.Enabled && (s.AbilityId == KnownAbilities.AttackCharge || s.AbilityId == KnownAbilities.ShieldGrant));
        if (config.Battle is not { } battle)
        {
            if (battleStones)
            {
                add("battle", "is required by the enabled ATTACK and SHIELD stones.");
            }

            return;
        }

        if (!config.RewardTypes.Any(r => r.Id == Currencies.Coins))
        {
            add("battle", "needs the Coins reward type: attacks, losses and overflows are paid in Coins.");
        }

        if (battle.MaxAttackCharges is < 1 or > MaxStoredCharges)
        {
            add("battle.maxAttackCharges", F($"must be between 1 and {MaxStoredCharges}."));
        }

        if (battle.LogSize is < 1 or > 200)
        {
            add("battle.logSize", "must be between 1 and 200.");
        }

        ValidateAttack(battle.Attack, add);
        ValidateShield(battle.Shield, add);

        var defender = battle.Defender;
        if (defender.LossPercentOfBase is < 0 or > 100 || defender.MaxLossPercentOfBalance is < 0 or > 100)
        {
            add("battle.defender", "loss percentages must be between 0 and 100.");
        }

        if (defender.DailyLossCap is < 0 or > MaxRewardAmount || defender.ProtectedCoinFloor is < 0 or > MaxRewardAmount)
        {
            add("battle.defender", "dailyLossCap and protectedCoinFloor must be non-negative amounts.");
        }

        var targeting = battle.Targeting;
        const int month = 31 * 24 * 3600;
        if (targeting.LevelRange is < 0 or > MaxLevels * 2 || targeting.CooldownSeconds is < 0 or > month || targeting.RevengeWindowSeconds is < 0 or > month)
        {
            add("battle.targeting", "levelRange, cooldownSeconds and revengeWindowSeconds must be within limits (at most 31 days).");
        }

        ValidateTiming(battle.Timing, add);

        var rivals = battle.Rivals;
        if (rivals.Names.Count is < 1 or > 20 || rivals.Names.Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 40) || rivals.Names.Distinct(StringComparer.Ordinal).Count() != rivals.Names.Count)
        {
            add("battle.rivals.names", "must list 1-20 distinct names of at most 40 characters.");
        }

        if (rivals.MaxShields < 0 || rivals.MaxShields > battle.Shield.Cap || rivals.MinCoins < 0 || rivals.MinCoins > rivals.MaxCoins || rivals.MaxCoins > MaxRewardAmount)
        {
            add("battle.rivals", "maxShields must be within the shield cap and 0 <= minCoins <= maxCoins.");
        }
    }

    private static void ValidateAttack(AttackRules attack, Action<string, string> add)
    {
        if (attack.MaxAttackMultiplier is < 1 or > MaxAttackMultiplierLimit)
        {
            add("battle.attack.maxAttackMultiplier", F($"must be between 1 and {MaxAttackMultiplierLimit}."));
        }

        ValidateSteps(attack.ByCount, "battle.attack.byCount", minAtLeast: 1, attack.MaxAttackMultiplier, required: true, add);
        ValidateSteps(attack.ByConsecutive, "battle.attack.byConsecutive", minAtLeast: 2, attack.MaxAttackMultiplier, required: false, add);

        var levels = attack.BaseRewardByLevel;
        if (levels.Count == 0 || levels[0].Level != 1)
        {
            add("battle.attack.baseRewardByLevel", "must start at level 1.");
        }

        for (int i = 0; i < levels.Count; i++)
        {
            string path = F($"battle.attack.baseRewardByLevel[{i}]");
            if (levels[i].Coins is < 1 or > MaxRewardAmount)
            {
                add(path, "coins must be a positive amount.");
            }

            if (i > 0 && (levels[i].Level <= levels[i - 1].Level || levels[i].Coins < levels[i - 1].Coins))
            {
                add(path, "levels must ascend and rewards must never decrease.");
            }
        }

        if (attack.BaseRewardPerLevelAbove is < 0 or > MaxRewardAmount)
        {
            add("battle.attack.baseRewardPerLevelAbove", "must be a non-negative amount.");
        }

        long highestBase = levels.Count > 0 ? levels.Max(l => l.Coins) : 0;
        if (attack.MaxRewardPerAttack < highestBase || attack.MaxRewardPerAttack > MaxRewardAmount)
        {
            add("battle.attack.maxRewardPerAttack", "must be at least the highest base reward.");
        }

        if (attack.ChargeOverflowCoins is < 0 or > MaxRewardAmount)
        {
            add("battle.attack.chargeOverflowCoins", "must be a non-negative amount.");
        }
    }

    private static void ValidateSteps(IReadOnlyList<AttackMultiplierStep> steps, string path, int minAtLeast, int max, bool required, Action<string, string> add)
    {
        if (required && steps.Count == 0)
        {
            add(path, "must not be empty.");
        }

        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.AtLeast < minAtLeast || step.AtLeast > 500 || step.Multiplier < 1 || step.Multiplier > max)
            {
                add(F($"{path}[{i}]"), F($"atLeast must be {minAtLeast}-500 and the multiplier 1 to maxAttackMultiplier."));
            }

            if (i > 0 && (step.AtLeast <= steps[i - 1].AtLeast || step.Multiplier < steps[i - 1].Multiplier))
            {
                add(F($"{path}[{i}]"), "atLeast must ascend and multipliers must never decrease.");
            }
        }
    }

    private static void ValidateShield(ShieldRules shield, Action<string, string> add)
    {
        if (shield.Cap is < 0 or > MaxShieldCap || shield.StartMax < 0 || shield.StartMax > shield.Cap)
        {
            add("battle.shield", F($"startMax must be between 0 and cap, and cap between 0 and {MaxShieldCap}."));
        }

        if (shield.PerStone is < 1 or > 10 || shield.ConsumedPerAttack is < 1 or > MaxShieldCap)
        {
            add("battle.shield", "perStone must be 1-10 and consumedPerAttack at least 1.");
        }

        if (shield.OverflowCoins is < 0 or > MaxRewardAmount)
        {
            add("battle.shield.overflowCoins", "must be a non-negative amount.");
        }

        if (shield.ReductionPerShieldBasisPoints is < 0 or > BasisPoints || shield.MinFactorBasisPoints is < 1 or > BasisPoints)
        {
            add("battle.shield", "reductionPerShieldBasisPoints must be 0-10000 and minFactorBasisPoints 1-10000.");
        }
    }

    private static void ValidateTiming(TimingRules timing, Action<string, string> add)
    {
        if (timing.DurationMs is < 1_000 or > 10_000)
        {
            add("battle.timing.durationMs", "must be between 1000 and 10000.");
        }

        if (timing.MinReactionMs < 50 || timing.MinReactionMs > timing.DurationMs / 2)
        {
            add("battle.timing.minReactionMs", "must be at least 50 and at most half the duration.");
        }

        if (timing.GraceMs is < 0 or > 60_000 || timing.ClockSlackMs is < 0 or > 2_000)
        {
            add("battle.timing", "graceMs must be 0-60000 and clockSlackMs 0-2000.");
        }

        if (timing.MinPeriodMs < 300 || timing.MaxPeriodMs < timing.MinPeriodMs || timing.MaxPeriodMs > 10_000)
        {
            add("battle.timing", "periods must satisfy 300 <= minPeriodMs <= maxPeriodMs <= 10000.");
        }

        var zones = timing.Zones;
        if (zones.Count is < 1 or > 5)
        {
            add("battle.timing.zones", "must have 1-5 zones.");
        }

        UniqueIds(zones.Select(z => z.Id), "battle.timing.zones", add);
        for (int i = 0; i < zones.Count; i++)
        {
            var zone = zones[i];
            string path = F($"battle.timing.zones[{i}]");
            if (zone.Id == TimingZones.Miss)
            {
                add(path, "MISS is the implicit zone outside all others.");
            }

            if (zone.HalfWidthBasisPoints is < 1 or > 5_000 || zone.BonusBasisPoints < BasisPoints || zone.BonusBasisPoints > 10 * BasisPoints)
            {
                add(path, "halfWidthBasisPoints must be 1-5000 and the bonus between x1 and x10 (a MISS still succeeds at x1).");
            }

            if (i > 0 && (zone.HalfWidthBasisPoints <= zones[i - 1].HalfWidthBasisPoints || zone.BonusBasisPoints > zones[i - 1].BonusBasisPoints))
            {
                add(path, "zones must widen and their bonus must never grow outward.");
            }
        }

        if (timing.SuspiciousPerfectRateBasisPoints is < 1 or > BasisPoints || timing.SuspiciousMinAttempts < 1)
        {
            add("battle.timing", "suspiciousPerfectRateBasisPoints must be 1-10000 and suspiciousMinAttempts at least 1.");
        }
    }
}

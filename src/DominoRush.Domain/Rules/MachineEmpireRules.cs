using System.Globalization;

namespace DominoRush.Domain;

/// <summary>
/// The gameplay bonuses of a player's permanent progress (continuation spec 8): Machine track effects plus Empire unlocks,
/// each clamped to a small hard bound, so no config or save can make them run away.
/// </summary>
public static class MetaEffects
{
    public const int MaxExtraChainReplays = 2;
    public const int MaxExtraLegacySlots = 2;
    public const int MaxRewardBonusBasisPoints = 5_000;
    public const int MaxDiscoveryLevels = 5;
    public const int MaxReactionBonusPercent = 50;

    /// <summary>Bound of a Machine Shield Capacity effect when the config has no battle section (no shields exist then).</summary>
    public const int MaxShieldCapacityWithoutBattle = 0;

    public static MetaBonuses Compute(PlayerState state, GameConfig config)
    {
        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        var reactions = new SortedDictionary<string, long>(StringComparer.Ordinal);
        void Add(string kind, long amount) => totals[kind] = totals.GetValueOrDefault(kind) + Math.Max(0, amount);

        foreach (var track in config.Machine?.Tracks ?? [])
        {
            Add(track.Effect.Kind, MachineMath.Effect(track.Effect, Math.Min(state.Machine.LevelOf(track.Id), track.MaxLevel)));
        }

        foreach (var building in config.Empire?.Buildings ?? [])
        {
            if (building.Unlock is not { } unlock || state.Empire.LevelOf(building.Id) < unlock.AtLevel)
            {
                continue;
            }

            if (unlock.Kind == MetaEffectKinds.ReactionBonus)
            {
                if (unlock.AbilityId is { } ability)
                {
                    reactions[ability] = reactions.GetValueOrDefault(ability) + Math.Max(0, unlock.Amount);
                }
            }
            else
            {
                Add(unlock.Kind, unlock.Amount);
            }
        }

        int shieldBound = config.Battle is { } battle ? Math.Max(0, battle.Shield.Cap - battle.Shield.StartMax) : MaxShieldCapacityWithoutBattle;
        return new MetaBonuses
        {
            RewardBonusBasisPoints = Clamp(totals, MetaEffectKinds.RewardBonusBasisPoints, MaxRewardBonusBasisPoints),
            ExtraChainReplays = Clamp(totals, MetaEffectKinds.ExtraChainReplays, MaxExtraChainReplays),
            DiscoveryLevels = Clamp(totals, MetaEffectKinds.DiscoveryLevels, MaxDiscoveryLevels),
            ExtraLegacySlots = Clamp(totals, MetaEffectKinds.ExtraLegacySlots, MaxExtraLegacySlots),
            ExtraShieldCapacity = Clamp(totals, MetaEffectKinds.ExtraShieldCapacity, shieldBound),
            ReactionBonuses = reactions
                .Where(r => r.Value > 0)
                .Select(r => new AbilityBonus(r.Key, (int)Math.Min(r.Value, MaxReactionBonusPercent)))
                .ToList(),
        };
    }

    private static int Clamp(Dictionary<string, long> totals, string kind, int bound) =>
        (int)Math.Clamp(totals.GetValueOrDefault(kind), 0, Math.Max(0, bound));
}

/// <summary>Integer-exact cost and effect formulas shared by the Machine, the Empire and the generator.</summary>
public static class MachineMath
{
    public const int OneX = 10_000;

    /// <summary>No cost ever exceeds this, however high a level or world goes (far below <see cref="long.MaxValue"/>).</summary>
    public const long MaxCost = 1_000_000_000_000_000;

    /// <summary>
    /// <c>round(baseCost x (growth / 10000)^level x multiplier / 10000)</c>, half away from zero, never above
    /// <see cref="MaxCost"/>. Decimal arithmetic is exact for the basis-point factors and identical on every machine.
    /// </summary>
    public static long Cost(long baseCost, int growthBasisPoints, int level, int multiplierBasisPoints = OneX)
    {
        decimal growth = growthBasisPoints / (decimal)OneX;
        decimal cost = Math.Max(0, baseCost) * (multiplierBasisPoints / (decimal)OneX);
        for (int i = 0; i < level; i++)
        {
            cost *= growth;
            if (cost >= MaxCost)
            {
                return MaxCost;
            }
        }

        return (long)Math.Min(MaxCost, Math.Round(cost, MidpointRounding.AwayFromZero));
    }

    /// <summary><c>min(cap, floor(maxValue x level / (level + halfLevel)))</c>: rises with every level, ever more slowly.</summary>
    public static int Effect(MachineEffectRule effect, int level)
    {
        if (level <= 0)
        {
            return 0;
        }

        long value = (long)effect.MaxValue * level / (level + (long)Math.Max(0, effect.HalfLevel));
        return (int)Math.Clamp(value, 0, Math.Max(0, effect.Cap));
    }
}

/// <summary>What a Machine upgrade did.</summary>
public sealed record MachineUpgradeOutcome(string TrackId, int LevelAfter, long Cost, int CapacityGained);

/// <summary>Domino Machine upgrades (continuation spec 8.1).</summary>
public static class MachineUpgrades
{
    /// <summary>The Coins to go from <paramref name="level"/> to the next level, or null at the maximum.</summary>
    public static long? NextCost(MachineTrackRule track, int level) =>
        level >= track.MaxLevel ? null : MachineMath.Cost(track.BaseCost, track.GrowthBasisPoints, level);

    /// <summary>Extra turn capacity the next Capacity level adds now: the curve's step, never above turns.maxCapacity when it is set.</summary>
    public static int CapacityStep(MachineTrackRule track, int level, int capacity, GameConfig config)
    {
        int room = config.Turns.MaxCapacity is int maximum ? maximum - capacity : int.MaxValue;
        return Math.Max(0, Math.Min(MachineMath.Effect(track.Effect, level + 1) - MachineMath.Effect(track.Effect, level), room));
    }

    /// <summary>
    /// Checks the track, the level, the turn capacity room and the Coins, then debits the cost through the ledger and raises
    /// the level. A Capacity upgrade settles regeneration first and raises capacity without filling the new room.
    /// A rejection changes nothing.
    /// </summary>
    public static GameResult<(PlayerState State, MachineUpgradeOutcome Outcome)> Apply(PlayerState state, GameConfig config, string trackId, string idempotencyKey, DateTimeOffset now)
    {
        if (config.Machine is not { } machine)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "The active configuration has no Domino Machine.");
        }

        if (machine.FindTrack(trackId) is not { } track)
        {
            return new GameError(GameErrorCode.ValidationFailed, "Unknown Machine track.");
        }

        int level = state.Machine.LevelOf(track.Id);
        if (NextCost(track, level) is not { } cost)
        {
            return new GameError(GameErrorCode.LimitReached, Text($"{track.DisplayName} is already at its maximum level {track.MaxLevel}."), new Dictionary<string, object?>
            {
                ["level"] = level,
                ["maxLevel"] = track.MaxLevel,
            });
        }

        var wallet = state.TurnWallet;
        int capacityStep = 0;
        if (track.Effect.Kind == MetaEffectKinds.TurnCapacity)
        {
            wallet = TurnMath.Regenerate(wallet, now);
            capacityStep = CapacityStep(track, level, wallet.Capacity, config);
            if (capacityStep == 0)
            {
                string capacityMessage = config.Turns.MaxCapacity is int max
                    ? $"Turn capacity is already at the maximum of {max}."
                    : "Turn capacity is unbounded.";
                return new GameError(GameErrorCode.LimitReached, capacityMessage, new Dictionary<string, object?>
                {
                    ["capacity"] = wallet.Capacity,
                    ["maxCapacity"] = config.Turns.MaxCapacity,
                });
            }
        }

        var paid = Economy.Apply(
            state,
            [new CurrencyChange(Currencies.Coins, -cost, LedgerReasons.MachineUpgrade, track.Id)],
            idempotencyKey,
            now,
            config.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
        if (!paid.IsSuccess)
        {
            return paid.Error;
        }

        var next = paid.Value with
        {
            Machine = paid.Value.Machine.WithLevel(track.Id, level + 1),
            TurnWallet = capacityStep > 0 ? wallet with { Capacity = wallet.Capacity + capacityStep } : paid.Value.TurnWallet,
        };
        return GameResult<(PlayerState, MachineUpgradeOutcome)>.Ok((next, new MachineUpgradeOutcome(track.Id, level + 1, cost, capacityStep)));
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A world of the Empire: hand-made (a configured tier) or generated.</summary>
/// <param name="LevelCap">The level every building of the world must reach to complete its tier.</param>
public sealed record EmpireWorld(
    int Index,
    string Id,
    string DisplayName,
    string ThemeId,
    string PaletteVariant,
    bool Generated,
    int LevelCap,
    int CostMultiplierBasisPoints,
    IReadOnlyList<WorldBuilding> Buildings)
{
    public WorldBuilding? Find(string buildingId) =>
        Buildings.FirstOrDefault(b => string.Equals(b.BuildingId, buildingId, StringComparison.Ordinal));
}

/// <param name="TargetLevel">The next target of this building: the level that completes the tier.</param>
public sealed record WorldBuilding(string BuildingId, string VariantId, int TargetLevel);

/// <summary>What an Empire build did.</summary>
public sealed record EmpireBuildOutcome(string BuildingId, int LevelAfter, long Cost, bool Prestiged, int TierAfter);

/// <summary>Domino Empire worlds, builds and prestige (continuation spec 8.2, 9).</summary>
public static class EmpireRulesEngine
{
    /// <summary>The player's generator seed: a stable hash of the player id, so every player gets their own worlds.</summary>
    public static long SeedOf(string playerId) => (long)ProgressionGenerator.Hash("empire|" + playerId);

    /// <summary>World <paramref name="index"/>: the hand-made tier, then generated worlds; null when none is left.</summary>
    public static EmpireWorld? World(GameConfig config, int index, int playerLevel, long seed)
    {
        if (config.Empire is not { } empire || index < 0)
        {
            return null;
        }

        if (index < empire.Tiers.Count)
        {
            var tier = empire.Tiers[index];
            return new EmpireWorld(
                index,
                tier.Id,
                tier.DisplayName,
                tier.ThemeId,
                tier.PaletteVariant,
                false,
                tier.LevelCap,
                tier.CostMultiplierBasisPoints,
                tier.Buildings.Select(b => new WorldBuilding(b, tier.BuildingVariant, tier.LevelCap)).ToList());
        }

        return config.Generator is { } generator
            ? ProgressionGenerator.Generate(generator, empire.Buildings.Select(b => b.Id).ToList(), playerLevel, index, seed)
            : null;
    }

    public static EmpireWorld? Current(PlayerState state, GameConfig config) =>
        World(config, state.Empire.WorldIndex, Math.Max(config.Progression.StartingLevel, state.Empire.WorldPlayerLevel), SeedOf(state.PlayerId));

    /// <summary>Every building of the world reached its cap.</summary>
    public static bool IsComplete(EmpireState empire, EmpireWorld world) =>
        world.Buildings.All(b => empire.LevelOf(b.BuildingId) >= world.LevelCap);

    public static long? NextCost(EmpireBuildingRule building, int level, EmpireWorld world) =>
        world.Find(building.Id) is null || level >= world.LevelCap
            ? null
            : MachineMath.Cost(building.BaseCost, building.GrowthBasisPoints, level, world.CostMultiplierBasisPoints);

    /// <summary>
    /// Raises one building by a level for its Coin cost. When the build completes the tier and a next world exists, the
    /// Empire moves to it at once (automatic prestige): levels are kept and the next tier raises the cap.
    /// </summary>
    public static GameResult<(PlayerState State, EmpireBuildOutcome Outcome)> Build(PlayerState state, GameConfig config, string buildingId, string idempotencyKey, DateTimeOffset now)
    {
        if (config.Empire is not { } empire)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "The active configuration has no Domino Empire.");
        }

        if (empire.FindBuilding(buildingId) is not { } building)
        {
            return new GameError(GameErrorCode.ValidationFailed, "Unknown Empire building.");
        }

        if (Current(state, config) is not { } world)
        {
            return new GameError(GameErrorCode.LimitReached, "The Empire is complete.");
        }

        if (world.Find(building.Id) is null)
        {
            return new GameError(GameErrorCode.NotReady, $"{building.DisplayName} opens in a later Empire tier.");
        }

        int level = state.Empire.LevelOf(building.Id);
        if (NextCost(building, level, world) is not { } cost)
        {
            return new GameError(GameErrorCode.LimitReached, string.Create(CultureInfo.InvariantCulture, $"{building.DisplayName} is at this tier's level cap of {world.LevelCap}."), new Dictionary<string, object?>
            {
                ["level"] = level,
                ["levelCap"] = world.LevelCap,
            });
        }

        var paid = Economy.Apply(
            state,
            [new CurrencyChange(Currencies.Coins, -cost, LedgerReasons.EmpireBuild, building.Id)],
            idempotencyKey,
            now,
            config.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
        if (!paid.IsSuccess)
        {
            return paid.Error;
        }

        var empireState = paid.Value.Empire.WithLevel(building.Id, level + 1);
        bool prestiged = false;
        if (IsComplete(empireState, world)
            && World(config, world.Index + 1, Math.Max(config.Progression.StartingLevel, state.Progression.Level), SeedOf(state.PlayerId)) is not null)
        {
            empireState = empireState with
            {
                PrestigeTier = empireState.PrestigeTier + 1,
                WorldIndex = world.Index + 1,
                WorldPlayerLevel = Math.Max(config.Progression.StartingLevel, state.Progression.Level),
            };
            prestiged = true;
        }

        return GameResult<(PlayerState, EmpireBuildOutcome)>.Ok((paid.Value with { Empire = empireState }, new EmpireBuildOutcome(building.Id, level + 1, cost, prestiged, empireState.PrestigeTier)));
    }

    /// <summary>The layers a building at <paramref name="level"/> shows, in drawing order.</summary>
    public static IReadOnlyList<string> Layers(EmpireRules empire, int level) =>
        empire.Layers.Where(l => level >= l.AtLevel).OrderBy(l => l.AtLevel).Select(l => l.Id).ToList();
}

using System.Globalization;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>The Machine screen: every track with its level, the next cost and the bonus now and after the next level.</summary>
/// <param name="Power">Machine Power: the sum of all track levels.</param>
/// <param name="Bonuses">The bonuses the core applies now (Machine and Empire together, clamped).</param>
public sealed record MachineView(int Power, IReadOnlyList<MachineTrackView> Tracks, MetaBonuses Bonuses);

/// <param name="EffectKind">One of <see cref="MetaEffectKinds"/>; the client words the bonus from it.</param>
/// <param name="BonusNext">The bonus after the next level; null at the maximum level.</param>
/// <param name="Blocked">Why the track cannot be upgraded at any price: "MaxLevel" or "MaxCapacity"; null otherwise.</param>
public sealed record MachineTrackView(
    string Id,
    string DisplayName,
    string EffectKind,
    int Level,
    int MaxLevel,
    long? NextCost,
    int BonusNow,
    int? BonusNext,
    bool Affordable,
    string? Blocked);

/// <summary>The Empire screen: the tier, its world, every building and a preview of the next world.</summary>
/// <param name="Tier">0-based prestige tier; <see cref="TierName"/> is its display form (Empire I, II, ...).</param>
/// <param name="TotalLevels">Empire Prestige: the sum of all building levels.</param>
/// <param name="Complete">Every world is finished and no further world exists (only without a generator).</param>
public sealed record EmpireView(
    int Tier,
    string TierName,
    int TotalLevels,
    bool Complete,
    EmpireWorldView World,
    EmpireWorldView? NextWorld,
    IReadOnlyList<EmpireBuildingView> Buildings,
    IReadOnlyList<string> LayerOrder);

public sealed record EmpireWorldView(
    int Index,
    string Id,
    string DisplayName,
    string ThemeId,
    string PaletteVariant,
    bool Generated,
    int LevelCap,
    int CostMultiplierBasisPoints);

/// <param name="InTier">The building is part of the current tier; otherwise it opens in a later one.</param>
/// <param name="MaxLevel">The current tier's level cap.</param>
/// <param name="Layers">The visual layers the building shows at its level, in drawing order.</param>
public sealed record EmpireBuildingView(
    string Id,
    string DisplayName,
    string VariantId,
    int Level,
    int MaxLevel,
    bool InTier,
    long? NextCost,
    IReadOnlyList<string> Layers,
    string? UnlockText,
    bool UnlockActive,
    bool Affordable);

public sealed record MachineUpgradeResponse(
    long Revision,
    string TrackId,
    int Level,
    long CoinsSpent,
    int CapacityGained,
    IReadOnlyList<RewardAmount> Wallet,
    TurnWalletView TurnWallet,
    MachineView Machine);

/// <param name="Prestiged">This build completed the tier and the Empire moved to the next world.</param>
public sealed record EmpireBuildResponse(
    long Revision,
    string BuildingId,
    int Level,
    long CoinsSpent,
    bool Prestiged,
    int Tier,
    IReadOnlyList<RewardAmount> Wallet,
    EmpireView Empire);

public static class MachineViews
{
    public static MachineView? Build(PlayerState state, GameConfig active)
    {
        if (active.Machine is not { } machine)
        {
            return null;
        }

        long coins = state.Balance(Currencies.Coins);
        var tracks = machine.Tracks.Select(track =>
        {
            int level = Math.Min(state.Machine.LevelOf(track.Id), track.MaxLevel);
            long? cost = MachineUpgrades.NextCost(track, level);
            string? blocked = cost is null ? "MaxLevel"
                : track.Effect.Kind == MetaEffectKinds.TurnCapacity && MachineUpgrades.CapacityStep(track, level, state.TurnWallet.Capacity, active) == 0 ? "MaxCapacity"
                : null;
            return new MachineTrackView(
                track.Id,
                track.DisplayName,
                track.Effect.Kind,
                level,
                track.MaxLevel,
                cost,
                MachineMath.Effect(track.Effect, level),
                cost is null ? null : MachineMath.Effect(track.Effect, level + 1),
                blocked is null && cost is { } price && coins >= price,
                blocked);
        }).ToList();
        return new MachineView(tracks.Sum(t => t.Level), tracks, MetaEffects.Compute(state, active));
    }
}

public static class EmpireViews
{
    public static EmpireView? Build(PlayerState state, GameConfig active)
    {
        if (active.Empire is not { } empire)
        {
            return null;
        }

        long seed = EmpireRulesEngine.SeedOf(state.PlayerId);
        int level = Math.Max(active.Progression.StartingLevel, state.Progression.Level);

        // A config without the player's world (a generator switched off) shows its last tier.
        var world = EmpireRulesEngine.Current(state, active)
            ?? EmpireRulesEngine.World(active, empire.Tiers.Count - 1, level, seed);
        if (world is null)
        {
            return null;
        }

        var next = EmpireRulesEngine.World(active, world.Index + 1, level, seed);
        long coins = state.Balance(Currencies.Coins);
        var buildings = empire.Buildings.Select(b =>
        {
            int buildingLevel = state.Empire.LevelOf(b.Id);
            var placed = world.Find(b.Id);
            long? cost = EmpireRulesEngine.NextCost(b, buildingLevel, world);
            return new EmpireBuildingView(
                b.Id,
                b.DisplayName,
                placed?.VariantId ?? "classic",
                buildingLevel,
                world.LevelCap,
                placed is not null,
                cost,
                EmpireRulesEngine.Layers(empire, buildingLevel),
                b.Unlock is { } unlock ? UnlockText(active, unlock) : null,
                b.Unlock is { } reached && buildingLevel >= reached.AtLevel,
                cost is { } price && coins >= price);
        }).ToList();

        return new EmpireView(
            state.Empire.PrestigeTier,
            TierName(state.Empire.PrestigeTier),
            state.Empire.Buildings.Sum(b => b.Level),
            next is null && EmpireRulesEngine.IsComplete(state.Empire, world),
            ToView(world),
            next is null ? null : ToView(next),
            buildings,
            empire.Layers.OrderBy(l => l.AtLevel).Select(l => l.Id).ToList());
    }

    /// <summary>"Empire I", "Empire II", ... in Roman numerals (tiers above 3999 in digits).</summary>
    public static string TierName(int tier)
    {
        int n = tier + 1;
        if (n is < 1 or > 3999)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Empire {n}");
        }

        (int Value, string Numeral)[] numerals = [(1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")];
        var text = new System.Text.StringBuilder("Empire ");
        foreach (var (value, numeral) in numerals)
        {
            while (n >= value)
            {
                text.Append(numeral);
                n -= value;
            }
        }

        return text.ToString();
    }

    public static string UnlockText(GameConfig config, EmpireUnlockRule unlock)
    {
        string effect = unlock.Kind switch
        {
            MetaEffectKinds.ReactionBonus => $"+{unlock.Amount}% {AbilityName(unlock.AbilityId)}",
            MetaEffectKinds.ExtraChainReplays => "+" + Plural(unlock.Amount, "Chain replay"),
            MetaEffectKinds.ExtraLegacySlots => "+" + Plural(unlock.Amount, "Legacy slot"),
            MetaEffectKinds.DiscoveryLevels => $"stones unlock {Plural(unlock.Amount, "level")} earlier",
            MetaEffectKinds.ExtraShieldCapacity => "+" + Plural(unlock.Amount, "shield slot"),
            MetaEffectKinds.RewardBonusBasisPoints => $"+{(unlock.Amount / 100m).ToString("0.##", CultureInfo.InvariantCulture)}% TOPPLE Coins",
            _ => unlock.Kind,
        };
        return string.Create(CultureInfo.InvariantCulture, $"Level {unlock.AtLevel}: {effect}");
    }

    private static string Plural(int amount, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{amount} {noun}{(amount == 1 ? string.Empty : "s")}");

    private static string AbilityName(string? abilityId) => abilityId switch
    {
        KnownAbilities.LightningStrike => "Lightning strikes",
        KnownAbilities.FireBurst => "Fire bursts",
        KnownAbilities.MagnetPull => "Magnet pulls",
        KnownAbilities.ChainReplay => "Chain replays",
        _ => abilityId ?? "reactions",
    };

    private static EmpireWorldView ToView(EmpireWorld world) =>
        new(world.Index, world.Id, world.DisplayName, world.ThemeId, world.PaletteVariant, world.Generated, world.LevelCap, world.CostMultiplierBasisPoints);
}

/// <summary>Domino Machine upgrades and Empire builds (continuation spec 8, 9): Coins through the ledger, nothing else.</summary>
public sealed class MachineEmpireFeature(GameContext context)
{
    public const string UpgradeOperation = "machine-upgrade";
    public const string BuildOperation = "empire-build";

    public GameContext Context { get; } = context;

    public Task<GameResult<MachineUpgradeResponse>> UpgradeAsync(string playerId, string idempotencyKey, long expectedRevision, string trackId, CancellationToken cancellationToken) =>
        MetaMutation.ExecuteAsync(
            Context,
            playerId,
            idempotencyKey,
            expectedRevision,
            UpgradeOperation,
            MetaFingerprint.Of(UpgradeOperation, expectedRevision, trackId),
            input => Upgrade(input, trackId),
            cancellationToken);

    public Task<GameResult<EmpireBuildResponse>> BuildAsync(string playerId, string idempotencyKey, long expectedRevision, string buildingId, CancellationToken cancellationToken) =>
        MetaMutation.ExecuteAsync(
            Context,
            playerId,
            idempotencyKey,
            expectedRevision,
            BuildOperation,
            MetaFingerprint.Of(BuildOperation, expectedRevision, buildingId),
            input => Build(input, buildingId),
            cancellationToken);

    public Task<GameResult<MachineView>> MachineAsync(string playerId, CancellationToken cancellationToken) =>
        ReadAsync(playerId, input => MachineViews.Build(input.State, input.Active), "The active configuration has no Domino Machine.", cancellationToken);

    public Task<GameResult<EmpireView>> EmpireAsync(string playerId, CancellationToken cancellationToken) =>
        ReadAsync(playerId, input => EmpireViews.Build(input.State, input.Active), "The active configuration has no Domino Empire.", cancellationToken);

    public static GameResult<MetaChange<MachineUpgradeResponse>> Upgrade(MetaInput input, string trackId)
    {
        var result = MachineUpgrades.Apply(input.State, input.Active, trackId, input.IdempotencyKey, input.Now);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        var (state, outcome) = result.Value;
        var response = new MachineUpgradeResponse(
            input.NextRevision,
            outcome.TrackId,
            outcome.LevelAfter,
            outcome.Cost,
            outcome.CapacityGained,
            state.Wallet,
            ViewMapper.ToView(TurnMath.Regenerate(state.TurnWallet, input.Now)),
            MachineViews.Build(state, input.Active)!);
        return GameResult<MetaChange<MachineUpgradeResponse>>.Ok(new MetaChange<MachineUpgradeResponse>(state, response));
    }

    public static GameResult<MetaChange<EmpireBuildResponse>> Build(MetaInput input, string buildingId)
    {
        var result = EmpireRulesEngine.Build(input.State, input.Active, buildingId, input.IdempotencyKey, input.Now);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        var (state, outcome) = result.Value;
        var response = new EmpireBuildResponse(
            input.NextRevision,
            outcome.BuildingId,
            outcome.LevelAfter,
            outcome.Cost,
            outcome.Prestiged,
            outcome.TierAfter,
            state.Wallet,
            EmpireViews.Build(state, input.Active)!);
        return GameResult<MetaChange<EmpireBuildResponse>>.Ok(new MetaChange<EmpireBuildResponse>(state, response));
    }

    private async Task<GameResult<T>> ReadAsync<T>(string playerId, Func<MetaInput, T?> read, string unavailable, CancellationToken cancellationToken)
        where T : class
    {
        var result = await MetaRead.ExecuteAsync(Context, playerId, read, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        return result.Value is { } view ? GameResult<T>.Ok(view) : new GameError(GameErrorCode.FeatureUnavailable, unavailable);
    }
}

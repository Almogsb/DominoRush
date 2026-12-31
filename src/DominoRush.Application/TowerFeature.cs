using System.Globalization;
using DominoRush.Domain;

namespace DominoRush.Application;

/// <summary>An owner action on one tower zone (upgrade, repair) or on the whole tower (collect).</summary>
public sealed record TowerCommand(string IdempotencyKey, long ExpectedRevision, string ZoneId);

public sealed record TowerZoneView(
    string ZoneId,
    string DisplayName,
    bool AttackerVisible,
    int Level,
    int MaxLevel,
    long Tribute,
    long TributeCap,
    int Shields,
    int MaxShields,
    long UpgradeCoins,
    long UpgradeGems,
    bool CanUpgrade,
    long RepairCoins,
    bool CanRepair);

public sealed record TowerView(string Skin, long Upgrades, IReadOnlyList<TowerZoneView> Zones);

public sealed record TowerResponse(long Revision, TowerView Tower, IReadOnlyList<RewardAmount> Wallet);

public static class TowerViews
{
    public static TowerView Build(PlayerState state, GameConfig active)
    {
        var rules = active.Tower;
        var tower = state.Tower;
        if (rules is null || tower is null)
        {
            return new TowerView("default", 0, []);
        }

        var zones = tower.Zones.Select(zone =>
        {
            var definition = rules.Zones.FirstOrDefault(d => d.Id == zone.ZoneId);
            long upgradeCoins = rules.Upgrade.CoinsAt(zone.Level);
            long upgradeGems = rules.Upgrade.GemsAt(zone.Level);
            return new TowerZoneView(
                zone.ZoneId,
                definition?.DisplayName ?? zone.ZoneId,
                definition?.AttackerVisible ?? false,
                zone.Level,
                rules.Levels,
                zone.Tribute,
                rules.TributeCapAt(zone.Level),
                zone.Shields,
                zone.MaxShields,
                upgradeCoins,
                upgradeGems,
                zone.Level < rules.Levels && state.Balance(Currencies.Coins) >= upgradeCoins && state.Balance(Currencies.Gems) >= upgradeGems,
                RepairCoins(rules, zone),
                zone.Shields < zone.MaxShields);
        }).ToList();
        return new TowerView(tower.Skin, tower.Upgrades, zones);
    }

    public static long RepairCoins(TowerRules rules, TowerZoneState zone) =>
        Math.Max(1, rules.Upgrade.CoinsAt(zone.Level) / 2);
}

/// <summary>
/// The owner's tower (Domino Rush 2.0): upgrade a zone, repair it (restores shrine and tribute room) or collect its
/// tribute. Every action is idempotent, revision checked and applied through the ledger. Attackers loot tribute only.
/// </summary>
public sealed class TowerFeature(GameContext context)
{
    public const string UpgradeOperation = "tower-upgrade";
    public const string RepairOperation = "tower-repair";
    public const string CollectOperation = "tower-collect";

    public Task<GameResult<TowerResponse>> UpgradeAsync(string playerId, TowerCommand command, CancellationToken cancellationToken) =>
        RunAsync(playerId, command, UpgradeOperation, (input, zone) => Upgrade(input, zone), cancellationToken);

    public Task<GameResult<TowerResponse>> RepairAsync(string playerId, TowerCommand command, CancellationToken cancellationToken) =>
        RunAsync(playerId, command, RepairOperation, (input, zone) => Repair(input, zone), cancellationToken);

    public Task<GameResult<TowerResponse>> CollectAsync(string playerId, string idempotencyKey, long expectedRevision, CancellationToken cancellationToken) =>
        RunAsync(playerId, new TowerCommand(idempotencyKey, expectedRevision, string.Empty), CollectOperation, (input, _) => Collect(input), cancellationToken);

    public Task<GameResult<TowerView>> ReadAsync(string playerId, CancellationToken cancellationToken) =>
        MetaRead.ExecuteAsync(context, playerId, input => TowerViews.Build(input.State, input.Active), cancellationToken);

    private Task<GameResult<TowerResponse>> RunAsync(
        string playerId,
        TowerCommand command,
        string operation,
        Func<MetaInput, string, GameResult<MetaChange<TowerResponse>>> apply,
        CancellationToken cancellationToken)
    {
        if (operation != CollectOperation && !RequestValidation.IsValidEntityId(command.ZoneId))
        {
            return Task.FromResult(GameResult<TowerResponse>.Fail(GameErrors.Validation("zoneId has an invalid format.")));
        }

        return MetaMutation.ExecuteAsync(
            context,
            playerId,
            command.IdempotencyKey,
            command.ExpectedRevision,
            operation,
            MetaFingerprint.Of(operation, command.ExpectedRevision, command.ZoneId),
            input => apply(input, command.ZoneId),
            cancellationToken);
    }

    /// <summary>One zone, or the failure the intent deserves.</summary>
    private static GameResult<(TowerState Tower, TowerZoneState Zone, TowerRules Rules)> ZoneOf(MetaInput input, string zoneId)
    {
        if (input.Active.Tower is not { } rules)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "The active configuration has no tower.");
        }

        var tower = input.State.Tower;
        if (tower is null)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "The player has no tower yet.");
        }

        var zone = tower.Zone(zoneId);
        if (zone is null)
        {
            return GameErrors.Validation("Unknown tower zone.");
        }

        return GameResult<(TowerState, TowerZoneState, TowerRules)>.Ok((tower, zone, rules));
    }

    public static GameResult<MetaChange<TowerResponse>> Upgrade(MetaInput input, string zoneId)
    {
        var found = ZoneOf(input, zoneId);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (_, zone, rules) = found.Value;
        if (zone.Level >= rules.Levels)
        {
            return new GameError(GameErrorCode.LimitReached, "This zone is already at its highest level.");
        }

        long coins = rules.Upgrade.CoinsAt(zone.Level);
        long gems = rules.Upgrade.GemsAt(zone.Level);
        var changes = new List<CurrencyChange>();
        if (coins > 0)
        {
            changes.Add(new CurrencyChange(Currencies.Coins, -coins, LedgerReasons.TowerSpend, zone.ZoneId));
        }

        if (gems > 0)
        {
            changes.Add(new CurrencyChange(Currencies.Gems, -gems, LedgerReasons.TowerSpend, zone.ZoneId));
        }

        var paid = Apply(input, changes);
        if (!paid.IsSuccess)
        {
            return paid.Error;
        }

        int level = zone.Level + 1;
        int shieldSlots = rules.ShieldSlotsAt(level);
        var paidTower = paid.Value.Tower!;
        var paidZone = paidTower.Zone(zoneId)!;
        var upgraded = paidZone with { Level = level, MaxShields = shieldSlots, Shields = shieldSlots };
        var next = paid.Value with
        {
            Tower = paidTower.WithZone(upgraded) with { Upgrades = paidTower.Upgrades + 1, UpdatedAt = input.Now },
        };
        return Response(input, next);
    }

    public static GameResult<MetaChange<TowerResponse>> Repair(MetaInput input, string zoneId)
    {
        var found = ZoneOf(input, zoneId);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (_, zone, rules) = found.Value;
        if (zone.Shields >= zone.MaxShields)
        {
            return new GameError(GameErrorCode.NotReady, "This zone needs no repair.");
        }

        long coins = TowerViews.RepairCoins(rules, zone);
        var paid = Apply(input, coins > 0 ? [new CurrencyChange(Currencies.Coins, -coins, LedgerReasons.TowerSpend, zone.ZoneId)] : []);
        if (!paid.IsSuccess)
        {
            return paid.Error;
        }

        var paidTower = paid.Value.Tower!;
        var paidZone = paidTower.Zone(zoneId)!;
        var repaired = paidZone with
        {
            Shields = paidZone.MaxShields,
            Tribute = Math.Min(paidZone.Tribute, rules.TributeCapAt(paidZone.Level)),
        };
        var next = paid.Value with
        {
            Tower = paidTower.WithZone(repaired) with { UpdatedAt = input.Now },
            Battle = paid.Value.Battle with { Shields = Math.Max(paid.Value.Battle.Shields, paidTower.MaxShields) },
        };
        return Response(input, next);
    }

    public static GameResult<MetaChange<TowerResponse>> Collect(MetaInput input)
    {
        if (input.State.Tower is not { } tower)
        {
            return new GameError(GameErrorCode.FeatureUnavailable, "The player has no tower yet.");
        }

        var granted = input.Active.Tower is { } rules ? WithDailyGrant(tower, rules, input.Now) : tower;
        long tribute = granted.Zones.Sum(z => z.Tribute);
        if (tribute <= 0)
        {
            return new GameError(GameErrorCode.NotReady, "The tower holds no tribute to collect.");
        }

        var state = input.State with { Tower = granted };
        var paid = Economy.Apply(state, [new CurrencyChange(Currencies.Coins, tribute, LedgerReasons.Tower, "tower")], input.IdempotencyKey, input.Now, input.Active.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
        if (!paid.IsSuccess)
        {
            return paid.Error;
        }

        var next = paid.Value with
        {
            Tower = granted with
            {
                Zones = granted.Zones.Select(z => z with { Tribute = 0 }).ToList(),
                UpdatedAt = input.Now,
            },
        };
        return Response(input, next);
    }

    /// <summary>Applies the daily tribute grant once per UTC day, then the intent's own changes.</summary>
    public static TowerState WithDailyGrant(TowerState tower, TowerRules rules, DateTimeOffset now)
    {
        string day = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (string.Equals(tower.LastGrantDay, day, StringComparison.Ordinal) || rules.DailyGrant <= 0)
        {
            return tower;
        }

        return tower with
        {
            Zones = tower.Zones
                .Select(z => z with { Tribute = Math.Min(rules.TributeCapAt(z.Level), z.Tribute + rules.DailyGrant) })
                .ToList(),
            LastGrantDay = day,
        };
    }

    private static GameResult<PlayerState> Apply(MetaInput input, IReadOnlyList<CurrencyChange> changes)
    {
        var state = input.State;
        if (input.Active.Tower is { } rules && state.Tower is { } tower)
        {
            state = state with { Tower = WithDailyGrant(tower, rules, input.Now) };
        }

        return changes.Count == 0
            ? GameResult<PlayerState>.Ok(state)
            : Economy.Apply(state, changes, input.IdempotencyKey, input.Now, input.Active.Economy?.LedgerRecentLimit ?? Economy.DefaultRecentLimit);
    }

    private static GameResult<MetaChange<TowerResponse>> Response(MetaInput input, PlayerState state) =>
        GameResult<MetaChange<TowerResponse>>.Ok(new MetaChange<TowerResponse>(
            state,
            new TowerResponse(input.NextRevision, TowerViews.Build(state, input.Active), state.Wallet)));
}

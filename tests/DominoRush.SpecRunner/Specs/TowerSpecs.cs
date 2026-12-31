using DominoRush.Application;
using DominoRush.Domain;

namespace DominoRush.SpecRunner;

/// <summary>The owner's tower: upgrade, repair and collect, with the daily tribute grant.</summary>
internal static class TowerSpecs
{
    [Spec("TWR-01", "A tower zone upgrades for Coins and Gems, repairs its shields and collects tribute once; every action is idempotent and revision checked")]
    public static async Task TowerActions()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("knock"), world.State().Revision), CancellationToken.None), "the first knock creates the tower");
        Check.True(world.State().Tower is not null, "the tower exists after the first knock");

        var funded = Economy.Apply(
            world.State(),
            [new CurrencyChange("Coins", 1000, LedgerReasons.Line, "seed"), new CurrencyChange("Gems", 10, LedgerReasons.Line, "seed")],
            world.NextKey("grant"), world.Clock.UtcNow, 50);
        var fundedState = Check.Ok(funded, "fund the test wallet through the ledger");
        var document = world.Document();
        await world.Host.FileRepository!.SaveAsync(document with { State = fundedState }, document.State.Revision, CancellationToken.None);

        long revision = world.State().Revision;
        long coinsBeforeUpgrade = world.State().Balance("Coins");
        long gemsBeforeUpgrade = world.State().Balance("Gems");
        string upgradeKey = world.NextKey("upgrade");
        var upgraded = Check.Ok(await world.Host.Tower.UpgradeAsync(world.PlayerId, new TowerCommand(upgradeKey, revision, "Base"), CancellationToken.None), "upgrade");
        Check.Equal(revision + 1, upgraded.Revision, "the upgrade commits one revision");
        var baseZone = upgraded.Tower.Zones.Single(z => z.ZoneId == "Base");
        Check.Equal(2, baseZone.Level, "the zone is level 2");
        Check.Equal(2, baseZone.MaxShields, "the upgrade adds a shield slot");
        Check.Equal(2, baseZone.Shields, "the new shield slot is filled by the upgrade");
        Check.False(baseZone.CanRepair, "a freshly upgraded zone needs no repair");
        Check.Equal(coinsBeforeUpgrade - 120, upgraded.Wallet.Single(w => w.RewardType == "Coins").Amount, "the upgrade spent 120 Coins");
        Check.Equal(gemsBeforeUpgrade - 1, upgraded.Wallet.Single(w => w.RewardType == "Gems").Amount, "the upgrade spent 1 Gem");

        var retry = Check.Ok(await world.Host.Tower.UpgradeAsync(world.PlayerId, new TowerCommand(upgradeKey, revision, "Base"), CancellationToken.None), "retry");
        Check.Equal(upgraded.Revision, retry.Revision, "the retry is served from the stored result");
        Check.Equal(revision + 1, world.State().Revision, "the retry adds no revision");

        var stale = await world.Host.Tower.UpgradeAsync(world.PlayerId, new TowerCommand(world.NextKey("stale"), revision, "Base"), CancellationToken.None);
        Check.Fails(stale, GameErrorCode.RevisionConflict, "a stale revision");
        Check.Equal(revision + 1, world.State().Revision, "a refusal changes nothing");

        var damagedDocument = world.Document();
        var damagedZone = damagedDocument.State.Tower!.Zone("Base")! with { Shields = 0 };
        var damagedTower = damagedDocument.State.Tower!.WithZone(damagedZone);
        await world.Host.FileRepository!.SaveAsync(damagedDocument with { State = damagedDocument.State with { Tower = damagedTower } }, damagedDocument.State.Revision, CancellationToken.None);

        var repaired = Check.Ok(await world.Host.Tower.RepairAsync(world.PlayerId, new TowerCommand(world.NextKey("repair"), world.State().Revision, "Base"), CancellationToken.None), "repair");
        var repairedZone = repaired.Tower.Zones.Single(z => z.ZoneId == "Base");
        Check.Equal(repairedZone.MaxShields, repairedZone.Shields, "repair restores the zone shields");
        Check.False(repairedZone.CanRepair, "the repaired zone needs no further repair");

        long totalTribute = world.State().Tower!.Zones.Sum(z => z.Tribute);
        Check.True(totalTribute > 0, "the daily grant filled some tribute");
        long coinsBefore = world.State().Balance("Coins");
        var collected = Check.Ok(await world.Host.Tower.CollectAsync(world.PlayerId, world.NextKey("collect"), world.State().Revision, CancellationToken.None), "collect");
        Check.Equal(coinsBefore + totalTribute, collected.Wallet.Single(w => w.RewardType == "Coins").Amount, "the tribute is collected as Coins");
        Check.Equal(0, world.State().Tower!.Zones.Sum(z => z.Tribute), "the tower is empty after collecting");
        Check.Fails(await world.Host.Tower.CollectAsync(world.PlayerId, world.NextKey("collect2"), world.State().Revision, CancellationToken.None), GameErrorCode.NotReady, "nothing left to collect");
    }

    [Spec("TWR-02", "An unaffordable upgrade is refused without spending, and a max-level zone cannot upgrade")]
    public static async Task UpgradeRefusals()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("knock"), world.State().Revision), CancellationToken.None), "tower created");
        var active = world.Host.Configs.Active;
        long revision = world.State().Revision;
        long coins = world.State().Balance("Coins");
        var poor = await world.Host.Tower.UpgradeAsync(world.PlayerId, new TowerCommand(world.NextKey("poor"), revision, "Base"), CancellationToken.None);
        Check.Fails(poor, GameErrorCode.NotEnoughCurrency, "an unaffordable upgrade");
        Check.Equal(revision, world.State().Revision, "the refusal commits nothing");
        Check.Equal(coins, world.State().Balance("Coins"), "the refusal spends nothing");

        var document = world.Document();
        var tower = document.State.Tower!;
        var baseZone = tower.Zone("Base")!;
        var maxed = tower.WithZone(baseZone with { Level = active.Tower!.Levels, MaxShields = active.Tower.ShieldSlotsAt(active.Tower.Levels) });
        await world.Host.FileRepository!.SaveAsync(document with { State = document.State with { Tower = maxed } }, document.State.Revision, CancellationToken.None);
        var atMax = await world.Host.Tower.UpgradeAsync(world.PlayerId, new TowerCommand(world.NextKey("max"), world.State().Revision, "Base"), CancellationToken.None);
        Check.Fails(atMax, GameErrorCode.LimitReached, "a max-level zone");
    }

    [Spec("TWR-03", "The daily tribute grant applies once per UTC day, respects the zone cap and never stacks on the same day")]
    public static void DailyGrantIsOncePerDay()
    {
        var rules = ConfigCases.Repo.Find("v15")!.Tower!;
        var tower = TowerState.Initial(rules, TestWorld.Epoch);
        var dayOne = TowerFeature.WithDailyGrant(tower, rules, TestWorld.Epoch);
        Check.True(dayOne.Zones.All(z => z.Tribute == rules.DailyGrant), "every zone receives one daily grant");
        Check.Equal(TestWorld.Epoch.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), dayOne.LastGrantDay, "the grant day is recorded");

        var sameDay = TowerFeature.WithDailyGrant(dayOne, rules, TestWorld.Epoch.AddHours(3));
        Check.True(sameDay.Zones.All(z => z.Tribute == rules.DailyGrant), "a second grant on the same day does nothing");

        var nextDay = TowerFeature.WithDailyGrant(dayOne, rules, TestWorld.Epoch.AddDays(1));
        Check.True(nextDay.Zones.All(z => z.Tribute == rules.DailyGrant * 2), "the next day grants again");

        var nearCap = tower.WithZone(tower.Zone("Base")! with { Tribute = rules.TributeCapAt(1) - 2 });
        var capped = TowerFeature.WithDailyGrant(nearCap, rules, TestWorld.Epoch);
        Check.Equal(rules.TributeCapAt(1), capped.Zone("Base")!.Tribute, "the grant clamps to the zone cap");
    }

    [Spec("TWR-04", "Repairing a full zone is refused with no charge and no revision; only a damaged zone can be repaired")]
    public static async Task RepairNeedsDamage()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        Check.Ok(await world.Host.Line.KnockAsync(world.PlayerId, new LineKnockCommand(world.NextKey("knock"), world.State().Revision), CancellationToken.None), "tower created");
        long revision = world.State().Revision;
        long coins = world.State().Balance("Coins");
        var result = await world.Host.Tower.RepairAsync(world.PlayerId, new TowerCommand(world.NextKey("repair"), revision, "Base"), CancellationToken.None);
        Check.Fails(result, GameErrorCode.NotReady, "repairing a full zone");
        Check.Equal(revision, world.State().Revision, "the refusal commits nothing");
        Check.Equal(coins, world.State().Balance("Coins"), "the refusal spends nothing");
        Check.Equal(world.State().Tower!.Zone("Base")!.MaxShields, world.State().Tower!.Zone("Base")!.Shields, "the shield count is unchanged");
    }
}

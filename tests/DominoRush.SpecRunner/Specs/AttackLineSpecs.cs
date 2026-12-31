using DominoRush.Application;
using DominoRush.Domain;
using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>The attack side game: real rivals, a chosen tower zone, loot and the Elo rating.</summary>
internal static class AttackLineSpecs
{
    [Spec("LIN-11", "Line attacks target real rivals only: a visible zone is looted, the tower pays, the rating moves and the armed token is consumed")]
    public static async Task AttackLootsATower()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        var active = world.Host.Configs.Active;
        var rival = PlayerFactory.Create("player_rival", "seq_rival", active, TestWorld.Epoch) with
        {
            Line = LineState.Initial("line_rival", "rival-seed", TestWorld.Epoch),
            Tower = TowerState.Initial(active.Tower!, TestWorld.Epoch),
        };
        rival = rival with
        {
            Tower = rival.Tower! with
            {
                Zones = rival.Tower!.Zones.Select(z => z.ZoneId == "Base" ? z with { Tribute = 100 } : z).ToList(),
            },
        };
        await world.Host.FileRepository!.SaveAsync(new PlayerDocument(PlayerDocument.CurrentSchemaVersion, rival, []), null, CancellationToken.None);

        var document = world.Document();
        var state = document.State with
        {
            Line = LineState.Initial("line_spec", "player-seed", TestWorld.Epoch) with { ArmedAttack = true },
            Tower = TowerState.Initial(active.Tower!, TestWorld.Epoch),
            Battle = document.State.Battle with
            {
                Charges = [new AttackCharge("charge_test", 1, "knock_spec", TestWorld.Epoch)],
                Rating = 1000,
            },
        };
        await world.Host.FileRepository!.SaveAsync(document with { State = state }, document.State.Revision, CancellationToken.None);

        var rivals = Check.Ok(await world.Host.Battle.RivalsAsync(world.PlayerId, CancellationToken.None), "rivals");
        Check.Equal(1, rivals.Rivals.Count, "the real rival is listed");
        Check.Equal("player_rival", rivals.Rivals[0].TargetId, "rivals are real players");

        var started = Check.Ok(await world.Host.Battle.StartAsync(world.PlayerId, world.NextKey("start"), world.State().Revision, null, "Base", CancellationToken.None), "start");
        Check.Equal("Base", started.Session.ZoneId, "the chosen zone is recorded");
        Check.Equal(0, world.State().Battle.Charges.Count, "the armed token is consumed");
        Check.False(world.State().Line!.ArmedAttack, "the armed flag clears when the attack starts");

        world.Clock.Advance(TimeSpan.FromMilliseconds(400));
        var submitted = Check.Ok(await world.Host.Battle.SubmitAsync(world.PlayerId, world.NextKey("submit"), world.State().Revision, started.Session.SessionId, 200, CancellationToken.None), "submit");
        Check.True(submitted.Result.TowerDamage > 0, "the tower took damage");
        Check.True(submitted.Result.TowerLoot > 0, "tribute was looted");

        var rivalAfter = await world.Host.FileRepository!.LoadAsync("player_rival", CancellationToken.None) ?? throw new InvalidOperationException("The rival exists.");
        Check.True(rivalAfter!.State.Tower!.Zone("Base")!.Tribute < 100, "the defender's tribute fell, not its wallet");
        Check.True(world.State().Battle.Rating != 1000 || rivalAfter.State.Battle.Rating != 1000, "the Elo rating moved");
    }

    [Spec("LIN-19", "The raid screen data: rivals list their visible tower floors with tribute and the next token multiplier, and an open attack session previews the exact coins each timing zone pays")]
    public static async Task RaidScreenData()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        var active = world.Host.Configs.Active;
        var rival = PlayerFactory.Create("player_raid", "seq_raid", active, TestWorld.Epoch) with
        {
            Line = LineState.Initial("line_raid", "raid-seed", TestWorld.Epoch),
            Tower = TowerState.Initial(active.Tower!, TestWorld.Epoch),
        };
        rival = rival with
        {
            Tower = rival.Tower! with
            {
                Zones = rival.Tower!.Zones.Select(z => z.ZoneId == "Gallery" ? z with { Tribute = 250 } : z).ToList(),
            },
            Battle = rival.Battle with { Shields = 1 },
        };
        await world.Host.FileRepository!.SaveAsync(new PlayerDocument(PlayerDocument.CurrentSchemaVersion, rival, []), null, CancellationToken.None);

        var document = world.Document();
        var state = document.State with
        {
            Line = LineState.Initial("line_spec", "player-seed", TestWorld.Epoch) with { ArmedAttack = true },
            Tower = TowerState.Initial(active.Tower!, TestWorld.Epoch),
            Battle = document.State.Battle with
            {
                Charges = [new AttackCharge("charge_raid", 3, "knock_raid", TestWorld.Epoch)],
                Rating = 1000,
            },
        };
        await world.Host.FileRepository!.SaveAsync(document with { State = state }, document.State.Revision, CancellationToken.None);

        var rivals = Check.Ok(await world.Host.Battle.RivalsAsync(world.PlayerId, CancellationToken.None), "rivals");
        Check.Equal(3, rivals.NextMultiplier, "the next token's multiplier is exposed before the raid starts");
        var view = rivals.Rivals.Single(r => r.TargetId == "player_raid");
        Check.Equal("Base,Gallery,Crown", string.Join(",", view.Zones.Select(z => z.Id)), "only visible floors are listed, in tower order");
        var gallery = view.Zones.Single(z => z.Id == "Gallery");
        Check.Equal("Gallery", gallery.DisplayName, "the floor name is shown");
        Check.Equal(250L, gallery.Tribute, "the floor tribute is shown");
        Check.Equal(active.Tower!.TributeCapAt(gallery.Level), gallery.TributeCap, "the floor tribute cap is shown");
        Check.True(view.Zones.All(z => z.Id != "Pillar" && z.Id != "Summit"), "hidden floors are not exposed");

        var started = Check.Ok(await world.Host.Battle.StartAsync(world.PlayerId, world.NextKey("raid-start"), world.State().Revision, null, "Gallery", CancellationToken.None), "start");
        var session = started.Session;
        Check.Equal("Gallery", session.ZoneId, "the chosen floor is recorded");
        Check.Equal(3, session.Multiplier, "the session shows the token multiplier");
        Check.True(session.BaseReward > 0, "the session shows its base reward");
        Check.Equal(7500, session.ShieldFactorBasisPoints, "one shield reduces the factor to 0.75");
        Check.Equal(BattleMath.EffectiveMultiplier(3, 7500), session.EffectiveMultiplierBasisPoints, "the effective multiplier combines token and shields");
        Check.Equal("PERFECT,GREAT,GOOD,MISS", string.Join(",", session.RewardPreview.Select(p => p.Zone)), "every timing zone is previewed");
        Check.Equal(20000, session.RewardPreview[0].BonusBasisPoints, "PERFECT is double");
        Check.Equal(15000, session.RewardPreview[1].BonusBasisPoints, "GREAT is x1.5");
        Check.Equal(12000, session.RewardPreview[2].BonusBasisPoints, "GOOD is x1.2");
        Check.Equal(10000, session.RewardPreview[3].BonusBasisPoints, "MISS is x1");
        Check.Equal(
            BattleMath.AttackReward(session.BaseReward, session.EffectiveMultiplierBasisPoints, 20000, active.Battle!.Attack.MaxRewardPerAttack),
            session.RewardPreview[0].Reward,
            "the PERFECT preview is the server's own reward formula");
        Check.True(
            session.RewardPreview[0].Reward > session.RewardPreview[1].Reward
                && session.RewardPreview[1].Reward > session.RewardPreview[2].Reward
                && session.RewardPreview[2].Reward > session.RewardPreview[3].Reward,
            "better timing always pays more");
        Check.Equal(10000, session.ArmedBonusBasisPoints, "without an armed run the damage bonus is x1");
    }

    [Spec("LIN-20", "Raid page wiring: the Attack button opens a full-screen Raid page with a rival lobby, floor tribute, reward-preview payout chips that light up live, a verdict result with the real raid reward, and reduced-motion fallbacks")]
    public static void RaidClientWiring()
    {
        string index = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "index.html"));
        Check.True(index.Contains("id=\"line-page\"", StringComparison.Ordinal), "the full-screen line page exists");
        Check.True(index.Contains("id=\"line-page-back\"", StringComparison.Ordinal), "the page has a back button");

        string mode = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "line-mode.js"));
        Check.True(mode.Contains("from './line-page.js'", StringComparison.Ordinal), "line-mode mounts the full-screen pages");
        Check.True(mode.Contains("from './attack-page.js'", StringComparison.Ordinal), "line-mode imports the Raid page");
        Check.True(mode.Contains("byId('line-attack-button')?.addEventListener('click', openAttackPage)", StringComparison.Ordinal), "the Attack button opens the Raid page");
        Check.True(mode.Contains("attackPending || current.meta?.battle?.activeSession", StringComparison.Ordinal), "an armed attack or an open session opens the Raid page");
        Check.True(mode.Contains("preview: (session) => session.rewardPreview", StringComparison.Ordinal), "the page receives the server's reward preview");
        Check.True(mode.Contains("rivalZones: (rival) => rival.zones", StringComparison.Ordinal), "the page receives the rival's visible tower floors");
        Check.True(mode.Contains("FLAWLESS RAID!", StringComparison.Ordinal) && mode.Contains("RAID REPELLED", StringComparison.Ordinal), "the result names a clear verdict");
        Check.True(mode.Contains("reducedMotion:", StringComparison.Ordinal), "the page host exposes reduced motion");

        string page = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "attack-page.js"));
        Check.True(page.Contains("createRaidScene", StringComparison.Ordinal), "the Raid page uses the canvas raid scene");
        Check.True(page.Contains("raid-strike-button", StringComparison.Ordinal), "the strike button is part of the page");
        Check.True(page.Contains("comet", StringComparison.OrdinalIgnoreCase), "the timing lead explains the comet and ring");
        Check.True(page.Contains("host.raid?.preview", StringComparison.Ordinal), "the payout chips show the exact coins per timing zone");
        Check.True(page.Contains("host.raid?.rivalZones", StringComparison.Ordinal), "the zone picker lists the server's floors with tribute");
        Check.True(page.Contains("dataset.zone", StringComparison.Ordinal) && page.Contains("host.raid?.markOver", StringComparison.Ordinal), "the payout chip under the comet is tracked live");
        Check.True(mode.Contains("classList.add('is-over')", StringComparison.Ordinal), "the live payout chip gets the highlight class");
        Check.True(page.Contains("result.attackerReward", StringComparison.Ordinal), "the result shows the raid reward, not the wallet");
        Check.False(page.Contains("rewardText(result.wallet)", StringComparison.Ordinal), "the wallet is never shown as the raid reward");
        Check.True(page.Contains("result.towerLoot", StringComparison.Ordinal) && page.Contains("result.towerDamage", StringComparison.Ordinal), "the result reports tower loot and damage");
        Check.True(page.Contains("Raid again", StringComparison.Ordinal) && page.Contains("chargesLeft", StringComparison.Ordinal), "another token offers another raid");
        Check.True(page.Contains("reducedMotion", StringComparison.Ordinal), "the result respects reduced motion");

        string scene = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "attack-scene.js"));
        Check.True(scene.Contains("createRaidScene", StringComparison.Ordinal), "the canvas raid scene exists");
        Check.True(scene.Contains("playImpact", StringComparison.Ordinal), "the scene plays the impact animation");
        Check.True(scene.Contains("startTiming", StringComparison.Ordinal), "the scene runs the timing ring");

        string linePage = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "line", "line-page.js"));
        Check.True(linePage.Contains("createLinePage", StringComparison.Ordinal) && linePage.Contains("inert", StringComparison.Ordinal), "the page makes the stage inert while open");
        Check.True(linePage.Contains("'Escape'", StringComparison.Ordinal), "Escape closes a page");

        string css = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "css", "line.css"));
        Check.True(css.Contains(".line-page {", StringComparison.Ordinal), "the full-screen page has styles");
        Check.True(css.Contains(".raid-strike-button", StringComparison.Ordinal), "the raid strike button has styles");
        Check.True(css.Contains(".raid-payout.is-over", StringComparison.Ordinal), "the live payout chip has a highlight style");
        Check.True(css.Contains("@media (prefers-reduced-motion: reduce)", StringComparison.Ordinal), "reduced motion has a stylesheet rule");
    }

    [Spec("LIN-12", "Without a real rival a practice rival fills in so solo raids work: visible floors, the picked rival, the chosen zone, tower loot and one token spent")]
    public static async Task PracticeRivalFallback()
    {
        using var world = TestWorld.Create(ConfigEdit.UseV15);
        var active = world.Host.Configs.Active;
        var document = world.Document();
        var state = document.State with
        {
            Line = LineState.Initial("line_one", "solo-seed", TestWorld.Epoch) with { ArmedAttack = true },
            Tower = TowerState.Initial(active.Tower!, TestWorld.Epoch),
            Battle = document.State.Battle with { Charges = [new AttackCharge("charge_solo", 1, "knock_solo", TestWorld.Epoch)] },
        };
        await world.Host.FileRepository!.SaveAsync(document with { State = state }, document.State.Revision, CancellationToken.None);

        var rivals = Check.Ok(await world.Host.Battle.RivalsAsync(world.PlayerId, CancellationToken.None), "rivals");
        Check.True(rivals.Rivals.Count >= 2, "practice rivals fill in when no real player is online");
        Check.True(rivals.Rivals.All(r => r.Kind == AttackTargetKinds.Rival), "practice targets are labelled as rivals");
        var floors = rivals.Rivals[0].Zones;
        Check.Equal("Base,Gallery,Crown", string.Join(",", floors.Select(z => z.Id)), "a practice rival exposes the visible floors");
        Check.True(floors.All(z => z.Tribute > 0 && z.Tribute <= z.TributeCap), "practice floor tribute is positive and capped");

        var picked = rivals.Rivals[1];
        var result = await world.Host.Battle.StartAsync(world.PlayerId, world.NextKey("start"), world.State().Revision, null, "Base", picked.TargetId, CancellationToken.None);
        var started = Check.Ok(result, "practice raid starts");
        Check.Equal(AttackTargetKinds.Rival, started.Session.Target.Kind, "the practice rival is the target");
        Check.Equal(picked.TargetId, started.Session.Target.TargetId, "the rival the player picked is attacked, not a random one");
        Check.Equal("Base", started.Session.ZoneId, "the chosen floor is recorded");
        Check.Equal(0, world.State().Battle.Charges.Count, "the armed token is consumed");
        Check.False(world.State().Line!.ArmedAttack, "the armed flag clears when the attack starts");

        world.Clock.Advance(TimeSpan.FromMilliseconds(400));
        long coinsBefore = world.State().Balance(Currencies.Coins);
        var submitted = Check.Ok(await world.Host.Battle.SubmitAsync(world.PlayerId, world.NextKey("submit"), world.State().Revision, started.Session.SessionId, 200, CancellationToken.None), "submit");
        Check.True(submitted.Result.TowerDamage > 0, "the practice tower took damage");
        Check.True(submitted.Result.TowerLoot > 0, "the practice floor paid tribute loot");
        Check.Equal(coinsBefore + submitted.Result.AttackerReward, world.State().Balance(Currencies.Coins), "the wallet moved by the full raid reward");
        Check.True(world.State().Battle.ActiveSession is null, "the session closes");
    }
}

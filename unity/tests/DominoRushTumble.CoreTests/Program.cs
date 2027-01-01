using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Text.Json;
using DominoRush.Core.Accessibility;
using DominoRush.Core.Analytics;
using DominoRush.Core.Config;
using DominoRush.Core.Save;
using DominoRush.Core.State;
using DominoRush.Features.Album;
using DominoRush.Features.Kingdom;
using DominoRush.Features.Build;
using DominoRush.Features.Progression;
using DominoRush.Features.Raid;
using DominoRush.Features.Shop;
using DominoRush.Features.Tumble;

namespace DominoRushTumble.CoreTests;

internal static class Program
{
    private static int failed;
    private static int passed;

    private static int Main(string[] args)
    {
        var repo = FindRepoRoot(args);
        if (Array.IndexOf(args, "--puzzles") >= 0)
        {
            Puzzles.Write(repo);
            return 0;
        }

        if (Array.IndexOf(args, "--robot") >= 0)
        {
            Robot.Run(LoadConfig(Path.Combine(repo, "config", "tumble-config.v5.json")), repo);
            return 0;
        }

        Console.WriteLine("Domino Rush Tumble Unity core tests, repo " + repo);
        try
        {
            RunTests(repo);
        }
        catch (Exception error)
        {
            failed++;
            Console.WriteLine("FAIL  harness exception: " + error);
        }

        Console.WriteLine();
        Console.WriteLine("Core tests: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    private static string FindRepoRoot(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--repo") return Path.GetFullPath(args[i + 1]);
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json"))) return dir.FullName;
            dir = dir.Parent;
        }

        return Directory.GetCurrentDirectory();
    }

    private static bool SaveRefused(LocalSaveStore store)
    {
        try { store.Save(new SaveData()); return false; }
        catch (InvalidOperationException) { return true; }
    }

    private static void RunTests(string repo)
    {
        var configPath = Path.Combine(repo, "config", "tumble-config.v5.json");
        var resourcesPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "tumble-config.v5.json");
        var streamingPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "StreamingAssets", "tumble-config.v5.json");

        Test("CFG-UNITY-01 config loads, validates and the Unity Resources copy is identical", () =>
        {
            var config = LoadConfig(configPath);
            Check(config.configVersion == "g0-tumble-v5", "config version");
            Check(TumbleConfigValidator.Validate(config).Count == 0, "validator returns no errors");
            Check(File.ReadAllText(resourcesPath) == File.ReadAllText(configPath), "Resources copy matches config");
            Check(File.ReadAllText(streamingPath) == File.ReadAllText(configPath), "StreamingAssets copy matches config");
        });

        Test("CFG-UNITY-02 validator rejects broken lanes, policy, rewards and steps", () =>
        {
            var weights = LoadConfig(configPath);
            weights.lanes[0].weights.raid += 1;
            Check(TumbleConfigValidator.Validate(weights).Exists(e => e.Contains("must total 100")), "lane weight sum rejected");
            var policy = LoadConfig(configPath);
            policy.lanePolicyBp.fortune += 1;
            Check(TumbleConfigValidator.Validate(policy).Exists(e => e.Contains("lanePolicyBp")), "policy sum rejected");
            var noRaid = LoadConfig(configPath);
            noRaid.lanes[1].weights.raid = 0;
            noRaid.lanes[1].weights.coinsSmall += 11;
            Check(TumbleConfigValidator.Validate(noRaid).Exists(e => e.Contains("raid outcomes possible")), "missing raid weight rejected");
            var steps = LoadConfig(configPath);
            steps.worlds[0].landmarks[0].steps[1] = 1;
            Check(TumbleConfigValidator.Validate(steps).Exists(e => e.Contains("steps must rise")), "non-rising steps rejected");
            var paid = LoadConfig(configPath);
            paid.shop.skus[0].priceCents = 199;
            Check(TumbleConfigValidator.Validate(paid).Exists(e => e.Contains("must cost gems")), "a money price is rejected while no billing exists");
        });

        Test("FTUE-UNITY-01 scripted first session matches the G0 script and the first push pays for a landmark", () =>
        {
            var config = LoadConfig(configPath);
            var session = new PrototypeSession(config, 20261224u);
            var outcomes = new List<string>();
            var firstUpgradePush = 0;
            for (var i = 0; i < 5; i++)
            {
                var result = session.Push(LaneIds.Fortune);
                outcomes.Add(result.outcome);
                if (firstUpgradePush == 0)
                {
                    var index = session.CheapestBuildable();
                    if (index >= 0)
                    {
                        var upgrade = session.TryUpgradeLandmark(index);
                        if (upgrade.ok && !upgrade.repaired) firstUpgradePush = session.TotalPushes;
                    }
                }
            }

            Check(outcomes[0] == TumbleOutcomes.CoinsLarge, "push 1 coinsLarge");
            Check(outcomes[1] == TumbleOutcomes.CoinsMedium, "push 2 coinsMedium");
            Check(outcomes[2] == TumbleOutcomes.Raid, "push 3 raid");
            Check(outcomes[3] == TumbleOutcomes.Relic, "push 4 relic");
            Check(outcomes[4] == TumbleOutcomes.Shield, "push 5 shield");
            Check(firstUpgradePush == 1, "first upgrade right after the first push (was " + firstUpgradePush + ")");
            Check(session.FirstRaidPush == 3, "first raid push 3");
            Check(session.FirstRelicPush == 4, "first relic push 4");
            Check(session.FirstShieldPush == 5, "first shield push 5");
            Check(session.Shields >= 1, "shield gained by push 5");
        });

        Test("DET-UNITY-01 same seed gives the same outcomes and coins; another seed differs", () =>
        {
            var config = LoadConfig(configPath);
            var lanes = new[] { LaneIds.Fortune, LaneIds.Relics, LaneIds.Guard, LaneIds.Fortune, LaneIds.Fortune, LaneIds.Relics };
            var a = new PrototypeSession(config, 99u);
            var b = new PrototypeSession(config, 99u);
            var c = new PrototypeSession(config, 100u);
            var same = true;
            var differs = false;
            for (var i = 0; i < lanes.Length; i++)
            {
                var ra = a.Push(lanes[i]);
                var rb = b.Push(lanes[i]);
                var rc = c.Push(lanes[i]);
                if (ra.outcome != rb.outcome || ra.coins != rb.coins || ra.outcomeId != rb.outcomeId) same = false;
                if (ra.outcome != rc.outcome || ra.coins != rc.coins) differs = true;
            }

            Check(same, "same seed identical");
            Check(differs, "different seed differs");
        });

        Test("PITY-UNITY-01 lanes bias outcomes and every lane still allows raid, wreck and jackpot", () =>
        {
            var config = LoadConfig(configPath);
            foreach (var lane in config.lanes)
            {
                Check(lane.weights.raid > 0 && lane.weights.wreck > 0 && lane.weights.jackpot > 0, lane.id + " keeps raid/wreck/jackpot");
            }

            var fortune = CountOutcomes(config, LaneIds.Fortune, 250, 20);
            var relics = CountOutcomes(config, LaneIds.Relics, 250, 20);
            var guard = CountOutcomes(config, LaneIds.Guard, 250, 20);
            Check(fortune[TumbleOutcomes.Relic] < relics[TumbleOutcomes.Relic], "Relics lane yields more relic cards than Fortune");
            Check(fortune[TumbleOutcomes.Shield] < guard[TumbleOutcomes.Shield], "Guard lane yields more shields than Fortune");

            // The HUD promises "big win next push" even when the visible-progress window ends on the same push.
            foreach (var lane in config.lanes)
            {
                var rng = new SeededRng(7u);
                for (var i = 0; i < 500; i++)
                {
                    var state = new TumbleResolverState
                    {
                        totalPushes = 50, everRaid = true, everShield = true,
                        pushesSinceMeaningful = config.pity.meaningfulWithinPushes - 1,
                        pushesSinceBigMoment = config.pity.bigMomentWithinPushes - 1,
                    };
                    var outcome = TumbleOutcomeResolver.Resolve(config, lane.id, state, rng, 0, i % 2 == 0);
                    Check(TumbleOutcomes.IsBigMoment(outcome) && TumbleOutcomes.IsMeaningful(outcome), lane.id + " keeps the big win promise, got " + outcome);
                }
            }
        });

        Test("TIMELINE-UNITY-01 every outcome produces an ordered timeline with chain and settled", () =>
        {
            var config = LoadConfig(configPath);
            var outcomes = new[] { TumbleOutcomes.CoinsSmall, TumbleOutcomes.CoinsMedium, TumbleOutcomes.CoinsLarge, TumbleOutcomes.Relic, TumbleOutcomes.Shield, TumbleOutcomes.Raid, TumbleOutcomes.Wreck, TumbleOutcomes.Jackpot };
            foreach (var outcome in outcomes)
            {
                var result = new TumbleResult
                {
                    ok = true,
                    outcome = outcome,
                    lane = LaneIds.Fortune,
                    rewards = new TumbleRewardSummary
                    {
                        coins = outcome == TumbleOutcomes.CoinsLarge ? 800 : 100,
                        relicCards = outcome == TumbleOutcomes.Relic ? 1 : 0,
                        shieldDelta = outcome == TumbleOutcomes.Shield ? 1 : 0,
                        raid = outcome == TumbleOutcomes.Raid,
                        raidStolen = outcome == TumbleOutcomes.Raid ? 300 : 0,
                        raidTargetId = "sparring-1",
                        wreck = outcome == TumbleOutcomes.Wreck,
                        wreckTargetId = "sparring-1",
                        wreckShieldBroken = outcome == TumbleOutcomes.Wreck,
                    },
                };
                var timeline = TumbleTimelineBuilder.Build(config, LaneIds.Fortune, result);
                Check(timeline.Length >= 3, outcome + " has events");
                Check(timeline[0].kind == "lineup", outcome + " starts with lineup");
                Check(timeline[timeline.Length - 1].kind == "settled", outcome + " ends with settled");
                var ordered = true;
                var hasChain = false;
                var hasPrompt = outcome != TumbleOutcomes.Raid && outcome != TumbleOutcomes.Wreck;
                for (var i = 0; i < timeline.Length; i++)
                {
                    if (i > 0 && timeline[i].t < timeline[i - 1].t) ordered = false;
                    if (timeline[i].kind == "chain" && timeline[i].stones > 0) hasChain = true;
                    if ((outcome == TumbleOutcomes.Raid && timeline[i].kind == "raid_prompt" && timeline[i].sparring)
                        || (outcome == TumbleOutcomes.Wreck && timeline[i].kind == "wreck_prompt" && timeline[i].sparring)) hasPrompt = true;
                }

                Check(ordered, outcome + " timeline ordered");
                Check(hasChain, outcome + " has chain");
                Check(hasPrompt, outcome + " has its prompt/banner");
            }
        });

        Test("KINGDOM-UNITY-01 upgrades, world completion, damage and discounted repair", () =>
        {
            var config = LoadConfig(configPath);
            var kingdom = new KingdomState(config);
            var coins = 299;
            var refused = kingdom.TryUpgrade(0, ref coins, config.shields.cap, 0, config.incoming.repairCoins);
            Check(!refused.ok && refused.error == "NotEnoughCurrency", "unaffordable refused");
            Check(coins == 299, "refused upgrade spends nothing");
            coins = 300;
            var first = kingdom.TryUpgrade(0, ref coins, config.shields.cap, 0, config.incoming.repairCoins);
            Check(first.ok && first.newStep == 1 && coins == 0, "first step costs 300");
            coins = 100000;
            for (var i = 0; i < kingdom.Landmarks.Count; i++)
            {
                while (kingdom.Landmarks[i].step < kingdom.Landmarks[i].steps.Length)
                {
                    var upgrade = kingdom.TryUpgrade(i, ref coins, config.shields.cap, 0, config.incoming.repairCoins);
                    Check(upgrade.ok, "upgrade " + kingdom.Landmarks[i].id);
                }
            }

            Check(kingdom.IsComplete, "world complete after 24 steps");
            Check(kingdom.TryUpgrade(0, ref coins, config.shields.cap, 0, config.incoming.repairCoins).error == "LimitReached", "completed landmark refuses");

            var damagedKingdom = new KingdomState(config);
            var damageCoins = 1000;
            damagedKingdom.TryUpgrade(0, ref damageCoins, config.shields.cap, 0, config.incoming.repairCoins);
            int damageIndex;
            Check(damagedKingdom.DamageFirstBuilt(10, out damageIndex) && damageIndex == 0, "damage picks built landmark");
            Check(damagedKingdom.Landmarks[0].damaged, "landmark flags damaged");
            damageCoins = 1000;
            var repair = damagedKingdom.TryUpgrade(0, ref damageCoins, config.shields.cap, 0, config.incoming.repairCoins);
            Check(repair.ok && repair.repaired && !damagedKingdom.Landmarks[0].damaged, "discounted repair clears damage");
            Check(damageCoins == 1000 - config.incoming.repairCoins, "repair costs the configured discount");
        });

        Test("RAID-UNITY-01 raid steal is capped, wrecks break shields or damage landmarks, Sparring is labeled", () =>
        {
            var config = LoadConfig(configPath);
            var raids = new RaidState(config);
            Check(raids.Rivals.Count == config.rivals.rivalCount, "rival count");
            foreach (var rival in raids.Rivals)
            {
                Check(rival.sparring, "rival labeled sparring");
            }

            Check(raids.Rivals[0].name != raids.Rivals[1].name && raids.Rivals[1].name != raids.Rivals[2].name, "rivals have their own names");
            Check(raids.Rivals[0].vault != raids.Rivals[1].vault && raids.Rivals[1].vault != raids.Rivals[2].vault, "rivals have their own vaults");
            var previews = raids.Targets(config, "raid", 3, null);
            Check(previews[0].previewSteal != previews[1].previewSteal && previews[1].previewSteal != previews[2].previewSteal, "three targets are three different offers");
            Check(previews[0].strikeWindowBp < previews[2].strikeWindowBp, "the richest rival is the hardest to hit");

            var rng = new SeededRng(11u);
            for (var d = 0; d < 10; d++) raids.AccrueDaily(rng);
            foreach (var rival in raids.Rivals) Check(rival.vault == Math.Min(rival.profile.vaultCapCoins, rival.profile.startingVaultCoins + 10 * rival.profile.vaultIncomePerDayCoins), "vaults grow by the daily income");
            foreach (var rival in raids.Rivals) rival.shield = 0;
            raids.Rivals[0].shield = 1;
            var open = RaidState.PreviewSteal(config, new RivalState { vault = raids.Rivals[0].vault });
            Check(Math.Abs(RaidState.PreviewSteal(config, raids.Rivals[0]) * 2 - open) <= 2, "a shield halves the haul");
            var guarded = raids.ResolveRaid(config, raids.Rivals[0].id, 0, false);
            Check(guarded.shieldBroken && raids.Rivals[0].shield == 0, "the raid breaks the shield");
            var before = raids.Rivals[raids.BestRaidIndex(config)].vault;
            var launch = raids.RaidRichest(config);
            Check(launch.ok && launch.sparring, "raid ok and sparring");
            Check(launch.stolen <= config.rivals.stealCapCoins, "steal capped");
            Check(launch.stolen <= (long)before * config.rivals.stealShareBp / 10000, "steal within share");
            Check(launch.vaultAfter == launch.vaultBefore - launch.baseStolen, "the coins leave the vault");

            foreach (var rival in raids.Rivals) rival.shield = 0;
            var wreck = raids.WreckBest(config);
            Check(wreck.ok && wreck.sparring && wreck.coins == config.rewards.wreckDamageCoins, "wreck ok, sparring and paid");
            raids.Rivals[0].shield = 1;
            var breakShield = raids.WreckBest(config);
            Check(!breakShield.shieldBroken && breakShield.coins == config.rewards.wreckDamageCoins, "the best wreck is the one that pays most");
            foreach (var rival in raids.Rivals) rival.shield = 1;
            Check(raids.WreckBest(config).shieldBroken, "with shields everywhere a wreck breaks one");
            foreach (var rival in raids.Rivals) rival.shield = 0;
            var damage = raids.WreckBest(config);
            Check(!damage.shieldBroken && damage.landmarkDamaged, "wreck damages a landmark when unshielded");
        });

        Test("ALBUM-UNITY-01 cards, duplicates, dust and crafting stay bounded", () =>
        {
            var config = LoadConfig(configPath);
            var album = new AlbumState(config);
            var rng = new SeededRng(5u);
            var grants = 160;
            for (var i = 0; i < grants; i++)
            {
                var grant = album.GrantCard(config, rng);
                Check(grant.ok, "card grant ok");
            }

            Check(album.UniqueCards <= album.LiveCards, "unique never exceeds the live album");
            for (var s = album.LiveSets; s < album.Sets; s++) for (var c = 0; c < album.CardsPerSet; c++) Check(!album.HasCard(s, c), "hidden sets stay hidden");
            var extra = album.GrantCard(config, rng);
            Check(extra.coins == config.album.completeCardCoins, "a card for a finished album pays coins");
            Check(album.UniqueCards > 0, "cards collected");
            Check(album.Duplicates > 0, "duplicates occur");
            Check(album.UniqueCards == album.LiveCards || album.Dust < config.album.craftCostDust, "crafting spends dust below threshold while capacity remains");
            Check(album.Crafted > 0, "crafting fills missing cards with enough duplicates");
            Check(album.Duplicates * config.album.duplicateDust >= album.Dust + (album.Crafted * config.album.craftCostDust), "dust is never made from nothing");
        });

        Test("ECONOMY-UNITY-01 headless v3 14-day players satisfy pity, caps, reconciliation, meta and world completion", () =>
        {
            var config = LoadConfig(configPath);
            var players = 300;
            var days = 14;
            var worldCompleteDays = new List<double>();
            var upgradesTotal = 0;
            var firstUpgradeWithin2 = 0;
            var firstRaidMax = 0;
            var firstShieldMax = 0;
            var firstRelicMax = 0;
            var maxMeaningfulGap = 0;
            var maxBigGap = 0;
            var maxVisibleGap = 0;
            var maxShields = 0;
            var maxSteal = 0;
            var minCoins = int.MaxValue;
            var reconcileBad = 0;
            var faucets = new long[4];
            var attacks = 0L;
            var gems = 0L;
            var dayStart = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

            for (var p = 0; p < players; p++)
            {
                var clockNow = dayStart;
                var session = new PrototypeSession(config, SeededRng.MixSeed(20261224u, p), () => clockNow);
                var firstUpgradePush = 0;
                var firstRaid = 0;
                var firstShield = 0;
                var firstRelic = 0;
                var meaningfulGap = 0;
                var bigGap = 0;
                var visibleGap = 0;
                double completeDay = -1;

                for (var day = 0; day < days; day++)
                {
                    clockNow = dayStart.AddDays(day);
                    session.Tick();
                    session.TryDailyGift();
                    session.ClaimStreak();
                    var pushesToday = 0;
                    var dayCap = config.sessions.perDay * config.sessions.pushesPerSession + config.pushes.ftuePushes + 8;
                    for (var s = 0; s < config.sessions.perDay; s++)
                    {
                        session.TopUpPushes(day == 0 && s == 0 ? config.pushes.ftuePushes : config.sessions.pushesPerSession);
                        while (session.Pushes > 0 && pushesToday < dayCap)
                        {
                            var result = session.Push(null);
                            Check(result.ok, "push ok");
                            if (p % 2 == 0) // half the players hit every beat: the bands must hold for them too
                            {
                                var combo = session.DealCombo();
                                for (var b = 0; b < ElementCombo.Beats; b++) combo.Tap(ElementCombo.BeatAt(b));
                                session.ClaimCombo(combo);
                            }

                            Check(result.timeline != null && result.timeline.Length > 0, "timeline present");
                            for (var e = 1; e < result.timeline.Length; e++) Check(result.timeline[e].t >= result.timeline[e - 1].t, "timeline ordered");
                            Check(result.timeline[result.timeline.Length - 1].kind == "settled", "timeline settled");
                            pushesToday++;

                            if (result.outcome == TumbleOutcomes.Raid && firstRaid == 0) firstRaid = session.TotalPushes;
                            if (result.outcome == TumbleOutcomes.Shield && firstShield == 0) firstShield = session.TotalPushes;
                            if (result.outcome == TumbleOutcomes.Relic && firstRelic == 0) firstRelic = session.TotalPushes;

                            var upgradedThisPush = false;
                            while (true)
                            {
                                var broken = session.Kingdom.Landmarks.FindIndex(l => l.damaged);
                                var index = broken >= 0 && session.Coins >= config.incoming.repairCoins ? broken : session.CheapestBuildable();
                                if (index < 0) break;
                                var upgrade = session.TryUpgradeLandmark(index);
                                if (!upgrade.ok) break;
                                upgradesTotal++;
                                if (!upgrade.repaired)
                                {
                                    upgradedThisPush = true;
                                    if (firstUpgradePush == 0)
                                    {
                                        firstUpgradePush = session.TotalPushes;
                                        if (firstUpgradePush <= config.acceptance.minFtueFirstUpgradeWithinPushes) firstUpgradeWithin2++;
                                    }
                                }

                                if (upgrade.worldCompleted && completeDay < 0)
                                {
                                    completeDay = day + (s / (double)config.sessions.perDay);
                                }
                            }

                            if (TumbleOutcomes.IsMeaningful(result.outcome)) meaningfulGap = 0; else meaningfulGap++;
                            if (Array.IndexOf(config.pity.bigMoments, result.outcome) >= 0) bigGap = 0; else bigGap++;
                            if (TumbleOutcomes.IsMeaningful(result.outcome) || upgradedThisPush) visibleGap = 0; else visibleGap++;
                            if (meaningfulGap > maxMeaningfulGap) maxMeaningfulGap = meaningfulGap;
                            if (bigGap > maxBigGap) maxBigGap = bigGap;
                            if (visibleGap > maxVisibleGap) maxVisibleGap = visibleGap;
                        }
                    }

                    var slots = session.Quests.DailySlots();
                    for (var i = 0; i < slots.Count; i++) session.ClaimDailyQuest(i);
                    session.ClaimWeeklyQuest();
                    var eventSlots = session.Events.Slots(session.Clock());
                    for (var e = 0; e < eventSlots.Count; e++)
                    {
                        var slot = eventSlots[e];
                        if (!slot.active) continue;
                        for (var m = 0; m < slot.milestones.Length; m++) session.ClaimEventMilestone(e, m);
                    }

                    for (var tier = 1; tier <= session.Pass.Tier; tier++) session.ClaimPassTier(tier, false);
                    session.ClaimLeagueReward();
                    // Two new puzzle stars a day until the first world of puzzles is done.
                    if (day < 10) session.RecordBuildResult("sv-" + (day + 1).ToString("00"), 2, 0);
                }

                faucets[0] += session.FaucetTumble; faucets[1] += session.FaucetRaid; faucets[2] += session.FaucetQuestsEvents; faucets[3] += session.FaucetGiftsAds;
                attacks += session.IncomingWrecks;
                gems += session.GemsEarned;
                if (completeDay >= 0) worldCompleteDays.Add(completeDay);
                if (firstRaid > firstRaidMax) firstRaidMax = firstRaid;
                if (firstShield > firstShieldMax) firstShieldMax = firstShield;
                if (firstRelic > firstRelicMax) firstRelicMax = firstRelic;
                if (session.MaxShieldsHeld > maxShields) maxShields = session.MaxShieldsHeld;
                if (session.MaxRaidSteal > maxSteal) maxSteal = session.MaxRaidSteal;
                if (session.MinCoinsBalance < minCoins) minCoins = session.MinCoinsBalance;
                if (session.Reconcile() != 0) reconcileBad++;
                Check(firstUpgradePush == 1, "every player can build right after the first push");
            }

            worldCompleteDays.Sort();
            var medianComplete = worldCompleteDays.Count == 0 ? 999 : Median(worldCompleteDays);
            Console.WriteLine("  economy: " + players + " players x " + days + " days; upgrades " + upgradesTotal + "; world complete " +
                              (100.0 * worldCompleteDays.Count / players).ToString("0.0", CultureInfo.InvariantCulture) + "%, median day " +
                              medianComplete.ToString("0.0", CultureInfo.InvariantCulture) + "; max meaningful gap " + maxMeaningfulGap +
                              "; max big-moment gap " + maxBigGap + "; max visible gap " + maxVisibleGap + "; first raid/shield/relic max push " +
                              firstRaidMax + "/" + firstShieldMax + "/" + firstRelicMax);
            var flow = faucets[0] + faucets[1] + faucets[2] + faucets[3];
            Console.WriteLine("  coin sources bp: tumble " + faucets[0] * 10000 / flow + ", raids " + faucets[1] * 10000 / flow + ", quests/events " + faucets[2] * 10000 / flow + ", gifts " + faucets[3] * 10000 / flow +
                              "; attacks per player " + (attacks / (double)players).ToString("0.0", CultureInfo.InvariantCulture) + "; gems per player " + gems / players);
            var bands = config.acceptance.coinFlowBandsBp;
            var bandList = new[] { bands.tumble, bands.raid, bands.questsEvents, bands.giftsAds };
            for (var f = 0; f < 4; f++) Check(faucets[f] * 10000 / flow >= bandList[f][0] && faucets[f] * 10000 / flow <= bandList[f][1], "coin source " + f + " within its band");
            Check(attacks >= players * 5, "rivals really attack");
            Check(gems / players >= 150, "gems are earned by playing");
            Check(Array.IndexOf(config.pity.bigMoments, TumbleOutcomes.Jackpot) >= 0, "big moments list configured");
            Check(maxMeaningfulGap <= config.pity.meaningfulWithinPushes - 1, "max meaningful gap within pity");
            Check(maxBigGap <= config.acceptance.maxPushesBetweenBigMoments, "max big-moment gap within acceptance");
            Check(maxVisibleGap <= config.acceptance.maxPushesWithoutVisibleProgress, "max visible gap within acceptance");
            Check(firstRaidMax > 0 && firstRaidMax <= config.pity.firstRaidWithinPushes, "first raid within pity");
            Check(firstShieldMax > 0 && firstShieldMax <= config.pity.firstShieldWithinPushes, "first shield within pity");
            Check(firstRelicMax > 0 && firstRelicMax <= config.pushes.ftuePushes, "first relic in first session");
            Check(firstUpgradeWithin2 == players, "all players upgrade within the configured pushes");
            Check(maxShields <= config.shields.cap, "shield cap holds");
            Check(maxSteal <= config.rivals.stealCapCoins, "raid cap holds");
            Check(minCoins >= 0, "no negative wallet");
            Check(reconcileBad == 0, "coin faucets minus sinks equal balances");
            Check(worldCompleteDays.Count * 2 >= players, "at least half complete the world in 14 days");
            var minDays = config.acceptance.worldCompletionMedianDaysMinTenths > 0 ? config.acceptance.worldCompletionMedianDaysMinTenths / 10.0 : config.acceptance.worldCompletionMedianDaysMin;
            var maxDays = config.acceptance.worldCompletionMedianDaysMaxTenths > 0 ? config.acceptance.worldCompletionMedianDaysMaxTenths / 10.0 : config.acceptance.worldCompletionMedianDaysMax;
            Check(medianComplete <= maxDays, "median world completion within acceptance max");
            Check(medianComplete >= minDays, "median world completion within acceptance min");
        });

        Test("ECONOMY-UNITY-02 goal rewards grow with the worlds and the wallet still adds up", () =>
        {
            var config = LoadConfig(configPath);
            var session = new PrototypeSession(config, 5u, () => new DateTime(2027, 1, 4, 9, 0, 0, DateTimeKind.Utc));
            Check(session.GoalCoins(1000) == 1000, "the first world pays the listed prize");
            session.Kingdom.SetWorldIndex(5);
            Check(session.GoalCoins(1000) == 1000 + (50 * config.tour.goalBonusPercent), "the sixth world pays more");
            var before = session.Coins;
            var claim = session.ClaimStreak();
            Check(claim.ok && claim.coins == session.GoalCoins(config.streaks.days[0].coins) && session.Coins - before == claim.coins, "the claim pays what the screen shows");
            Check(session.Reconcile() == 0, "coins add up");
        });

        Test("CHARGE-UNITY-01 meter increments, charged push uses the charged table and priority holds", () =>
        {
            var config = LoadConfig(configPath);
            var session = new PrototypeSession(config, 5u);
            for (var i = 1; i <= 5; i++)
            {
                var push = session.Push(LaneIds.Fortune);
                Check(push.ok, "push " + i + " ok");
                Check(!push.charged, "push " + i + " is not charged");
                Check(session.Charge == Math.Min(config.charge.max, i), "charge after push " + i);
            }

            Check(session.Charge == config.charge.max, "charge at max after five pushes");
            session.RefillPushes();
            var chargedResult = session.Push(LaneIds.Fortune);
            Check(chargedResult.ok, "charged push ok");
            Check(chargedResult.charged, "sixth push is charged");
            Check(session.Charge == 1, "charge restarts at one segment after use");
            var hasCharge = false;
            var hasChargedChain = false;
            foreach (var ev in chargedResult.timeline)
            {
                if (ev.kind == "charge") hasCharge = true;
                if (ev.kind == "charged_chain") hasChargedChain = true;
            }

            Check(hasCharge && hasChargedChain, "charged timeline has charge and charged_chain");
            Check(session.ChargedPushes == 1, "charged push counted");

            var ftueWins = TumbleOutcomeResolver.Resolve(config, LaneIds.Fortune, new TumbleResolverState(), new SeededRng(3u), 2, true);
            Check(ftueWins == TumbleOutcomes.CoinsMedium, "FTUE precedence over charged table");

            foreach (var lane in config.lanes)
            {
                var rng = new SeededRng(123u);
                var big = 0;
                var samples = 4000;
                for (var i = 0; i < samples; i++)
                {
                    var state = new TumbleResolverState { totalPushes = 10, everRaid = true, everShield = true, pushesSinceMeaningful = 0, pushesSinceBigMoment = 0 };
                    var outcome = TumbleOutcomeResolver.Resolve(config, lane.id, state, rng, 0, true);
                    if (TumbleOutcomes.IsBigMoment(outcome)) big++;
                }

                Check(big * 10000 / samples >= config.acceptance.chargedBigMomentRateMinBp, lane.id + " charged big-moment rate above band");
            }
        });

        Test("RAIDCHOICE-UNITY-01 tokens offer three targets, auto-resolve and revenge bonus expires", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 3u, () => now);
            session.Push(LaneIds.Fortune);
            session.Push(LaneIds.Fortune);
            var raid = session.Push(LaneIds.Fortune);
            Check(raid.outcome == TumbleOutcomes.Raid, "push 3 is raid");
            Check(raid.rewards.raidToken && !raid.rewards.raid, "raid outcome grants a token");
            Check(session.HasPendingToken && session.PendingTokenKind == "raid", "pending raid token");
            var targets = session.RaidTargets();
            Check(targets.Count == config.raid.targetChoiceCount, "three targets offered");
            var recommended = targets.Find(t => t.recommended);
            var other = targets.Find(t => !t.recommended);
            Check(recommended != null && other != null, "recommended and alternate targets");
            Check(targets.TrueForAll(t => t.sparring), "all targets labeled Sparring");
            var before = session.Coins;
            var launch = session.ResolveRaid(other.id);
            Check(launch.ok && launch.targetId == other.id && launch.sparring, "chosen target resolved");
            Check(session.Coins == before + launch.stolen, "raid coins paid once");
            Check(!session.HasPendingToken, "token consumed");
            Check(launch.stolen <= config.rivals.stealCapCoins, "steal cap holds");
            Check(DominoRush.Features.Raid.StokeMath.BonusBp(1000, 1080) == 10000 && DominoRush.Features.Raid.StokeMath.BonusBp(1000, 1081) == 5000, "stoke perfect edge");
            Check(DominoRush.Features.Raid.StokeMath.BonusBp(1000, 750) == 5000 && DominoRush.Features.Raid.StokeMath.BonusBp(1000, 500) == 2000 && DominoRush.Features.Raid.StokeMath.BonusBp(1000, 499) == 0, "stoke great, good, miss");
            Check(DominoRush.Features.Raid.StokeMath.BonusBp(600, 100) == 0 && DominoRush.Features.Raid.StokeMath.BonusBp(1900, 2001) == 0, "stoke rejects instant and late taps");
            for (var stokeRaid = 0; stokeRaid < 50; stokeRaid++) { var t = DominoRush.Features.Raid.StokeMath.TargetMs(stokeRaid); Check(t >= 500 && t < 1800, "stoke target reachable"); }

            var auto = new PrototypeSession(config, 3u, () => now);
            auto.Push(LaneIds.Fortune);
            auto.Push(LaneIds.Fortune);
            auto.Push(LaneIds.Fortune);
            var wreck = new PrototypeSession(config, 8u, () => now);
            wreck.Push(LaneIds.Fortune);
            wreck.Push(LaneIds.Fortune);
            wreck.Push(LaneIds.Fortune);
            Check(wreck.HasPendingToken, "wreck session has token");
            var tokenKind = wreck.PendingTokenKind;
            var targetId = wreck.RaidTargets().Find(t => t.recommended).id;
            wreck.RefillPushes();
            wreck.Push(LaneIds.Relics);
            Check(!wreck.HasPendingToken, "pending token auto-resolved on next push");
            Check(tokenKind == "raid" ? wreck.RaidsLaunched >= 1 : wreck.WreckShieldBreaks + wreck.WreckDamages >= 1, "auto-resolved target counted");

            var revenge = new PrototypeSession(config, 3u, () => now);
            Check(!revenge.SimulateIncomingWreck().ok && !revenge.RevengeActive, "nothing built, nothing attacked");
            revenge.Push(LaneIds.Fortune);
            Check(revenge.TryUpgradeLandmark(0).ok, "first landmark built");
            revenge.Push(LaneIds.Fortune);
            revenge.Push(LaneIds.Fortune);
            var incoming = revenge.SimulateIncomingWreck();
            Check(incoming.revengeGranted && incoming.attackerId != null, "incoming hit grants revenge");
            Check(revenge.RevengeActive && revenge.RevengeTargetId == incoming.attackerId, "revenge active on attacker");
            var revengeTarget = revenge.RaidTargets().Find(t => t.revenge);
            Check(revengeTarget != null && revengeTarget.id == incoming.attackerId, "target marked revenge");
            var bonusLaunch = revenge.ResolveRaid(incoming.attackerId);
            Check(bonusLaunch.ok && bonusLaunch.revenge && bonusLaunch.bonusCoins > 0, "revenge raid pays bonus");
            Check(bonusLaunch.baseStolen <= config.rivals.stealCapCoins, "the cap limits what leaves the vault");

            now = now.AddHours(config.raid.revengeHours + 1);
            Check(!revenge.RevengeActive, "revenge expires after configured hours");
            revenge.RefillPushes();
            var expired = new PrototypeSession(config, 12u, () => now);
            expired.Push(LaneIds.Fortune);
            expired.TryUpgradeLandmark(0);
            Check(expired.SimulateIncomingWreck().ok && expired.RevengeActive, "attack grants revenge");
            now = now.AddHours(config.raid.revengeHours + 1);
            Check(!expired.RevengeActive, "expired revenge target is not active");
        });

        Test("TIMELINE-UNITY-02 compressed timings, ordered events and charged chain length", () =>
        {
            var config = LoadConfig(configPath);
            var outcomes = new[] { TumbleOutcomes.CoinsSmall, TumbleOutcomes.Raid, TumbleOutcomes.Jackpot };
            foreach (var outcome in outcomes)
            {
                var result = new TumbleResult
                {
                    ok = true,
                    outcome = outcome,
                    lane = LaneIds.Fortune,
                    charged = outcome == TumbleOutcomes.Raid,
                    rewards = new TumbleRewardSummary { coins = 100, raidToken = outcome == TumbleOutcomes.Raid, raidTargetId = "sparring-1" },
                };
                var timeline = TumbleTimelineBuilder.Build(config, LaneIds.Fortune, result);
                Check(timeline[0].kind == "lineup" && Math.Abs(timeline[0].t) < 0.0001f, outcome + " lineup at 0");
                var chain = Array.Find(timeline, e => e.kind == "chain");
                Check(chain != null && Math.Abs(chain.t - 0.12f) < 0.0001f, outcome + " chain at 0.12");
                Check(chain.stones == TumbleTimelineBuilder.CourseStones, outcome + " topples the whole line");
                Check(Math.Abs(chain.duration - 2f) < 0.0001f, outcome + " same chain length for every outcome");
                var banner = Array.Find(timeline, e => e.kind == "outcome_banner");
                Check(banner != null && banner.t > chain.t + chain.duration, outcome + " banner after the last stone");
                var settled = timeline[timeline.Length - 1];
                Check(settled.kind == "settled" && Math.Abs(settled.t - 2.85f) < 0.0001f, outcome + " settled at 2.85");
                for (var i = 1; i < timeline.Length; i++) Check(timeline[i].t >= timeline[i - 1].t, outcome + " ordered");
                Check(Array.Exists(timeline, e => e.kind == "charge") == result.charged, outcome + " charge event matches charged flag");
                var prompt = Array.Find(timeline, e => e.kind == "raid_prompt");
                if (outcome == TumbleOutcomes.Raid) Check(prompt != null && prompt.sparring, "raid prompt labeled sparring");
            }
        });

        Test("COMBO-UNITY-01 hidden elements are dealt at random, a tap is judged once, and runs pay more", () =>
        {
            var config = LoadConfig(configPath);
            var rules = config.combo;
            Func<int[], float[], ElementCombo> play = (elements, offsets) =>
            {
                var c = new ElementCombo(rules, elements);
                for (var b = 0; b < offsets.Length; b++) c.Tap(ElementCombo.BeatAt(b) + offsets[b]);
                c.Expire(TumbleTimelineBuilder.ChainSeconds + 1f);
                return c;
            };
            var onTime = new float[4];
            var taps = 4 * rules.perfectCoins;
            Check(ElementCombo.BeatAt(3) < TumbleTimelineBuilder.ChainSeconds && ElementCombo.BeatAt(0) > 0.3f, "all beats fall inside the chain");
            Check(play(new[] { 2, 0, 3, 1 }, onTime).IsHarmony && play(new[] { 2, 0, 3, 1 }, onTime).Coins() == taps + rules.harmonyCoins, "four different make a harmony");
            Check(play(new[] { 1, 0, 1, 0 }, onTime).Coins() == taps, "no run, no bonus");
            Check(play(new[] { 1, 1, 0, 2 }, onTime).Coins() == taps + rules.pairCoins, "pair");
            Check(play(new[] { 1, 1, 0, 0 }, onTime).Coins() == taps + 2 * rules.pairCoins, "two pairs");
            Check(play(new[] { 2, 3, 3, 3 }, onTime).Coins() == taps + rules.tripleCoins, "three in a row");
            var four = play(new[] { 3, 3, 3, 3 }, new[] { 0f, 0.07f, -0.07f, 0f });
            int last;
            Check(four.Coins() == taps + rules.fourCoins && four.LongestRun(out last) == 4 && last == 3, "four in a row");
            var good = play(new[] { 1, 0, 1, 0 }, new[] { 0.16f, -0.16f, 0.1f, 0.1f });
            Check(good.Grade(0) == ComboGrade.Good && good.Coins() == 4 * rules.goodCoins, "good taps");
            var late = play(new[] { 3, 3, 3, 3 }, new[] { 0f, 0.2f, 0f, 0f });
            Check(late.Grade(1) == ComboGrade.Miss && late.Coins() == 3 * rules.perfectCoins + rules.pairCoins, "a miss breaks the run");
            Check(play(new[] { 3, 3, 3, 3 }, new float[0]).Coins() == 0, "no taps pay nothing");
            var mash = new ElementCombo(rules, new[] { 3, 3, 3, 3 });
            for (var t = 0f; t < TumbleTimelineBuilder.ChainSeconds; t += 0.05f) mash.Tap(t);
            Check(mash.Coins() == 0, "hammering pays nothing");
            Check(new ElementCombo(rules, new int[4]).Tap(0.05f) == -1, "a double tap on PUSH does not spend the first beat");

            var counts = new int[5];
            var harmonies = 0;
            for (var push = 1; push <= 4000; push++)
            {
                var c = play(ElementCombo.Deal(77u, push), onTime);
                counts[c.LongestRun(out last)]++;
                if (c.IsHarmony) harmonies++;
            }

            Console.WriteLine("  combo of 4000 pushes: no run " + counts[1] + ", pair " + counts[2] + ", three " + counts[3] + ", four " + counts[4] + ", harmony " + harmonies);
            Check(Math.Abs(counts[1] - 1687) < 200 && Math.Abs(counts[2] - 1875) < 200 && Math.Abs(counts[3] - 375) < 90 && Math.Abs(counts[4] - 63) < 40 && Math.Abs(harmonies - 375) < 90, "runs come as often as chance says");

            var session = new PrototypeSession(config, 5u);
            Check(session.ClaimCombo(four) == 0, "no push, no combo");
            session.Push(LaneIds.Fortune);
            var before = session.Coins;
            var paid = four.Coins() + (session.LastResult.rewards.coins * four.Percent() / 100);
            Check(four.Percent() == (4 * rules.perfectPercent) + rules.fourPercent && paid > four.Coins(), "a combo raises what the push paid");
            Check(session.ClaimCombo(four) == paid && session.Coins == before + paid, "combo pays");
            Check(session.ClaimCombo(four) == 0 && session.Reconcile() == 0, "combo pays once and coins reconcile");
        });

        Test("MATERIALS-UNITY-01 from the second world on, a landmark takes shields and relic dust, and nothing is taken when one is missing", () =>
        {
            var config = LoadConfig(configPath);
            foreach (var number in config.materials.shields) Check(number <= config.shields.cap, "the wallet can hold the shields");
            var session = new PrototypeSession(config, 5u);
            Check(session.Kingdom.Landmarks.All(l => { l.step = 2; var s = session.Kingdom.ShieldsFor(l); l.step = 3; var d = session.Kingdom.DustFor(l); l.step = 0; return s + d == 0; }), "the first world costs coins only");

            var kingdom = new KingdomState(config);
            foreach (var l in kingdom.Landmarks) l.step = l.steps.Length;
            Check(kingdom.AdvanceWorld(), "second world");
            var landmark = kingdom.Landmarks[0];
            var coins = 1000000;
            Check(kingdom.TryUpgrade(0, ref coins, 0, 0).ok && kingdom.TryUpgrade(0, ref coins, 0, 0).ok, "two steps for coins");
            var before = coins;
            var refused = kingdom.TryUpgrade(0, ref coins, 0, 0);
            Check(!refused.ok && refused.error == "NotEnoughShields" && coins == before && landmark.step == 2, "no shield, no step, no coins lost");
            var third = kingdom.TryUpgrade(0, ref coins, 1, 0);
            Check(third.ok && third.shields == config.materials.shields[1] && third.dust == 0, "the third step takes shields");
            var need = config.materials.dust[1];
            Check(kingdom.TryUpgrade(0, ref coins, 2, need - 1).error == "NotEnoughDust" && kingdom.CheapestAffordableIndex(coins, 2, need - 1) != 0, "one dust short");
            var fourth = kingdom.TryUpgrade(0, ref coins, 2, need);
            Check(fourth.ok && fourth.dust == need && fourth.landmarkCompleted, "the last step takes dust");

            var old = new KingdomState(new TumbleConfig { worlds = config.worlds });
            old.Landmarks[0].step = 2;
            Check(old.ShieldsFor(old.Landmarks[0]) == 0, "a config without materials costs coins only");
        });

        Test("STORM-UNITY-01 good taps fill an element, a full one takes the next line, and the meter is saved", () =>
        {
            var config = LoadConfig(configPath);
            var session = new PrototypeSession(config, 5u);
            Func<bool, ElementCombo> push = tap =>
            {
                session.TopUpPushes(1);
                session.Push(LaneIds.Fortune);
                var c = session.DealCombo();
                for (var b = 0; tap && b < ElementCombo.Beats; b++) c.Tap(ElementCombo.BeatAt(b));
                session.ClaimCombo(c);
                return c;
            };
            push(false);
            Check(session.ElementEnergy.Sum() == 0, "missed beats add nothing");
            var first = push(true);
            Check(session.ElementEnergy.Sum() == 8 && !first.IsStorm, "four perfect taps add two each");
            var pushes = 2;
            while (session.StormElement < 0) { push(true); pushes++; }
            Console.WriteLine("  first storm after " + pushes + " pushes");
            var element = session.StormElement;
            Check(session.ElementEnergy[element] == config.combo.stormEnergy, "a meter stops when it is full");

            var loaded = new PrototypeSession(config, 5u);
            loaded.RestoreState(session.CaptureState());
            Check(loaded.ElementEnergy.SequenceEqual(session.ElementEnergy) && loaded.StormElement == element, "energy survives a save");

            var skipped = push(false);
            Check(skipped.IsStorm && session.StormElement == element, "a storm nobody tapped is not lost");
            session.StormSaved = true;
            Check(!session.DealCombo().IsStorm && PrototypeSession.FromSave(config, session.CaptureState()).StormSaved, "a saved storm waits for the player");
            session.StormSaved = false;
            var storm = push(true);
            Check(storm.IsStorm && Enumerable.Range(0, 4).All(b => storm.Element(b) == element), "the whole line is one element");
            Check(storm.Coins() == (4 * config.combo.perfectCoins) + config.combo.fourCoins && session.ElementEnergy[element] == 0, "it pays four in a row and empties the meter");

            var rules = config.combo;
            Func<int[], bool> oneMore = elements =>
            {
                var c = new ElementCombo(rules, elements);
                for (var b = 0; b < 3; b++) c.Tap(ElementCombo.BeatAt(b));
                return c.OneMore;
            };
            Check(oneMore(new[] { 2, 2, 2, 2 }) && oneMore(new[] { 0, 1, 2, 3 }) && !oneMore(new[] { 2, 2, 2, 1 }) && !oneMore(new[] { 0, 1, 2, 2 }), "one more only when the last stone completes a set");
        });

        Test("REGEN-UNITY-01 push regeneration and daily gift use the injected clock", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 11u, () => now);
            session.Push(LaneIds.Fortune);
            session.Push(LaneIds.Fortune);
            session.Push(LaneIds.Fortune);
            Check(session.Pushes == config.pushes.start - 3, "three pushes spent");
            Check(session.SecondsToNextPush() == config.pushes.regenMinutes * 60, "fresh timer is one regen period");
            now = now.AddMinutes(config.pushes.regenMinutes - 1);
            session.ApplyRegen();
            Check(session.Pushes == config.pushes.start - 3, "no push before the period elapses");
            now = now.AddMinutes(1);
            session.ApplyRegen();
            Check(session.Pushes == config.pushes.start - 2, "one push regenerated after 20 minutes");
            now = now.AddHours(5);
            session.ApplyRegen();
            Check(session.Pushes == config.pushes.capacity, "regen caps at capacity");
            Check(session.SecondsToNextPush() == 0, "timer zero at capacity");
            var giftBefore = session.LastGiftUtc;
            var revisionBefore = session.Revision;
            Check(!session.TryDailyGift(), "a full wallet does not use up the daily gift");
            Check(session.LastGiftUtc == giftBefore && session.DailyGiftCount == 0 && session.Revision == revisionBefore, "the refused gift changes nothing");
            session.Push(LaneIds.Fortune);
            Check(session.TryDailyGift(), "daily gift claimed once there is room");
            Check(session.Pushes == config.pushes.capacity, "daily gift adds the push");
            Check(session.DailyGiftCount == 1, "daily gift counted");
            Check(!session.TryDailyGift(), "daily gift not repeatable within the window");
            session.Push(LaneIds.Fortune);
            var before = session.Pushes;
            Check(before == config.pushes.capacity - 1, "push after gift");
            now = now.AddHours(config.dailies.minHoursForGift + 1);
            Check(session.TryDailyGift(), "next gift after window");
            Check(session.Pushes == config.pushes.capacity, "gift caps at capacity");
        });

        Test("SAVE-UNITY-01 profile round-trip, checksum corruption and corrupt-file fallback", () =>
        {
            var config = LoadConfig(configPath);
            var session = new PrototypeSession(config, 42u);
            for (var i = 0; i < 5; i++) session.Push(i % 2 == 0 ? LaneIds.Fortune : LaneIds.Relics);
            session.RefillPushes();
            session.Push(LaneIds.Relics);
            var upgradeIndex = session.CheapestBuildable();
            if (upgradeIndex >= 0) session.TryUpgradeLandmark(upgradeIndex);
            var data = session.CaptureState();
            var text = SaveCodec.Encode(data);
            SaveData decoded;
            string error;
            Check(SaveCodec.TryDecode(text, out decoded, out error), "encoded save decodes: " + error);
            Check(!SaveCodec.TryDecode(text.Replace("\"checksum\":\"", "\"checksum\":\"0"), out decoded, out error), "tampered checksum is rejected");
            var restored = PrototypeSession.FromSave(config, data);
            Check(restored.Coins == session.Coins, "coins restored");
            Check(restored.Pushes == session.Pushes, "pushes restored");
            Check(restored.Shields == session.Shields, "shields restored");
            Check(restored.Charge == session.Charge, "charge restored");
            Check(restored.Album.UniqueCards == session.Album.UniqueCards, "cards restored");
            Check(restored.Kingdom.WorldIndex == session.Kingdom.WorldIndex, "world restored");
            Check(restored.Raids.Rivals.Count == session.Raids.Rivals.Count && restored.Raids.Rivals[0].vault == session.Raids.Rivals[0].vault, "rivals restored");
            Check(restored.Reconcile() == session.Reconcile(), "reconciliation preserved");
            Check(restored.TotalPushes == session.TotalPushes, "total pushes restored");

            var dir = Path.Combine(Path.GetTempPath(), "domino-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LocalSaveStore(dir);
                var fresh = store.Load();
                Check(fresh.fresh && fresh.data != null, "missing file yields a fresh profile");
                store.Save(data);
                var loaded = store.Load();
                Check(!loaded.fresh && !loaded.corrupt && loaded.data.GetInt("coins") == session.Coins, "save/load round-trip");
                File.WriteAllText(store.FilePath, "not a valid save");
                var corrupt = store.Load();
                Check(corrupt.fresh && corrupt.corrupt && !string.IsNullOrEmpty(corrupt.warning), "corrupt file falls back to fresh profile with warning");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        });

        Test("SAVE-UNITY-02 the random stream continues after a reload and old saves fall back to the seed", () =>
        {
            var config = LoadConfig(configPath);
            var session = new PrototypeSession(config, 42u);
            for (var i = 0; i < 12; i++)
            {
                session.RefillPushes();
                session.Push(LaneIds.Fortune);
            }

            SaveData saved;
            string error;
            Check(SaveCodec.TryDecode(SaveCodec.Encode(session.CaptureState()), out saved, out error), "save decodes: " + error);
            var restored = PrototypeSession.FromSave(config, saved);
            for (var i = 0; i < 20; i++) Check(restored.Rng.NextUInt() == session.Rng.NextUInt(), "draw " + i + " continues after the reload");

            foreach (var damaged in new[] { null, "junk", "-1", "4294967296" })
            {
                if (damaged == null) saved.values.Remove("rngState"); else saved.values["rngState"] = damaged;
                var old = PrototypeSession.FromSave(config, saved);
                Check(old.Coins == session.Coins && old.TotalPushes == session.TotalPushes, "old save keeps its progress");
                Check(old.Rng.NextUInt() == new SeededRng(42u).NextUInt(), "missing or damaged rng state falls back to the seed");
            }

            Check(SeededRng.NewSeed() != SeededRng.NewSeed(), "new profiles get their own seed");
        });

        Test("SAVE-UNITY-03 an unreadable or newer save is never overwritten", () =>
        {
            var config = LoadConfig(configPath);
            var data = new PrototypeSession(config, 42u).CaptureState();
            data.SetInt("coins", 777);
            var dir = Path.Combine(Path.GetTempPath(), "domino-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                new LocalSaveStore(dir).Save(data);
                var store = new LocalSaveStore(dir);
                var original = File.ReadAllText(store.FilePath);
                using (new FileStream(store.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var locked = store.Load();
                    Check(locked.fresh && !string.IsNullOrEmpty(locked.warning), "locked save yields a fresh profile with a warning");
                }

                Check(SaveRefused(store), "saving is refused after a failed read");
                Check(File.ReadAllText(store.FilePath) == original, "the real save is untouched");
                Check(store.Load().data.GetInt("coins") == 777, "the next launch loads the real save");
                store.Save(data);

                var newer = new SaveData { version = SaveData.CurrentVersion + 1 };
                newer.SetInt("coins", 888);
                original = SaveCodec.Encode(newer);
                File.WriteAllText(store.FilePath, original);
                Check(store.Load().fresh, "newer save yields a fresh profile");
                Check(SaveRefused(store), "saving is refused over a newer save");
                Check(File.Exists(store.FilePath) && File.ReadAllText(store.FilePath) == original, "the newer save stays in place for the updated game");

                File.Delete(store.FilePath);
                store.Save(data);
                Check(store.Load().data.GetInt("coins") == 777, "an explicit reset makes saving work again");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        });

        Test("DET-UNITY-02 replay hash is stable for the same seed and action sequence", () =>
        {
            var config = LoadConfig(configPath);
            var a = new PrototypeSession(config, 77u);
            var b = new PrototypeSession(config, 77u);
            var hashes = new List<string>();
            for (var i = 0; i < 8; i++)
            {
                if (a.Pushes <= 0) a.RefillPushes();
                if (b.Pushes <= 0) b.RefillPushes();
                var lane = i % 2 == 0 ? LaneIds.Fortune : LaneIds.Guard;
                var ra = a.Push(lane);
                var rb = b.Push(lane);
                Check(!string.IsNullOrEmpty(ra.replayHash), "hash present");
                Check(ra.replayHash == rb.replayHash, "same seed same replay hash");
                hashes.Add(ra.replayHash);
            }

            Check(hashes.Count == 8, "eight hashed pushes");
        });
        Test("META-QUESTS-01 daily and weekly quests reduce events, claim once and roll over", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 21u, () => now);
            session.Tick();
            var slots = session.Quests.DailySlots();
            Check(slots.Count == config.quests.dailySlots, "three daily slots");
            var ids = new HashSet<string>();
            foreach (var slot in slots) Check(ids.Add(slot.id), "daily quests are distinct");
            Check(session.ClaimDailyQuest(0).error == "NotReady", "unfinished quest is not claimable");
            session.Quests.Record("pushes", 8);
            session.Quests.Record("upgrades", 5);
            session.Quests.Record("raidsOrWrecks", 5);
            session.Quests.Record("chargedPushes", 5);
            session.Quests.Record("bigMoments", 5);
            session.Quests.Record("buildWins", 5);
            var gemsBefore = session.Gems;
            var questGems = 0;
            foreach (var slot in slots) questGems += slot.gems;
            var coinsBefore = session.Coins;
            var cardsBefore = session.Album.UniqueCards + session.Album.Duplicates;
            var shieldsBefore = session.Shields;
            var claimedCount = 0;
            for (var i = 0; i < slots.Count; i++)
            {
                var claim = session.ClaimDailyQuest(i);
                Check(claim.ok, "daily claim " + i + ": " + claim.error);
                claimedCount++;
                Check(!session.ClaimDailyQuest(i).ok, "daily claim is idempotent");
            }

            Check(claimedCount == slots.Count, "all daily quests claimed");
            Check(session.Coins > coinsBefore, "quest coins paid");
            Check(session.Gems == gemsBefore + questGems, "quest gems paid");
            Check(session.Album.UniqueCards + session.Album.Duplicates >= cardsBefore, "quest cards issued");
            Check(session.Reconcile() == 0, "quest rewards reconcile");
            var weekly = session.Quests.WeeklySlot();
            Check(!session.ClaimWeeklyQuest().ok, "weekly quest is not ready yet");
            session.Quests.Record("pushes", config.quests.weekly[0].target);
            var weeklyClaim = session.ClaimWeeklyQuest();
            Check(weeklyClaim.ok && weeklyClaim.coins == config.quests.weekly[0].coins, "weekly claim pays");
            Check(!session.ClaimWeeklyQuest().ok, "weekly claim is idempotent");

            now = now.AddDays(1);
            session.Tick();
            var nextSlots = session.Quests.DailySlots();
            Check(nextSlots.TrueForAll(s => !s.claimed), "daily claims reset on the next day");
            Check(session.Quests.WeeklySlot().claimed, "weekly claim persists within the same week");
            Check(session.Reconcile() == 0, "ledger reconciles after rollover");
        });

        Test("META-STREAK-01 seven-day chest advances, falls back one step on a missed day and persists", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 22u, () => now);
            var first = session.ClaimStreak();
            Check(first.ok && first.day == 1 && first.coins == config.streaks.days[0].coins, "day 1 pays coins");
            Check(!session.ClaimStreak().ok, "second claim same day is refused");
            now = now.AddDays(1);
            var second = session.ClaimStreak();
            Check(second.ok && second.day == 2 && second.push == config.streaks.days[1].push, "day 2 pays a push");
            now = now.AddDays(2);
            var afterMiss = session.ClaimStreak();
            Check(afterMiss.ok && afterMiss.day == 2, "a missed day falls back one step (got day " + afterMiss.day + ")");
            Check(session.Reconcile() == 0, "streak rewards reconcile");
            var saved = session.CaptureState();
            var restored = PrototypeSession.FromSave(config, saved);
            Check(restored.Streak.NextDay == session.Streak.NextDay, "streak restored");

            session.Push(LaneIds.Fortune);
            now = now.AddDays(30); // the device clock is set ahead, then corrected
            session.ClaimStreak();
            while (session.Pushes >= config.pushes.capacity) session.Push(LaneIds.Fortune);
            Check(session.TryDailyGift(), "gift taken on the wrong date");
            now = now.AddDays(-30);
            session.Tick();
            session.Push(LaneIds.Fortune);
            now = now.AddDays(1).AddHours(1);
            session.Tick();
            Check(session.Streak.CanClaim(now), "a corrected clock does not lock the streak");
            while (session.Pushes >= config.pushes.capacity) session.Push(LaneIds.Fortune);
            Check(session.TryDailyGift(), "a corrected clock does not lock the daily gift");
        });

        Test("META-EVENTS-01 Tumble Rush points, milestones, kill switch and Vault Raid double", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 1, 5, 10, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 23u, () => now);
            session.Tick();
            var active = session.Events.ActiveSlot(now);
            Check(active != null && active.id == "tumble-rush", "Tumble Rush active in its 48h window");
            Check(active.points == 0, "event starts at zero");
            var push1 = session.Push(LaneIds.Fortune);
            Check(session.Events.ActiveSlot(now).points >= config.events[0].pointsPerPush, "push adds event points");
            var push2 = session.Push(LaneIds.Fortune);
            var push3 = session.Push(LaneIds.Fortune);
            var slot = session.Events.ActiveSlot(now);
            Check(slot.points >= 30, "three pushes add points");
            var firstMilestone = session.ClaimEventMilestone(0, 0);
            Check(firstMilestone.ok && firstMilestone.coins == config.events[0].milestoneCoins[0], "first milestone claimable at 50 points");
            Check(!session.ClaimEventMilestone(0, 0).ok, "milestone claim is idempotent");
            var topIndex = session.Events.ActiveSlot(now).milestones.Length - 1;
            Check(session.ClaimEventMilestone(0, topIndex).error == "NotReady", "top milestone below points is not claimable");
            for (var i = 0; i < 9; i++)
            {
                session.Events.RecordPush(new TumbleResult { ok = true, outcome = TumbleOutcomes.Jackpot, bigMoment = true, charged = true, rewards = new TumbleRewardSummary() }, now);
            }

            var ready = session.Events.ActiveSlot(now);
            Check(ready.points >= ready.milestones[topIndex], "points accumulate for big and charged pushes");
            var coinsBefore = session.Coins;
            var claimed = session.ClaimEventMilestone(0, topIndex);
            Check(claimed.ok, "top milestone claimable after enough points: " + claimed.error);
            Check(session.Coins >= coinsBefore + config.events[0].milestoneCoins[config.events[0].milestoneCoins.Length - 1], "top milestone pays its configured coins");
            Check(!session.ClaimEventMilestone(0, topIndex).ok, "milestone claim is idempotent");
            Check(session.Reconcile() == 0, "event rewards reconcile");

            var disabled = LoadConfig(configPath);
            disabled.events[0].enabled = false;
            var off = new PrototypeSession(disabled, 23u, () => now);
            off.Tick();
            Check(off.Events.ActiveSlot(now) == null, "kill switch disables the event");
            Check(!off.ClaimEventMilestone(0, 0).ok, "disabled event cannot be claimed");

            var saturday = new DateTime(2026, 1, 17, 12, 0, 0, DateTimeKind.Utc);
            var weekend = new PrototypeSession(config, 24u, () => saturday);
            weekend.Tick();
            var weekendSlot = weekend.Events.ActiveSlot(saturday);
            Check(weekendSlot != null && weekendSlot.id == "vault-raid", "Vault Raid active on the weekend");
            Check(weekend.Events.VaultRaidDoubles(saturday, 0) && !weekend.Events.VaultRaidDoubles(saturday, config.events[1].doubleStealFirstRaids), "double steal limited to first three raids");
            weekend.Push(LaneIds.Fortune);
            weekend.Push(LaneIds.Fortune);
            weekend.Push(LaneIds.Fortune);
            var doubled = weekend.ResolveRaid(null);
            Check(doubled.ok && doubled.bonusCoins > 0, "weekend raid doubles the steal");
            Check(doubled.stolen == doubled.baseStolen * 2, "doubled means doubled, also for a full vault");
        });

        Test("META-PASS-01 thirty tiers, gem milestones, idempotent claims", () =>
        {
            var config = LoadConfig(configPath);
            var session = new PrototypeSession(config, 25u);
            Check(session.Pass.Tier == 0, "pass starts at tier 0");
            Check(!session.ClaimPassTier(1, false).ok, "tier needs xp");
            session.Pass.AddXp(config.pass.xpPerTier * 5);
            Check(session.Pass.Tier == 5, "tier 5 unlocked");
            var coinsBefore = session.Coins;
            var free = session.ClaimPassTier(1, false);
            Check(free.ok && free.coins == config.pass.freeTierCoins, "free tier pays");
            Check(session.Coins == coinsBefore + config.pass.freeTierCoins, "coins paid once");
            Check(!session.ClaimPassTier(1, false).ok, "free claim is idempotent");
            var gemsBefore = session.Gems;
            Check(session.ClaimPassTier(5, false).gems == config.pass.freeMilestoneGems && session.Gems == gemsBefore + config.pass.freeMilestoneGems, "every fifth tier pays gems");
            Check(session.ClaimPassTier(1, true).error == "PremiumLocked" && session.PurchaseSku("pass-premium").error == "UnknownSku", "the paid track does not exist without billing");
            Check(session.Pass.Tier <= config.pass.tiers, "tier capped at 30");
        });

        Test("META-GUILD-LEAGUE-01 preview guild actions and weekly league rewards", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            Check(new PrototypeSession(config, 26u, () => now).RequestGuildCard().error == "GuildDisabled", "the released game pays nothing for the sample guild");
            config.guild.enabled = true;
            var session = new PrototypeSession(config, 26u, () => now);
            Check(session.Guild.Label == "Guild Preview", "guild is labeled preview");
            Check(session.Guild.Roster().Count == config.guild.size, "guild roster size 20");
            var request = session.RequestGuildCard();
            Check(request.ok, "guild card request works");
            Check(!session.RequestGuildCard().ok, "one card request per day");
            var gift = session.GiftGuildCoins();
            Check(gift.ok && gift.coins == config.guild.requestCoins, "guild gift pays 50 coins");
            Check(!session.GiftGuildCoins().ok, "one gift per day");
            Check(!string.IsNullOrEmpty(session.Guild.QuickChat(0)), "canned quick chat");
            now = now.AddDays(1);
            session.Tick();
            Check(session.RequestGuildCard().ok, "guild actions reset next day");

            session.League.AddCrowns(400, now);
            var rank = session.League.Rank;
            Check(rank >= 1 && rank <= config.league.size, "league rank within bracket");
            Check(!session.League.RewardReady && session.ClaimLeagueReward().error == "NotReady", "no reward before the week is over");
            now = now.AddDays(7);
            session.Tick();
            Check(session.League.Crowns == 0, "league crowns reset next week");
            Check(session.League.RewardReady, "the finished week has a reward");
            var reloaded = PrototypeSession.FromSave(config, session.CaptureState(), () => now);
            Check(reloaded.League.PendingRank == session.League.PendingRank, "the waiting reward survives a restart");
            var claim = session.ClaimLeagueReward();
            Check(claim.ok && claim.rank >= rank && claim.coins == config.league.tierCoins[claim.tier], "league reward matches the final rank");
            Check(!session.ClaimLeagueReward().ok, "league reward is once per week");
            now = now.AddDays(7);
            session.Tick();
            Check(!session.League.RewardReady, "a week without crowns pays nothing");
        });

        Test("META-SHOP-01 the shop sells for earned gems only, with a spend cap and no ads", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 27u, () => now);
            foreach (var sku in config.shop.skus) Check(sku.gems > 0 && sku.priceCents == 0 && session.PurchaseSku(sku.id).error == "NotEnoughGems", sku.id + " needs gems");
            Check(session.PurchaseSku("starter-pack").error == "UnknownSku", "no money pack is offered");
            Check(config.ads.placements.Length == 0 && !config.ads.interstitials && session.WatchAd("ad-push").error == "UnknownPlacement", "no ads");

            var guarded = new PrototypeSession(config, 28u, () => now);
            guarded.AddGems(1000);
            var shieldSku = config.shop.skus.First(s => s.shields > 0);
            Check(guarded.PurchaseSku(shieldSku.id).ok && guarded.Shields == shieldSku.shields, "shields arrive");
            var gemsBefore = guarded.Gems;
            Check(guarded.PurchaseSku(shieldSku.id).error == "ShieldsFull" && guarded.Gems == gemsBefore, "shields that cannot be held are not sold");

            session.AddGems(1000);
            Check(session.PurchaseSku("push-refill").error == "PushesFull", "a refill for a full wallet is refused");
            Check(session.Gems == 1000 && session.Shop.SpendTodayGems == 0, "the refused refill costs no gems");
            session.Push(LaneIds.Fortune);
            Check(session.PurchaseSku("push-refill").ok && session.Gems == 980, "push refill spends 20 gems");
            Check(session.Pushes == config.pushes.capacity - 1 + 10, "the whole refill arrives, also above the capacity");
            session.ApplyRegen();
            Check(session.Pushes == config.pushes.capacity + 9, "the timer never takes pushes away");
            Check(PrototypeSession.FromSave(config, session.CaptureState(), () => now).Pushes == session.Pushes, "extra pushes survive a restart");
            var coins = session.Coins;
            Check(session.PurchaseSku("coins-pouch").ok && session.Coins == coins + config.shop.skus.First(s => s.id == "coins-pouch").coins, "coins for gems");
            Check(session.PurchaseSku("rocco-skin").ok && session.Shop.IsOwned("rocco-skin"), "cosmetic is owned");
            Check(session.PurchaseSku("rocco-skin").error == "AlreadyOwned", "one-time item cannot be bought twice");
            Check(session.PurchaseSku("golden-dominoes").ok && session.PurchaseSku("push-refill").error == "SpendCapReached", "daily spend cap blocks further gem spend");
            Check(session.Reconcile() == 0, "shop rewards reconcile");
        });

        Test("REL-AWAY-01 rivals earn and attack while the player is away", () =>
        {
            var config = LoadConfig(configPath);
            config.incoming.attackChanceBp = 10000;
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 31u, () => now);
            for (var i = 0; i < config.incoming.startAfterPushes - 1; i++) { session.RefillPushes(); session.Push(LaneIds.Fortune); }
            Check(session.TryUpgradeLandmark(0).ok, "a landmark stands");
            now = now.AddDays(1);
            session.Tick();
            Check(session.TakeIncomingReports().Count == 0, "beginners are left alone");
            session.RefillPushes();
            session.Push(LaneIds.Fortune);
            while (session.HasPendingToken) session.ResolvePendingOnRecommended();
            session.Tick();
            var vaults = new List<int>();
            foreach (var rival in session.Raids.Rivals) vaults.Add(rival.vault);

            // The way the game really resumes: a save, a pause, a load.
            var saved = session.CaptureState();
            now = now.AddHours(config.incoming.windowHours - 1);
            session = PrototypeSession.FromSave(config, saved, () => now);
            session.Tick();
            Check(session.TakeIncomingReports().Count == 0, "no attack inside the first window");
            var shields = session.Shields;
            now = now.AddDays(1);
            session.Tick();
            var reports = session.TakeIncomingReports();
            Check(reports.Count == Math.Min(config.incoming.maxPerReturn, shields + 1), "attacks are limited per return (got " + reports.Count + ")");
            Check(reports.FindAll(r => r.blocked).Count == Math.Min(shields, reports.Count) && session.Shields == shields - Math.Min(shields, reports.Count), "shields stop attacks first");
            Check(session.TakeIncomingReports().Count == 0, "a report is shown once");
            for (var i = 0; i < vaults.Count; i++) Check(session.Raids.Rivals[i].vault == Math.Min(config.rivals.profiles[i].vaultCapCoins, vaults[i] + config.rivals.profiles[i].vaultIncomePerDayCoins), "one day of income for " + config.rivals.profiles[i].name);
            foreach (var landmark in session.Kingdom.Landmarks) Check(!landmark.damaged || landmark.step > 0, "empty ground is never damaged");
            Check(session.Reconcile() == 0, "shield rewards reconcile");

            now = now.AddYears(-1);
            session.Tick();
            Check(session.TakeIncomingReports().Count == 0, "setting the clock back causes no attack");
        });

        Test("REL-PAID-01 no promised reward is lost: full shields, unclaimed prizes, a late puzzle and a wrong clock", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 21, 21, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 41u, () => now);
            session.AddGems(1000);
            session.PurchaseSku("shield-pair");
            for (var day = 1; day <= 5; day++)
            {
                var coins = session.Coins;
                var claim = session.ClaimStreak();
                Check(claim.ok && claim.day == day, "a claim every date, whatever the hour (day " + day + ")");
                if (config.streaks.days[day - 1].shield > 0) Check(claim.shield == 0 && claim.coins == config.rewards.shieldOverflowCoins && session.Coins == coins + claim.coins, "a shield that does not fit pays coins, and the claim says so");
                now = now.Date.AddDays(1).AddHours(day % 2 == 0 ? 21 : 7);
            }

            session.Tick();
            session.TakeIncomingReports();
            session.LatePay = new TumbleRewardSummary();
            while (session.Quests.DailySlots().Exists(q => !q.ready)) foreach (var metric in new[] { "pushes", "upgrades", "raidsOrWrecks", "chargedPushes", "bigMoments", "buildWins" }) session.Quests.Record(metric);
            var owed = session.Quests.DailySlots().Sum(q => q.coins);
            now = now.AddDays(1);
            session = PrototypeSession.FromSave(config, session.CaptureState(), () => now);
            session.Tick();
            Check(session.LatePay.coins >= owed && session.Reconcile() == 0, "yesterday's finished quests pay by themselves");
            var paid = session.LatePay.coins;
            session.Tick();
            Check(session.LatePay.coins == paid, "and only once");

            while (!session.Quests.DailySlots().Exists(q => q.metric == "buildWins")) { now = now.AddDays(1); session.Tick(); }
            now = now.AddDays(-1); // stands in for a phone that slept inside a puzzle
            session.Quests.EnsurePeriod(now);
            now = now.AddDays(1);
            session.RecordBuildResult("sv-01", 3, 0);
            Check(session.Quests.DailySlots().Exists(q => q.metric == "buildWins" && q.ready), "a puzzle won after midnight counts for the new day");

            var events = new EventBoard(config, new DateTime(2026, 1, 5, 10, 0, 0, DateTimeKind.Utc));
            events.RecordPush(new TumbleResult { ok = true, outcome = TumbleOutcomes.Jackpot, bigMoment = true, charged = true, rewards = new TumbleRewardSummary() }, new DateTime(2026, 1, 5, 10, 0, 0, DateTimeKind.Utc));
            events.Refresh(new DateTime(2026, 1, 8, 10, 0, 0, DateTimeKind.Utc));
            Check(events.Unpaid.Count == 1 && events.Unpaid[0].coins == config.events[0].milestoneCoins[0], "a reached milestone is owed when the event ends");

            var pass = new PassBoard(config);
            pass.SeasonEnded(now);
            pass.StartSeason(now.AddYears(1));
            Check(!pass.SeasonEnded(now) && pass.SeasonEnded(now.AddDays(config.pass.seasonDays)), "a corrected clock does not freeze the pass");
        });

        Test("REL-CHOICE-01 a full combo pays in the kind of its lane, every push pays, sets open with the worlds, a hard rival pays more", () =>
        {
            var config = LoadConfig(configPath);
            foreach (var lane in new[] { LaneIds.Fortune, LaneIds.Relics, LaneIds.Guard })
            {
                var session = new PrototypeSession(config, 42u);
                session.Push(lane);
                var cards = session.RelicsGranted;
                var shields = session.Shields;
                var combo = new ElementCombo(config.combo, new[] { 0, 1, 2, 3 });
                for (var b = 0; b < ElementCombo.Beats; b++) combo.Tap(ElementCombo.BeatAt(b));
                session.ClaimCombo(combo);
                Check(session.RelicsGranted - cards == (lane == LaneIds.Relics ? config.combo.laneGift : 0) && session.Shields - shields == (lane == LaneIds.Guard ? config.combo.laneGift : 0), lane + " gift");
                Check(session.Reconcile() == 0, "coins reconcile");
            }

            var album = new PrototypeSession(config, 43u);
            for (var i = 0; i < 200; i++) { album.TopUpPushes(1); Check(album.Push(LaneIds.Relics).rewards.coins > 0, "every push pays coins"); }
            Check(album.Album.LiveSets == 2 && album.Album.UniqueCards == 2 * config.album.cardsPerSet, "two sets in the first world");
            foreach (var l in album.Kingdom.Landmarks) l.step = l.steps.Length;
            album.AdvanceWorldIfComplete();
            foreach (var l in album.Kingdom.Landmarks) l.step = l.steps.Length;
            album.AdvanceWorldIfComplete();
            Check(album.Kingdom.WorldIndex == 2 && album.Album.LiveSets == 3, "the third world opens the third set");

            Func<int, int> haul = index =>
            {
                var session = new PrototypeSession(config, 3u, () => new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc));
                for (var i = 0; i < 3; i++) session.Push(LaneIds.Fortune);
                var launch = session.ResolveRaid(session.Raids.Rivals[index].id, 10000);
                return launch.stolen * 100 / launch.baseStolen;
            };
            Check(haul(0) == 300 && haul(1) == 200 && haul(2) == 150, "a perfect strike pays x3, x2 and x1.5");

            // A hard rival is a risk: a miss there brings less than a miss at an easy one.
            Func<int, int, int, int> raid = (index, strike, world) =>
            {
                var session = new PrototypeSession(config, 3u, () => new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc));
                for (var i = 0; i < world; i++) { foreach (var l in session.Kingdom.Landmarks) l.step = l.steps.Length; session.AdvanceWorldIfComplete(); }
                for (var i = 0; i < 3; i++) session.Push(LaneIds.Fortune);
                var view = session.RaidTargets()[index];
                var launch = session.ResolveRaid(view.id, strike);
                return ((launch.stolen * 100) + (view.previewSteal / 2)) / view.previewSteal;
            };
            Check(raid(0, 0, 0) == 30 && raid(1, 0, 0) == 60 && raid(2, 0, 0) == 100 && raid(0, -1, 0) == 100, "a missed strike leaves 30, 60 and 100%");
            Check(raid(0, 10000, 3) == 300 && raid(2, 0, 3) == 100, "a later world pays what its list shows");

            var weekend = new PrototypeSession(config, 3u, () => new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc));
            for (var i = 0; i < 3; i++) weekend.Push(LaneIds.Fortune);
            Check(weekend.RaidsDouble, "a Saturday doubles the first raids");
            var saturday = weekend.ResolveRaid(weekend.Raids.Rivals[1].id, 10000);
            Check(saturday.stolen == saturday.baseStolen * 3, "on a weekend the strike still counts");

            var combined = new PrototypeSession(config, 3u, () => new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc));
            for (var i = 0; i < 3; i++) combined.Push(LaneIds.Fortune);
            var beats = combined.DealCombo();
            for (var beat = 0; beat < ElementCombo.Beats; beat++) beats.Tap(ElementCombo.BeatAt(beat));
            combined.ClaimCombo(beats);
            combined = PrototypeSession.FromSave(config, combined.CaptureState(), combined.Clock);
            Check(combined.RaidComboPercent == beats.Percent() && beats.Percent() > 0, "the combo of a raid push waits for the raid, also in a save");
            var loot = combined.ResolveRaid(combined.Raids.Rivals[2].id);
            Check(loot.stolen == loot.baseStolen + (loot.baseStolen * beats.Percent() / 100) && combined.RaidComboPercent == 0, "and multiplies its coins once");
        });

        Test("REL-GEMS-01 puzzle stars, landmarks, levels and sets pay gems exactly once", () =>
        {
            var config = LoadConfig(configPath);
            var session = new PrototypeSession(config, 32u);
            var planned = session.RecordBuildResult("sv-01", 3, 5);
            Check(planned.countedStars == 1 && planned.newStars == 1 && planned.gems == config.build.gemsPerStar && planned.coins == config.build.coinsPerStar, "an automatic plan counts for one star");
            var own = session.RecordBuildResult("sv-01", 3, 0);
            Check(own.newStars == 2 && session.Gems == 3 * config.build.gemsPerStar, "a better own result pays the difference");
            Check(session.RecordBuildResult("sv-01", 3, 0).newStars == 0 && session.Gems == 3 * config.build.gemsPerStar, "a replay pays nothing");
            for (var hint = 1; hint <= 4; hint++) Check(session.UseHint("sv-02") == Math.Min(3, hint), "hints count to three");
            var hinted = PrototypeSession.FromSave(config, session.CaptureState());
            Check(hinted.HintsUsed("sv-02") == 3 && hinted.HintsUsed("sv-03") == 0, "a restart keeps the hints of today");
            Check(session.RecordBuildResult("sv-02", 0, 0).newStars == 0 && session.BuildStarsTotal == 3, "a lost level pays nothing");
            Check(PrototypeSession.FromSave(config, session.CaptureState()).BuildStarsTotal == 3, "stars persist");

            var gems = session.Gems;
            session.AddCoinsForTesting(300000, 0);
            var level = session.Level;
            for (var i = 0; i < session.Kingdom.Landmarks.Count; i++) while (session.TryUpgradeLandmark(i).ok) { }
            Check(session.Kingdom.IsComplete, "world complete");
            Check(session.Gems == gems + (session.Level - level) * config.levels.levelUpGems + 6 * config.worldRewards.landmarkGems + config.worldRewards.worldGems, "levels, landmarks and the world pay gems");
            Check(session.Pushes == config.pushes.start + (session.Level - level) * config.levels.levelUpPushes, "a full wallet does not swallow level-up pushes");
            Check(session.Reconcile() == 0, "coins reconcile");
        });

        Test("REL-SEASON-01 the pass season restarts and pays what was earned; old saves keep their progress", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 33u, () => now);
            session.Tick();
            session.Pass.AddXp(config.pass.xpPerTier * 5);
            session.ClaimPassTier(1, false);
            var old = session.CaptureState();
            old.SetString("metaPass", "500;1;0;1"); // the format before seasons existed
            var joined = PrototypeSession.FromSave(config, old, () => now);
            joined.Tick();
            Check(joined.Pass.Tier == 5 && joined.Pass.IsFreeClaimed(1), "an old save joins the running season with its progress");
            var coins = session.Coins;
            now = session.Pass.SeasonEndsUtc(now).AddMinutes(1);
            session.Tick();
            var owed = 0;
            for (var t = 2; t <= 5; t++) owed += session.Pass.FreeCoins(t);
            Check(session.Pass.Tier == 0 && !session.Pass.IsFreeClaimed(1), "a new season starts empty");
            Check(session.Coins == coins + owed && session.Gems == config.pass.freeMilestoneGems, "unclaimed tiers are paid at the end of the season");
            Check(session.Reconcile() == 0, "season rewards reconcile");
        });

        Test("REL-FIX-01 after the last world a new tour begins and the weekend doubling survives an overlap", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 34u, () => now);
            foreach (var world in session.Kingdom.Worlds) foreach (var landmark in world.Landmarks) landmark.step = landmark.steps.Length;
            var done = session.LandmarksCompletedTotal;
            session.Kingdom.SetWorldIndex(config.worlds.Length - 1);
            session.Tick();
            var kingdom = session.Kingdom;
            Check(kingdom.Tour == 1 && kingdom.WorldIndex == 0 && kingdom.Landmarks.All(l => l.step == 0), "the journey starts again");
            Check(kingdom.CompletedWorlds == config.worlds.Length && session.LandmarksCompletedTotal == done, "what was built still counts");
            var last = config.worlds[config.worlds.Length - 1].landmarks[0].steps;
            Check(kingdom.Landmarks[0].steps[0] > last[0] && kingdom.Worlds[1].Landmarks[0].steps[0] > kingdom.Landmarks[0].steps[0], "each world of a tour costs more than the one before");
            Check(config.worlds[0].landmarks[0].steps[0] < last[0], "the config itself is not changed");
            session.AddCoinsForTesting(1000000, 0);
            Check(session.TryUpgradeLandmark(0).ok, "the tour can be built");
            var loaded = PrototypeSession.FromSave(config, session.CaptureState(), () => now);
            Check(loaded.Kingdom.Tour == 1 && loaded.Kingdom.Landmarks[0].step == 1 && loaded.Kingdom.Landmarks[1].steps[3] == kingdom.Landmarks[1].steps[3], "a tour survives a restart");
            Check(loaded.Album.LiveSets == config.album.liveSets, "every album set is open");

            var overlap = now.Date;
            while (!(session.Events.Slots(overlap)[0].active && session.Events.Slots(overlap)[1].active)) overlap = overlap.AddHours(6);
            Check(session.Events.VaultRaidDoubles(overlap, 0), "Vault Raid doubles while Tumble Rush runs too");
        });

        Test("REL-SAVE-01 a v2 save loads, and a damaged save falls back to the previous one", () =>
        {
            var config = LoadConfig(configPath);
            var old = new SaveData();
            old.SetInt("coins", 1234); old.SetInt("faucetTumble", 1234); old.SetInt("gems", 40); old.SetInt("pushes", 4); old.SetInt("totalPushes", 80); old.SetInt("level", 4); old.SetInt("xp", 2000);
            old.SetString("kingdomWorlds", "0:2,1,0,0,0,0:0,1,0,0,0,0"); old.SetString("rivals", "1000,0,2|700,1,0|1000,0,0");
            old.SetString("metaQuests", "20261222;2026-W52;push5,upgrade2,raid1;1;3,0,0,0,0;9;0;0"); old.SetString("metaShop", "starter-pack;0;20261222"); old.SetString("metaAds", "20261222;0;1;1;0");
            old.SetString("metaLeague", "2026-W52;120;2026-W52"); old.SetString("albumMask", new string('1', 19) + new string('0', 44));
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var session = PrototypeSession.FromSave(config, old, () => now);
            session.Tick();
            Check(session.Coins == 1234 && session.Gems == 40 && session.Pushes == 4 && session.Level == 4 && session.Reconcile() == 0, "wallet kept");
            Check(session.Kingdom.Landmarks[0].step == 2 && session.Kingdom.Landmarks[1].damaged, "kingdom kept");
            Check(session.Raids.Rivals[1].vault == 700 && session.Raids.Rivals[1].shield == 1, "rivals kept");
            Check(session.Album.UniqueCards == 18 && session.Album.HasCard(2, 0), "a hidden card is kept but not counted");
            Check(session.Quests.DailySlots().Count == config.quests.dailySlots, "quests of this version are rolled");
            Check(session.Shop.IsOwned("starter-pack") && session.TakeIncomingReports().Count == 0, "purchases kept, no attack for the time before the update");

            var dir = Path.Combine(Path.GetTempPath(), "domino-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LocalSaveStore(dir);
                store.Save(session.CaptureState());
                session.AddGems(1);
                store.Save(session.CaptureState());
                File.WriteAllText(store.FilePath, "damaged");
                var loaded = store.Load();
                Check(!loaded.fresh && loaded.corrupt && loaded.data.GetInt("gems") == 40, "the previous save is restored");
                Check(File.ReadAllText(store.FilePath + ".corrupt") == "damaged", "the damaged file is kept for inspection");
                store.Save(loaded.data);
                Check(!store.Load().corrupt, "saving works again");
                store.Save(loaded.data);
                File.Delete(store.FilePath); // killed between the two renames that Android makes of one swap
                Check(!store.Load().fresh, "a save that went missing comes back from the previous one");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        });

        Test("REL-LANES-01 each lane is the best one for what it promises", () =>
        {
            var config = LoadConfig(configPath);
            var coins = new Dictionary<string, long>();
            foreach (var lane in LaneIds.All)
            {
                long total = 0;
                for (var p = 0; p < 200; p++)
                {
                    var session = new PrototypeSession(config, SeededRng.MixSeed(99u, p));
                    for (var i = 0; i < 60; i++)
                    {
                        session.RefillPushes();
                        session.Push(lane);
                        while (session.HasPendingToken) session.ResolvePendingOnRecommended();
                    }

                    total += session.FaucetTumble + session.FaucetRaid;
                }

                coins[lane] = total / (200 * 60);
            }

            Console.WriteLine("  coins per push: fortune " + coins[LaneIds.Fortune] + ", relics " + coins[LaneIds.Relics] + ", guard " + coins[LaneIds.Guard]);
            Check(coins[LaneIds.Fortune] * 10000 >= Math.Max(coins[LaneIds.Relics], coins[LaneIds.Guard]) * config.acceptance.laneFocusLeadBp, "Fortune clearly pays the most coins");
        });

        Test("AWARDS-UNITY-01 achievements derive progress, claim once, persist and reconcile", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 61u, () => now);
            Check(config.achievements != null && config.achievements.Length >= 12, "achievements configured");
            var views = session.AchievementViews();
            Check(views.Count == config.achievements.Length, "every achievement has a view");
            foreach (var view in views)
            {
                Check(view.progress >= 0 && view.progress <= view.target, "progress clamped for " + view.id);
                Check(view.name.Length > 0 && view.description.Length > 0, "achievement copy for " + view.id);
            }

            Check(session.ClaimAchievement("first-push").error == "NotReady", "first push award starts locked");
            session.Push(LaneIds.Fortune);
            Check(session.ClaimAchievement("first-push").ok, "first push award claimable");
            Check(!session.ClaimAchievement("first-push").ok, "achievement claim is idempotent");
            Check(session.ClaimAchievement("nope").error == "UnknownAchievement", "unknown award refused");
            Check(session.ReadyAchievementCount() >= 0, "ready count valid");

            while (session.TotalPushes < 10)
            {
                if (session.Pushes <= 0) session.TopUpPushes(config.sessions.pushesPerSession);
                session.Push(LaneIds.Fortune);
            }

            var ten = session.ClaimAchievement("ten-pushes");
            Check(ten.ok && ten.coins == config.achievements[1].coins, "ten pushes award pays configured coins");
            Check(session.Reconcile() == 0, "achievement rewards reconcile");
            var saved = session.CaptureState();
            var restored = PrototypeSession.FromSave(config, saved);
            Check(restored.Achievements.IsClaimed("first-push") && restored.Achievements.IsClaimed("ten-pushes"), "achievements persist");
            Check(!restored.ClaimAchievement("first-push").ok, "restored award stays claimed");
            Check(restored.Reconcile() == 0, "restored ledger reconciles");
        });

        Test("BLD-CATALOG-UNITY-01 all 60 build levels parse, validate and differ from each other", () =>
        {
            var catalogPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "build-levels.json");
            var levelsDir = Path.Combine(repo, "config", "puzzle-seeds");
            Check(File.Exists(catalogPath), "build-levels resource exists");
            var campaign = BuildCampaign.FromCatalogJson(File.ReadAllText(catalogPath));
            var files = Directory.GetFiles(levelsDir, "*.json");
            Check(campaign.Levels.Count == 60, "catalog holds 60 levels (got " + campaign.Levels.Count + ")");
            Check(files.Length == 60, "config/puzzle-seeds has 60 files (got " + files.Length + ")");
            var ids = new HashSet<string>();
            var stonesSeen = new HashSet<string>();
            foreach (var level in campaign.Levels)
            {
                Check(ids.Add(level.LevelId), "unique level id " + level.LevelId);
                var validation = BuildSolver.ValidateLevel(level);
                Check(validation.IsValid, level.LevelId + " validates: " + (validation.Errors.Count > 0 ? validation.Errors[0].Code + " " + validation.Errors[0].Message : ""));
                Check(level.Goals.Count >= 1 && level.Goals.Count <= 3, level.LevelId + " has 1-3 star goals");
                Check(level.Inventory.Count > 0, level.LevelId + " has inventory");
                foreach (var pair in level.Inventory) if (pair.Value > 0) stonesSeen.Add(pair.Key);
            }

            Check(stonesSeen.Count == 10, "all ten approved stones appear in content (got " + stonesSeen.Count + ")");
            foreach (var world in BuildCampaign.WorldOrder)
            {
                var worldLevels = campaign.LevelsForWorld(world);
                Check(worldLevels.Count == 10, world + " has 10 levels");
                for (var i = 1; i < worldLevels.Count; i++) Check(worldLevels[i].Chapter >= worldLevels[i - 1].Chapter, world + " levels are ordered");
            }

            Check(File.ReadAllText(catalogPath) == File.ReadAllText(Path.Combine(repo, "config", "build-levels.v2.json")), "the game loads the catalog in config");
            Check(campaign.Levels.Select(Puzzles.Signature).Distinct().Count() == 60, "no puzzle is a copy of another one");

            var future = BuildLevelCodec.Parse(File.ReadAllText(Path.Combine(levelsDir, "sunny-valley-01.json")));
            future.SchemaVersion = 2;
            Check(!BuildSolver.ValidateLevel(future).IsValid, "unsupported schema is rejected");
        });

        Test("BLD-GOLDEN-UNITY-01 solver matches every golden replay hash, score, stars, gems and event", () =>
        {
            var goldenPath = Path.Combine(repo, "unity", "tests", "DominoRushTumble.CoreTests", "build-golden.json");
            var campaign = new BuildCampaign(Directory.GetFiles(Path.Combine(repo, "config", "puzzle-seeds"), "*.json").Select(f => BuildLevelCodec.Parse(File.ReadAllText(f))).ToList()) /* the levels shared with the server */;
            var vectors = BuildGoldenCodec.Parse(File.ReadAllText(goldenPath));
            Check(vectors.Count >= 13, "at least 13 golden vectors (got " + vectors.Count + ")");
            foreach (var vector in vectors)
            {
                var level = campaign.Find(vector.LevelId);
                Check(level != null, "golden level exists " + vector.LevelId);
                Check(level.LevelVersion == vector.LevelVersion, vector.LevelId + " version matches golden");
                var result = BuildSolver.Resolve(level, vector.Placements, vector.Seed, "golden-" + vector.LevelId);
                Check(result.Validation.IsValid, vector.LevelId + " golden run valid");
                Check(result.Status == vector.Status, vector.LevelId + " status " + result.Status + " == " + vector.Status);
                Check(result.Score == vector.Score, vector.LevelId + " score " + result.Score + " == " + vector.Score);
                Check(result.Stars == vector.Stars, vector.LevelId + " stars " + result.Stars + " == " + vector.Stars);
                Check(result.Gems == vector.Gems, vector.LevelId + " gems " + result.Gems + " == " + vector.Gems);
                Check(result.AllToppled == vector.AllToppled, vector.LevelId + " allToppled");
                Check(result.BridgesUsed == vector.BridgesUsed, vector.LevelId + " bridges " + result.BridgesUsed + " == " + vector.BridgesUsed);
                Check(result.Replays == vector.Replays, vector.LevelId + " replays " + result.Replays + " == " + vector.Replays);
                Check(result.Hash == vector.Hash, vector.LevelId + " hash " + result.Hash + " == " + vector.Hash);
                Check(result.Events.Count == vector.Events.Count, vector.LevelId + " event count " + result.Events.Count + " == " + vector.Events.Count);
                for (var i = 0; i < result.Events.Count && i < vector.Events.Count; i++)
                {
                    var a = result.Events[i];
                    var b = vector.Events[i];
                    Check(a.Sequence == b.Sequence && a.NodeId == b.NodeId && a.Slot == b.Slot && a.TimeMs == b.TimeMs && a.Direction == b.Direction && a.Impulse == b.Impulse && a.Effect == b.Effect && a.ScoreDelta == b.ScoreDelta,
                        vector.LevelId + " event " + i + " matches golden (" + a.Effect + " vs " + b.Effect + ")");
                }
            }

            Console.WriteLine("  build golden: " + vectors.Count + " golden replays match");
        });

        Test("BLD-RUN-UNITY-01 run validation codes, determinism and replay hashes", () =>
        {
            var campaign = new BuildCampaign(Directory.GetFiles(Path.Combine(repo, "config", "puzzle-seeds"), "*.json").Select(f => BuildLevelCodec.Parse(File.ReadAllText(f))).ToList()) /* the levels shared with the server */;
            var level = campaign.Find("sv-03");
            var empty = BuildSolver.Resolve(level, new List<BuildPlacement>(), "s", "r");
            Check(empty.Status == BuildToppleResult.RejectedStatus && empty.Validation.Errors.Exists(e => e.Code == "empty"), "empty run rejected with empty");
            Check(empty.Events.Count == 0 && empty.Score == 0, "rejected run never produces a partial timeline");

            var valid = new List<BuildPlacement> { new BuildPlacement(0, "Gem"), new BuildPlacement(1, "Key"), new BuildPlacement(2, "Gold"), new BuildPlacement(3, "Shield"), new BuildPlacement(4, "Gold"), new BuildPlacement(5, "Gold") };
            var dup = new List<BuildPlacement>(valid);
            dup.Add(new BuildPlacement(valid[0].Slot, "Gold"));
            Check(!BuildSolver.ValidateRun(level, dup).IsValid, "duplicate slot rejected");
            var unknownStone = new List<BuildPlacement> { new BuildPlacement(valid[0].Slot, "Rocket") };
            Check(BuildSolver.ValidateRun(level, unknownStone).Errors.Exists(e => e.Code == "stone"), "unknown stone rejected");
            var badOrientation = new List<BuildPlacement> { new BuildPlacement(valid[0].Slot, valid[0].StoneId, "sideways") };
            Check(BuildSolver.ValidateRun(level, badOrientation).Errors.Exists(e => e.Code == "orientation"), "invalid orientation rejected");
            var overInventory = new List<BuildPlacement>();
            for (var i = 0; i < level.StoneBudget; i++) overInventory.Add(new BuildPlacement(i, "Gold"));
            Check(BuildSolver.ValidateRun(level, overInventory).Errors.Exists(e => e.Code == "inventory"), "inventory overrun rejected");
            var unknownSlot = new List<BuildPlacement> { new BuildPlacement(99, "Gold") };
            Check(BuildSolver.ValidateRun(level, unknownSlot).Errors.Exists(e => e.Code == "slot"), "unknown slot rejected");
            var tooMany = new List<BuildPlacement>();
            for (var i = 0; i < level.StoneBudget + 1; i++) tooMany.Add(new BuildPlacement(i, "Gold"));
            Check(BuildSolver.ValidateRun(level, tooMany).Errors.Exists(e => e.Code == "budget"), "over budget rejected");

            var first = BuildSolver.Resolve(level, valid, "seed-a", "run-1");
            var second = BuildSolver.Resolve(level, valid, "seed-a", "run-2");
            Check(first.IsSuccess, "a full board topples sv-03");
            Check(first.Hash == second.Hash && first.Score == second.Score, "same seed and placements reproduce the same hash and score");
            Check(first.RunId == "run-1" && second.RunId == "run-2", "run id does not affect hash");
            var reordered = new List<BuildPlacement>(valid);
            reordered.Reverse();
            var third = BuildSolver.Resolve(level, reordered, "seed-a", "run-3");
            Check(third.Hash == first.Hash, "placement order does not change the hash");

            var mystery = campaign.Find("sv-04");
            var mysteryPlan = new List<BuildPlacement> { new BuildPlacement(0, "Mystery"), new BuildPlacement(1, "Gold"), new BuildPlacement(2, "Gold"), new BuildPlacement(3, "Gem"), new BuildPlacement(4, "Fire"), new BuildPlacement(5, "Chain") };
            var seedA = BuildSolver.Resolve(mystery, mysteryPlan, "seed-unity-a", "run-a");
            var seedB = BuildSolver.Resolve(mystery, mysteryPlan, "seed-unity-b", "run-b");
            Check(seedA.Hash != seedB.Hash, "mystery seed changes the outcome hash");

            var stalled = BuildSolver.Resolve(level, new List<BuildPlacement> { new BuildPlacement(0, "Gold") }, "seed-a", "stall");
            Check(stalled.Status == BuildToppleResult.StalledStatus && stalled.Stalls.Count > 0, "partial build stalls explicitly");
            Check(stalled.Stalls[0].Reason == BuildSolver.GapReason, "missing middle stone stalls with gap: " + stalled.Stalls[0].Reason);
        });

        Test("BLD-SOLUTION-UNITY-01 the hints of every puzzle lead to three stars, whatever the luck", () =>
        {
            var campaign = BuildCampaign.FromCatalogJson(File.ReadAllText(Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "build-levels.json")));
            foreach (var level in campaign.Levels)
            {
                for (var seed = 0; seed < 40; seed++)
                {
                    var result = BuildSolver.Resolve(level, level.Solution, "seed-build-" + seed, "hint");
                    Check(result.Validation.IsValid && result.IsSuccess && result.Stars == 3, level.LevelId + ": the solution earns three stars, got " + result.Stars + " with seed " + seed);
                    int liveScore = 0, liveGems = 0;
                    foreach (var ev in result.Events)
                    {
                        int score, gems;
                        BuildSolver.LiveGain(level, ev, out score, out gems);
                        liveScore += score;
                        liveGems += gems;
                    }

                    Check(liveScore == result.Score && liveGems == result.Gems, level.LevelId + ": the live counters end at the result, " + liveScore + "/" + result.Score + " and " + liveGems + "/" + result.Gems);
                }

                var empty = BuildSolver.Resolve(level, level.Solution.Take(1).ToList(), "a", "one");
                Check(empty.Stars == 0, level.LevelId + " is not won by one stone");
            }
        });

        Test("BLD-CAMPAIGN-UNITY-01 stars, unlock rules, next level and catalog ordering", () =>
        {
            var catalogPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "build-levels.json");
            var campaign = BuildCampaign.FromCatalogJson(File.ReadAllText(catalogPath));
            var stars = new Dictionary<string, int>();
            Check(campaign.IsWorldUnlocked("sunny-valley", stars), "first world unlocked at start");
            Check(!campaign.IsWorldUnlocked("candy-harbor", stars), "second world locks until the valley finale is cleared");
            Check(campaign.IsLevelUnlocked("sunny-valley", "sv-01", stars), "first level unlocked at start");
            Check(!campaign.IsLevelUnlocked("sunny-valley", "sv-02", stars), "second level locked until the first earns a star");
            stars = BuildCampaign.MergeBest(stars, "sv-01", 2);
            Check(campaign.IsLevelUnlocked("sunny-valley", "sv-02", stars), "level 2 unlocks after a star on level 1");
            stars = BuildCampaign.MergeBest(stars, "sv-01", 1);
            Check(BuildCampaign.GetStars(stars, "sv-01") == 2, "best stars are kept (never downgraded)");
            stars = BuildCampaign.MergeBest(stars, "sv-01", 3);
            Check(BuildCampaign.GetStars(stars, "sv-01") == 3, "higher star result upgrades the record");
            var encoded = BuildCampaign.EncodeStars(stars);
            Check(encoded == "sv-01:3", "stars encode round-trip: " + encoded);
            var decoded = BuildCampaign.ParseStars(encoded);
            Check(BuildCampaign.GetStars(decoded, "sv-01") == 3, "stars decode round-trip");
            var junk = BuildCampaign.ParseStars("bad;sv-02:1;x:9;sv-03:-2");
            Check(BuildCampaign.GetStars(junk, "sv-02") == 1 && BuildCampaign.GetStars(junk, "sv-03") == 0, "tolerant star parsing skips junk and clamps values");
            var first = campaign.Find("sv-01");
            var next = campaign.NextLevel(first);
            Check(next != null && next.LevelId == "sv-02", "next level after sv-01 is sv-02");
            var finale = campaign.LevelsForWorld("sunny-valley")[9];
            Check(finale.LevelId == "sv-10", "sunny valley finale is sv-10 (got " + finale.LevelId + ")");
            var afterFinale = campaign.NextLevel(finale);
            Check(afterFinale != null && afterFinale.WorldId == "candy-harbor", "after finale the next world starts");
            stars = BuildCampaign.MergeBest(stars, "sv-10", 1);
            Check(campaign.IsWorldUnlocked("candy-harbor", stars), "clearing the finale unlocks Candy Harbor");
            Check(campaign.TotalStars(stars) == 4, "total stars sums best results");
        });

        Test("ACCESS-UNITY-01 accessibility defaults, toggles and FTUE timeline tracker", () =>
        {
            AccessibilitySettings.Reset();
            Check(!AccessibilitySettings.ReducedMotion && !AccessibilitySettings.HighContrast && AccessibilitySettings.HapticsEnabled && AccessibilitySettings.AudioEnabled, "defaults");
            AccessibilitySettings.ReducedMotion = true;
            AccessibilitySettings.HighContrast = true;
            Check(AccessibilitySettings.ReducedMotion && AccessibilitySettings.HighContrast, "toggles");
            AccessibilitySettings.Reset();
            Check(!AccessibilitySettings.ReducedMotion && !AccessibilitySettings.HighContrast, "reset");

            var timeline = new FtueTimeline();
            Check(!timeline.IsCoreLoopComplete, "empty tracker not complete");
            Check(timeline.Mark("first_push", 1f), "first mark");
            Check(!timeline.Mark("first_push", 2f), "duplicate mark ignored");
            timeline.Mark("first_upgrade", 2f);
            timeline.Mark("first_raid", 3f);
            Check(!timeline.IsCoreLoopComplete, "three steps not complete");
            timeline.Mark("first_relic", 4f);
            Check(timeline.IsCoreLoopComplete, "four steps complete");
            Check(timeline.Summary().Contains("first_relic=4.0s"), "summary contains timing");
        });
    }

    private static Dictionary<string, int> CountOutcomes(TumbleConfig config, string lane, int players, int pushesPerPlayer)
    {
        var counts = new Dictionary<string, int>();
        foreach (var outcome in TumbleOutcomes.All) counts[outcome] = 0;
        for (var p = 0; p < players; p++)
        {
            var session = new PrototypeSession(config, SeededRng.MixSeed(1234u, p));
            for (var i = 0; i < pushesPerPlayer; i++)
            {
                if (session.Pushes <= 0) session.RefillPushes();
                var result = session.Push(lane);
                if (!result.ok) throw new Exception("lane bias push failed: " + result.error);
                counts[result.outcome] = counts[result.outcome] + 1;
            }
        }

        return counts;
    }

    private static double Median(List<double> sorted)
    {
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 0 ? (sorted[mid - 1] + sorted[mid]) * 0.5 : sorted[mid];
    }

    private static TumbleConfig LoadConfig(string path)
    {
        var options = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        var config = JsonSerializer.Deserialize<TumbleConfig>(File.ReadAllText(path), options);
        if (config == null) throw new InvalidOperationException("config deserialized to null");
        return config;
    }

    private static void Test(string name, Action body)
    {
        try
        {
            body();
            passed++;
            Console.WriteLine("PASS  " + name);
        }
        catch (Exception error)
        {
            failed++;
            Console.WriteLine("FAIL  " + name);
            Console.WriteLine("      " + error.Message);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}

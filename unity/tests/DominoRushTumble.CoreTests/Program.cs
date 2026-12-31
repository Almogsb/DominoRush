using System;
using System.Collections.Generic;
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
            if (File.Exists(Path.Combine(dir.FullName, "DominoRush.slnx"))) return dir.FullName;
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
        var configPath = Path.Combine(repo, "config", "g0", "tumble-config.v2.json");
        var resourcesPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "tumble-config.v2.json");
        var streamingPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "StreamingAssets", "tumble-config.v2.json");

        Test("CFG-UNITY-01 config loads, validates and the Unity Resources copy is identical", () =>
        {
            var config = LoadConfig(configPath);
            Check(config.configVersion == "g0-tumble-v2", "config version");
            Check(TumbleConfigValidator.Validate(config).Count == 0, "validator returns no errors");
            Check(File.ReadAllText(resourcesPath) == File.ReadAllText(configPath), "Resources copy matches config/g0");
            Check(File.ReadAllText(streamingPath) == File.ReadAllText(configPath), "StreamingAssets copy matches config/g0");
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
            noRaid.lanes[1].weights.coinsSmall += 6;
            Check(TumbleConfigValidator.Validate(noRaid).Exists(e => e.Contains("raid outcomes possible")), "missing raid weight rejected");
            var steps = LoadConfig(configPath);
            steps.worlds[0].landmarks[0].steps[1] = 1;
            Check(TumbleConfigValidator.Validate(steps).Exists(e => e.Contains("steps must rise")), "non-rising steps rejected");
        });

        Test("FTUE-UNITY-01 scripted first session matches the G0 script and upgrades within two pushes", () =>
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
                    var index = session.Kingdom.CheapestAffordableIndex(session.Coins);
                    if (index >= 0)
                    {
                        var upgrade = session.TryUpgradeLandmark(index);
                        if (upgrade.ok && !upgrade.repaired) firstUpgradePush = session.TotalPushes;
                    }
                }
            }

            Check(outcomes[0] == TumbleOutcomes.CoinsMedium, "push 1 coinsMedium");
            Check(outcomes[1] == TumbleOutcomes.CoinsMedium, "push 2 coinsMedium");
            Check(outcomes[2] == TumbleOutcomes.Raid, "push 3 raid");
            Check(outcomes[3] == TumbleOutcomes.Relic, "push 4 relic");
            Check(outcomes[4] == TumbleOutcomes.Shield, "push 5 shield");
            Check(firstUpgradePush > 0 && firstUpgradePush <= 2, "first upgrade within 2 pushes (was " + firstUpgradePush + ")");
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
                var timeline = TumbleTimelineBuilder.Build(config, LaneIds.Fortune, result, new SeededRng(7u));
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
            var refused = kingdom.TryUpgrade(0, ref coins, config.incoming.repairCoins);
            Check(!refused.ok && refused.error == "NotEnoughCurrency", "unaffordable refused");
            Check(coins == 299, "refused upgrade spends nothing");
            coins = 300;
            var first = kingdom.TryUpgrade(0, ref coins, config.incoming.repairCoins);
            Check(first.ok && first.newStep == 1 && coins == 0, "first step costs 300");
            coins = 100000;
            for (var i = 0; i < kingdom.Landmarks.Count; i++)
            {
                while (kingdom.Landmarks[i].step < kingdom.Landmarks[i].steps.Length)
                {
                    var upgrade = kingdom.TryUpgrade(i, ref coins, config.incoming.repairCoins);
                    Check(upgrade.ok, "upgrade " + kingdom.Landmarks[i].id);
                }
            }

            Check(kingdom.IsComplete, "world complete after 24 steps");
            Check(kingdom.TryUpgrade(0, ref coins, config.incoming.repairCoins).error == "LimitReached", "completed landmark refuses");

            var damagedKingdom = new KingdomState(config);
            var damageCoins = 1000;
            damagedKingdom.TryUpgrade(0, ref damageCoins, config.incoming.repairCoins);
            int damageIndex;
            Check(damagedKingdom.DamageFirstBuilt(10, out damageIndex) && damageIndex == 0, "damage picks built landmark");
            Check(damagedKingdom.Landmarks[0].damaged, "landmark flags damaged");
            damageCoins = 1000;
            var repair = damagedKingdom.TryUpgrade(0, ref damageCoins, config.incoming.repairCoins);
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
                Check(rival.name.Contains(config.rivals.label), "rival name carries the Sparring label");
            }

            var rng = new SeededRng(11u);
            for (var d = 0; d < 10; d++) raids.AccrueDaily(config, rng);
            var before = raids.Rivals[raids.RichestIndex()].vault;
            var launch = raids.RaidRichest(config, rng);
            Check(launch.ok && launch.sparring, "raid ok and sparring");
            Check(launch.stolen <= config.rivals.stealCapCoins, "steal capped");
            Check(launch.stolen <= (long)before * config.rivals.stealShareBp / 10000, "steal within share");
            Check(launch.vaultAfter <= launch.vaultBefore, "vault never increases");

            foreach (var rival in raids.Rivals) rival.shield = 0;
            var wreck = raids.WreckBest(config);
            Check(wreck.ok && wreck.sparring, "wreck ok and sparring");
            raids.Rivals[0].shield = 1;
            var breakShield = raids.WreckBest(config);
            Check(breakShield.shieldBroken && !breakShield.landmarkDamaged, "wreck breaks an existing shield first");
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

            Check(album.UniqueCards <= album.TotalCards, "unique never exceeds album capacity");
            Check(album.UniqueCards > 0, "cards collected");
            Check(album.Duplicates > 0, "duplicates occur");
            Check(album.UniqueCards == album.TotalCards || album.Dust < config.album.craftCostDust, "crafting spends dust below threshold while capacity remains");
            Check(album.Crafted > 0, "crafting fills missing cards with enough duplicates");
            Check(album.Duplicates * config.album.duplicateDust == album.Dust + (album.Crafted * config.album.craftCostDust), "dust ledger reconciles");
        });

        Test("ECONOMY-UNITY-01 headless v2 14-day players satisfy pity, caps, reconciliation, meta and world completion", () =>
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
                    session.WatchAd("ad-coins");
                    session.WatchAd("ad-push");
                    session.WatchAd("ad-quest-double");
                    var pushesToday = 0;
                    var dayCap = config.sessions.perDay * config.sessions.pushesPerSession + config.pushes.ftuePushes + 8;
                    for (var s = 0; s < config.sessions.perDay; s++)
                    {
                        session.TopUpPushes(day == 0 && s == 0 ? config.pushes.ftuePushes : config.sessions.pushesPerSession);
                        while (session.Pushes > 0 && pushesToday < dayCap)
                        {
                            var result = session.Push(null);
                            Check(result.ok, "push ok");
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
                                var index = session.Kingdom.CheapestAffordableIndex(session.Coins);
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
                    session.RequestGuildCard();
                    session.GiftGuildCoins();
                    session.Raids.AccrueDaily(config, session.Rng);
                }

                if (completeDay >= 0) worldCompleteDays.Add(completeDay);
                if (firstRaid > firstRaidMax) firstRaidMax = firstRaid;
                if (firstShield > firstShieldMax) firstShieldMax = firstShield;
                if (firstRelic > firstRelicMax) firstRelicMax = firstRelic;
                if (session.MaxShieldsHeld > maxShields) maxShields = session.MaxShieldsHeld;
                if (session.MaxRaidSteal > maxSteal) maxSteal = session.MaxRaidSteal;
                if (session.MinCoinsBalance < minCoins) minCoins = session.MinCoinsBalance;
                if (session.Reconcile() != 0) reconcileBad++;
                Check(firstUpgradePush > 0 && firstUpgradePush <= 2, "every player upgrades within 2 pushes");
            }

            worldCompleteDays.Sort();
            var medianComplete = worldCompleteDays.Count == 0 ? 999 : Median(worldCompleteDays);
            Console.WriteLine("  economy: " + players + " players x " + days + " days; upgrades " + upgradesTotal + "; world complete " +
                              (100.0 * worldCompleteDays.Count / players).ToString("0.0", CultureInfo.InvariantCulture) + "%, median day " +
                              medianComplete.ToString("0.0", CultureInfo.InvariantCulture) + "; max meaningful gap " + maxMeaningfulGap +
                              "; max big-moment gap " + maxBigGap + "; max visible gap " + maxVisibleGap + "; first raid/shield/relic max push " +
                              firstRaidMax + "/" + firstShieldMax + "/" + firstRelicMax);
            Check(Array.IndexOf(config.pity.bigMoments, TumbleOutcomes.Jackpot) >= 0, "big moments list configured");
            Check(maxMeaningfulGap <= config.pity.meaningfulWithinPushes - 1, "max meaningful gap within pity");
            Check(maxBigGap <= config.acceptance.maxPushesBetweenBigMoments, "max big-moment gap within acceptance");
            Check(maxVisibleGap <= config.acceptance.maxPushesWithoutVisibleProgress, "max visible gap within acceptance");
            Check(firstRaidMax > 0 && firstRaidMax <= config.pity.firstRaidWithinPushes, "first raid within pity");
            Check(firstShieldMax > 0 && firstShieldMax <= config.pity.firstShieldWithinPushes, "first shield within pity");
            Check(firstRelicMax > 0 && firstRelicMax <= config.pushes.ftuePushes, "first relic in first session");
            Check(firstUpgradeWithin2 == players, "all players upgrade within two pushes");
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
            revenge.Push(LaneIds.Fortune);
            revenge.Push(LaneIds.Fortune);
            revenge.Push(LaneIds.Fortune);
            var incoming = revenge.SimulateIncomingWreck();
            Check(incoming.revengeGranted && incoming.attackerId != null, "incoming hit grants revenge");
            Check(revenge.RevengeActive && revenge.RevengeTargetId == incoming.attackerId, "revenge active on attacker");
            var revengeTarget = revenge.RaidTargets().Find(t => t.revenge);
            Check(revengeTarget != null && revengeTarget.id == incoming.attackerId, "target marked revenge");
            var bonusLaunch = revenge.ResolveRaid(incoming.attackerId);
            Check(bonusLaunch.ok && bonusLaunch.revenge && bonusLaunch.bonusCoins > 0, "revenge raid pays bonus");
            Check(bonusLaunch.stolen <= config.rivals.stealCapCoins, "revenge steal stays capped");

            now = now.AddHours(config.raid.revengeHours + 1);
            Check(!revenge.RevengeActive, "revenge expires after configured hours");
            revenge.RefillPushes();
            var expired = new PrototypeSession(config, 12u, () => now);
            expired.SimulateIncomingWreck();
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
                var timeline = TumbleTimelineBuilder.Build(config, LaneIds.Fortune, result, new SeededRng(7u));
                Check(timeline[0].kind == "lineup" && Math.Abs(timeline[0].t) < 0.0001f, outcome + " lineup at 0");
                var chain = Array.Find(timeline, e => e.kind == "chain");
                Check(chain != null && Math.Abs(chain.t - 0.12f) < 0.0001f, outcome + " chain at 0.12");
                Check(chain.duration >= 0.9f && chain.duration <= 1.4f, outcome + " chain duration in 0.9..1.4");
                var banner = Array.Find(timeline, e => e.kind == "outcome_banner");
                Check(banner != null && Math.Abs(banner.t - 1.55f) < 0.0001f, outcome + " banner at 1.55");
                var settled = timeline[timeline.Length - 1];
                Check(settled.kind == "settled" && Math.Abs(settled.t - 2.25f) < 0.0001f, outcome + " settled at 2.25");
                for (var i = 1; i < timeline.Length; i++) Check(timeline[i].t >= timeline[i - 1].t, outcome + " ordered");
                Check(Array.Exists(timeline, e => e.kind == "charge") == result.charged, outcome + " charge event matches charged flag");
                var prompt = Array.Find(timeline, e => e.kind == "raid_prompt");
                if (outcome == TumbleOutcomes.Raid) Check(prompt != null && prompt.sparring, "raid prompt labeled sparring");
            }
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
            var upgradeIndex = session.Kingdom.CheapestAffordableIndex(session.Coins);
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
            session.Quests.Record("pushes", 5);
            session.Quests.Record("upgrades", 5);
            session.Quests.Record("raidsOrWrecks", 5);
            session.Quests.Record("chargedPushes", 5);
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
            Check(session.Album.UniqueCards + session.Album.Duplicates >= cardsBefore, "quest cards issued");
            Check(session.Reconcile() == 0, "quest rewards reconcile");
            var weekly = session.Quests.WeeklySlot();
            Check(!session.ClaimWeeklyQuest().ok, "weekly quest needs 25 pushes");
            session.Quests.Record("pushes", 25);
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
            for (var i = 0; i < 5; i++)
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
            Check(doubled.stolen <= config.rivals.stealCapCoins, "doubled steal stays capped");
        });

        Test("META-PASS-01 thirty tiers, mock premium unlock, idempotent claims", () =>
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
            Check(session.ClaimPassTier(1, true).error == "PremiumLocked", "premium is locked before mock unlock");
            var purchase = session.PurchaseSku("pass-premium");
            Check(purchase.ok && session.Pass.PremiumUnlocked, "mock premium pass purchase unlocks it");
            var premium = session.ClaimPassTier(5, true);
            Check(premium.ok && premium.cards == config.pass.premiumMilestoneCards && premium.coins == session.Pass.PremiumCoins(5), "premium tier 5 pays coins and a card");
            Check(!session.ClaimPassTier(5, true).ok, "premium claim is idempotent");
            Check(session.Pass.Tier <= config.pass.tiers, "tier capped at 30");
        });

        Test("META-GUILD-LEAGUE-01 preview guild actions and weekly league rewards", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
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
            var claim = session.ClaimLeagueReward();
            Check(claim.ok && claim.coins == config.league.tierCoins[claim.tier], "league reward matches rank tier");
            Check(!session.ClaimLeagueReward().ok, "league reward is once per week");
            now = now.AddDays(7);
            session.Tick();
            Check(session.League.Crowns == 0, "league crowns reset next week");
            Check(session.ClaimLeagueReward().ok, "new week reward claimable");
        });

        Test("META-SHOP-01 deterministic shop gating, spend cap, gems and mock ads", () =>
        {
            var config = LoadConfig(configPath);
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var session = new PrototypeSession(config, 27u, () => now);
            Check(config.shop.skus.Length == 8, "eight deterministic shop SKUs");
            Check(session.PurchaseSku("starter-pack").error == "LockedUntilFirstSocialWin", "starter pack is locked before first social win");
            session.Push(LaneIds.Fortune);
            session.Push(LaneIds.Fortune);
            session.Push(LaneIds.Fortune);
            Check(!session.FirstSocialWin, "pushing alone is not a social win");
            var raid = session.ResolveRaid(null);
            Check(raid.ok && session.FirstSocialWin, "resolved raid marks the first social win");
            var bought = session.PurchaseSku("starter-pack");
            Check(bought.ok && bought.coins == 1500 && bought.cards == 3 && bought.shields == 1, "starter pack pays deterministic contents");
            Check(session.PurchaseSku("starter-pack").error == "AlreadyOwned", "one-time pack cannot be bought twice");
            Check(session.Reconcile() == 0, "shop rewards reconcile");
            var bundle = session.PurchaseSku("coins-600");
            Check(bundle.ok && bundle.coins == 600, "coin bundle repeatable");
            Check(session.PurchaseSku("unknown-sku").error == "UnknownSku", "unknown sku refused");

            Check(session.PurchaseSku("push-refill").error == "NotEnoughGems", "gem SKU needs gems");
            session.AddGems(1000);
            session.RefillPushes();
            var gemsBefore = session.Gems;
            Check(session.PurchaseSku("push-refill").error == "PushesFull", "a refill that would add nothing is refused");
            Check(session.Gems == gemsBefore && session.Shop.SpendTodayGems == 0, "the refused refill costs no gems");
            Check(session.WatchAd("ad-push").error == "PushesFull", "a push ad that would add nothing is refused");
            Check(session.Ads.Count("ad-push") == 0, "the refused ad does not use the daily allowance");
            session.Push(LaneIds.Fortune);
            session.Push(LaneIds.Fortune);
            var pushesBefore = session.Pushes;
            var refill = session.PurchaseSku("push-refill");
            Check(refill.ok && session.Gems == gemsBefore - 20, "push refill spends 20 gems");
            Check(session.Pushes == Math.Min(config.pushes.capacity, pushesBefore + 5), "push refill adds pushes up to capacity");
            var skin = session.PurchaseSku("rocco-skin");
            Check(skin.ok && skin.cosmetic == "rocco-skin", "cosmetic SKU works");
            Check(session.PurchaseSku("kingdom-frame").error == "SpendCapReached", "daily spend cap blocks further gem spend");
            Check(session.PurchaseSku("pass-premium").ok, "pass premium mock is not blocked by gem cap");

            Check(session.Ads.Label == "Simulated ad", "ads labeled simulated");
            Check(!config.ads.interstitials, "no interstitials");
            session.Push(LaneIds.Fortune);
            Check(session.WatchAd("ad-push").ok, "rewarded push ad works");
            session.Push(LaneIds.Fortune);
            Check(session.WatchAd("ad-push").ok, "second push ad works");
            Check(session.WatchAd("ad-push").error == "DailyCapReached", "push ad daily cap 2");
            Check(session.WatchAd("ad-quest-double").ok, "quest double ad works");
            session.Quests.Record("pushes", 5);
            session.Quests.Record("upgrades", 5);
            session.Quests.Record("raidsOrWrecks", 5);
            session.Quests.Record("chargedPushes", 5);
            var questSlots = session.Quests.DailySlots();
            QuestClaim doubledClaim = null;
            for (var i = 0; i < questSlots.Count; i++)
            {
                var c = session.ClaimDailyQuest(i);
                if (c.doubled) doubledClaim = c;
            }

            Check(doubledClaim != null, "quest double applies to the next daily quest claim");
            Check(session.WatchAd("none").error == "UnknownPlacement", "unknown placement refused");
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

        Test("BLD-CATALOG-UNITY-01 all 60 build levels parse, validate and match the config catalog", () =>
        {
            var catalogPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "build-levels.json");
            var levelsDir = Path.Combine(repo, "config", "build", "levels");
            Check(File.Exists(catalogPath), "build-levels resource exists");
            var campaign = BuildCampaign.FromCatalogJson(File.ReadAllText(catalogPath));
            var files = Directory.GetFiles(levelsDir, "*.json");
            Check(campaign.Levels.Count == 60, "catalog holds 60 levels (got " + campaign.Levels.Count + ")");
            Check(files.Length == 60, "config/build/levels has 60 files (got " + files.Length + ")");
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

            foreach (var file in files)
            {
                var source = BuildLevelCodec.Parse(File.ReadAllText(file));
                var catalog = campaign.Find(source.LevelId);
                Check(catalog != null, "catalog contains " + source.LevelId);
                Check(catalog.WorldId == source.WorldId && catalog.LevelVersion == source.LevelVersion && catalog.StoneBudget == source.StoneBudget, source.LevelId + " matches source identity");
                Check(catalog.Nodes.Count == source.Nodes.Count && catalog.Edges.Count == source.Edges.Count && catalog.Goals.Count == source.Goals.Count, source.LevelId + " matches source shape");
                Check(catalog.Inventory.Count == source.Inventory.Count, source.LevelId + " matches source inventory");
            }

            var future = BuildLevelCodec.Parse(File.ReadAllText(Path.Combine(levelsDir, "sunny-valley-01.json")));
            future.SchemaVersion = 2;
            Check(!BuildSolver.ValidateLevel(future).IsValid, "unsupported schema is rejected");
        });

        Test("BLD-GOLDEN-UNITY-01 solver matches every golden replay hash, score, stars, gems and event", () =>
        {
            var catalogPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "build-levels.json");
            var goldenPath = Path.Combine(repo, "docs", "2.0-build-golden.json");
            var campaign = BuildCampaign.FromCatalogJson(File.ReadAllText(catalogPath));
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

            Console.WriteLine("  build golden: " + vectors.Count + " golden replays match server parity");
        });

        Test("BLD-RUN-UNITY-01 run validation codes, determinism and replay hashes", () =>
        {
            var catalogPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "build-levels.json");
            var campaign = BuildCampaign.FromCatalogJson(File.ReadAllText(catalogPath));
            var level = campaign.Find("sv-03");
            var empty = BuildSolver.Resolve(level, new List<BuildPlacement>(), "s", "r");
            Check(empty.Status == BuildToppleResult.RejectedStatus && empty.Validation.Errors.Exists(e => e.Code == "empty"), "empty run rejected with empty");
            Check(empty.Events.Count == 0 && empty.Score == 0, "rejected run never produces a partial timeline");

            var valid = BuildAutoPlanner.Plan(level);
            Check(valid.Count > 0, "auto plan produced placements for sv-03");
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
            Check(first.IsSuccess, "auto plan topples sv-03");
            Check(first.Hash == second.Hash && first.Score == second.Score, "same seed and placements reproduce the same hash and score");
            Check(first.RunId == "run-1" && second.RunId == "run-2", "run id does not affect hash");
            var reordered = new List<BuildPlacement>(valid);
            reordered.Reverse();
            var third = BuildSolver.Resolve(level, reordered, "seed-a", "run-3");
            Check(third.Hash == first.Hash, "placement order does not change the hash");

            var mystery = campaign.Find("sv-04");
            var mysteryPlan = BuildAutoPlanner.Plan(mystery);
            var seedA = BuildSolver.Resolve(mystery, mysteryPlan, "seed-unity-a", "run-a");
            var seedB = BuildSolver.Resolve(mystery, mysteryPlan, "seed-unity-b", "run-b");
            Check(seedA.Hash != seedB.Hash, "mystery seed changes the outcome hash");

            var stalled = BuildSolver.Resolve(level, new List<BuildPlacement> { new BuildPlacement(0, "Gold") }, "seed-a", "stall");
            Check(stalled.Status == BuildToppleResult.StalledStatus && stalled.Stalls.Count > 0, "partial build stalls explicitly");
            Check(stalled.Stalls[0].Reason == BuildSolver.GapReason, "missing middle stone stalls with gap: " + stalled.Stalls[0].Reason);
        });

        Test("BLD-PLAN-UNITY-01 auto planner finds a toppled, star-earning plan for every build level", () =>
        {
            var catalogPath = Path.Combine(repo, "unity", "DominoRushTumble", "Assets", "Resources", "build-levels.json");
            var campaign = BuildCampaign.FromCatalogJson(File.ReadAllText(catalogPath));
            var totalStars = 0;
            var toppled = 0;
            var notToppled = new List<string>();
            var noStar = new List<string>();
            foreach (var level in campaign.Levels)
            {
                var plan = BuildAutoPlanner.Plan(level);
                var result = BuildSolver.Resolve(level, plan, "seed-build-prototype", "auto");
                if (result.Validation.IsValid && result.IsSuccess) toppled++;
                else notToppled.Add(level.LevelId + ":" + (result.Validation.IsValid ? (result.Stalls.Count > 0 ? result.Stalls[0].Reason : result.Status) : result.Validation.Errors[0].Code));
                if (result.Stars >= 1) totalStars += result.Stars;
                else noStar.Add(level.LevelId);
            }

            Console.WriteLine("  build planner: " + toppled + "/60 toppled, avg stars " + (totalStars / 60.0).ToString("0.00", CultureInfo.InvariantCulture) + (notToppled.Count > 0 ? ", failed: " + string.Join(",", notToppled.ToArray()) : string.Empty));
            Check(noStar.Count == 0, "every level earns at least one star with its auto plan: " + string.Join(",", noStar.ToArray()));
            Check(toppled == 60, "every level can be fully toppled: " + string.Join(",", notToppled.ToArray()));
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

using System;
using System.Collections.Generic;
using System.IO;
using DominoRush.Core.Accessibility;
using DominoRush.Core.Boot;
using DominoRush.Core.Config;
using DominoRush.Core.State;
using DominoRush.Core.UI;
using DominoRush.Features.Tumble;
using NUnit.Framework;
using UnityEngine;

namespace DominoRush.Tests.EditMode
{
    public sealed class GreyboxEditModeTests
    {
        private TumbleConfig config;

        [SetUp]
        public void SetUp()
        {
            config = TumbleConfigLoader.Load();
        }

        [Test]
        public void RowRewardIconFollowsTheRewardNamedInTheRow()
        {
            Assert.AreEqual("coin", GameUiController.RewardIconKind("Milestone 50 pts -> 60c"));
            Assert.AreEqual("coin", GameUiController.RewardIconKind("Weekly: Make pushes 0/25 -> 400c + 1 card"));
            Assert.AreEqual("card", GameUiController.RewardIconKind("Upgrade landmarks 0/2 -> 1 card"));
            Assert.AreEqual("shield", GameUiController.RewardIconKind("Charged pushes 0/1 -> 1 shield"));
            Assert.AreEqual("gem", GameUiController.RewardIconKind("Kingdom Frame - 500 gems"));
            Assert.IsNull(GameUiController.RewardIconKind("#3  League Preview Rival 3"));
            Assert.IsNull(GameUiController.RewardIconKind(null));
        }

        [Test]
        public void ConfigLoadsFromResourcesAndValidates()
        {
            Assert.IsNotNull(config);
            Assert.AreEqual("g0-tumble-v2", config.configVersion);
            CollectionAssert.IsEmpty(TumbleConfigValidator.Validate(config));
            Assert.AreEqual(3, config.lanes.Length);
            Assert.AreEqual(6, config.worlds[0].landmarks.Length);
            Assert.AreEqual(6, config.worlds.Length);
            Assert.AreEqual(6, config.worlds[5].landmarks.Length);
            Assert.AreEqual(6, config.worlds[1].landmarks.Length);
            Assert.AreEqual(5, config.pushes.capacity);
            Assert.AreEqual(2, config.shields.cap);
            Assert.AreEqual(5, config.charge.max);
            Assert.AreEqual(3, config.raid.targetChoiceCount);
            Assert.AreEqual(2, config.album.liveSets);
            Assert.AreEqual(30, config.pass.tiers);
            Assert.IsFalse(config.ads.interstitials);
        }

        [Test]
        public void UnityResourcesCopyMatchesRepoConfig()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
            var repoConfig = Path.Combine(repoRoot, "config", "g0", "tumble-config.v2.json");
            var resourcesConfig = Path.Combine(Application.dataPath, "Resources", "tumble-config.v2.json");
            var streamingConfig = Path.Combine(Application.dataPath, "StreamingAssets", "tumble-config.v2.json");
            Assert.AreEqual(File.ReadAllText(repoConfig), File.ReadAllText(streamingConfig));
            Assert.IsTrue(File.Exists(repoConfig), "repo config missing at " + repoConfig);
            Assert.AreEqual(File.ReadAllText(repoConfig), File.ReadAllText(resourcesConfig));
        }

        [Test]
        public void FtueScriptGrantsFirstUpgradeRaidRelicAndShield()
        {
            var session = new PrototypeSession(config, SeededRng.MixSeed(20261224u, 0));
            var outcomes = new List<string>();
            var upgradePush = 0;
            for (var i = 0; i < 5; i++)
            {
                var result = session.Push(LaneIds.Fortune);
                Assert.IsTrue(result.ok);
                outcomes.Add(result.outcome);
                Assert.AreEqual("settled", result.timeline[result.timeline.Length - 1].kind);
                var index = session.Kingdom.CheapestAffordableIndex(session.Coins);
                if (index >= 0 && upgradePush == 0)
                {
                    var upgrade = session.TryUpgradeLandmark(index);
                    Assert.IsTrue(upgrade.ok);
                    upgradePush = session.TotalPushes;
                }
            }

            CollectionAssert.AreEqual(new[] { "coinsMedium", "coinsMedium", "raid", "relic", "shield" }, outcomes);
            Assert.AreEqual(2, upgradePush);
            Assert.AreEqual(3, session.FirstRaidPush);
            Assert.AreEqual(4, session.FirstRelicPush);
            Assert.AreEqual(5, session.FirstShieldPush);
            Assert.AreEqual(1, session.Shields);
            Assert.GreaterOrEqual(session.Album.UniqueCards, 1);
        }

        [Test]
        public void SameSeedIsDeterministicAndDifferentSeedDiffers()
        {
            var a = new PrototypeSession(config, 77u);
            var b = new PrototypeSession(config, 77u);
            var c = new PrototypeSession(config, 78u);
            var differs = false;
            for (var i = 0; i < 10; i++)
            {
                if (a.Pushes <= 0) a.RefillPushes();
                if (b.Pushes <= 0) b.RefillPushes();
                if (c.Pushes <= 0) c.RefillPushes();
                var lane = i % 2 == 0 ? LaneIds.Fortune : LaneIds.Relics;
                var ra = a.Push(lane);
                var rb = b.Push(lane);
                var rc = c.Push(lane);
                Assert.AreEqual(ra.outcome, rb.outcome);
                Assert.AreEqual(ra.coins, rb.coins);
                Assert.AreEqual(ra.outcomeId, rb.outcomeId);
                if (ra.outcome != rc.outcome || ra.coins != rc.coins) differs = true;
            }

            Assert.IsTrue(differs);
        }

        [Test]
        public void RaidAndWreckRulesAndSparringLabelsHold()
        {
            var session = new PrototypeSession(config, 9u);
            session.Push(LaneIds.Fortune);
            session.Push(LaneIds.Fortune);
            var raid = session.Push(LaneIds.Fortune);
            Assert.AreEqual(TumbleOutcomes.Raid, raid.outcome);
            Assert.IsTrue(raid.rewards.raidToken);
            Assert.IsFalse(raid.rewards.raid);
            Assert.IsTrue(session.HasPendingToken);
            var targets = session.RaidTargets();
            Assert.AreEqual(config.raid.targetChoiceCount, targets.Count);
            Assert.IsTrue(targets.TrueForAll(t => t.sparring));
            var launch = session.ResolveRaid(targets[0].id);
            Assert.IsTrue(launch.ok && launch.targetId == targets[0].id && launch.sparring);
            Assert.LessOrEqual(launch.stolen, config.rivals.stealCapCoins);
            Assert.IsFalse(session.HasPendingToken);
            foreach (var rival in session.Raids.Rivals) Assert.IsTrue(rival.sparring);

            var incoming = session.SimulateIncomingWreck();
            Assert.IsTrue(incoming.ok);
            Assert.IsFalse(incoming.blocked);
            Assert.GreaterOrEqual(incoming.landmarkIndex, 0);
            Assert.IsTrue(session.Kingdom.Landmarks[incoming.landmarkIndex].damaged);
            var repair = session.TryUpgradeLandmark(incoming.landmarkIndex);
            Assert.IsTrue(repair.ok && repair.repaired);
            Assert.IsFalse(session.Kingdom.Landmarks[incoming.landmarkIndex].damaged);
            session.Push(LaneIds.Fortune);
            session.Push(LaneIds.Fortune);
            var blocked = session.SimulateIncomingWreck();
            Assert.IsTrue(blocked.blocked);
            Assert.AreEqual(0, session.Shields);
        }

        [Test]
        public void TimelineIsOrderedForEveryOutcome()
        {
            foreach (var outcome in TumbleOutcomes.All)
            {
                var result = new TumbleResult
                {
                    ok = true,
                    outcome = outcome,
                    lane = LaneIds.Fortune,
                    rewards = new TumbleRewardSummary
                    {
                        coins = 100,
                        relicCards = outcome == TumbleOutcomes.Relic ? 1 : 0,
                        shieldDelta = outcome == TumbleOutcomes.Shield ? 1 : 0,
                        raid = outcome == TumbleOutcomes.Raid,
                        raidTargetId = "sparring-1",
                        raidStolen = 300,
                        wreck = outcome == TumbleOutcomes.Wreck,
                        wreckTargetId = "sparring-1",
                        wreckShieldBroken = true,
                    },
                };
                var timeline = TumbleTimelineBuilder.Build(config, LaneIds.Fortune, result, new SeededRng(7u));
                Assert.GreaterOrEqual(timeline.Length, 3);
                Assert.AreEqual("lineup", timeline[0].kind);
                Assert.AreEqual("settled", timeline[timeline.Length - 1].kind);
                for (var i = 1; i < timeline.Length; i++) Assert.GreaterOrEqual(timeline[i].t, timeline[i - 1].t);
            }
        }

        [Test]
        public void AccessibilityDefaultsAndResetHold()
        {
            AccessibilitySettings.Reset();
            Assert.IsFalse(AccessibilitySettings.ReducedMotion);
            Assert.IsFalse(AccessibilitySettings.HighContrast);
            Assert.IsTrue(AccessibilitySettings.HapticsEnabled);
            Assert.IsTrue(AccessibilitySettings.AudioEnabled);
            AccessibilitySettings.ReducedMotion = true;
            AccessibilitySettings.HighContrast = true;
            AccessibilitySettings.Reset();
            Assert.IsFalse(AccessibilitySettings.ReducedMotion);
            Assert.IsFalse(AccessibilitySettings.HighContrast);
        }

        [Test]
        public void HeadlessEconomyMeetsPityCapsAndWorldCompletion()
        {
            const int players = 80;
            const int days = 14;
            var dayStart = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            var completedDays = new List<double>();
            var firstUpgradeWithinTwo = 0;
            var maxMeaningfulGap = 0;
            var maxBigGap = 0;
            var maxVisibleGap = 0;
            var maxShields = 0;
            var maxSteal = 0;
            var minCoins = int.MaxValue;
            var reconcileFailures = 0;
            var pushesTotal = 0;
            for (var p = 0; p < players; p++)
            {
                var clockNow = dayStart;
                var session = new PrototypeSession(config, SeededRng.MixSeed(20261224u, p), () => clockNow);
                var meaningfulGap = 0;
                var bigGap = 0;
                var visibleGap = 0;
                var firstUpgradePush = 0;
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
                            Assert.IsTrue(result.ok);
                            pushesToday++;
                            pushesTotal++;
                            var upgraded = false;
                            while (true)
                            {
                                var index = session.Kingdom.CheapestAffordableIndex(session.Coins);
                                if (index < 0) break;
                                var upgrade = session.TryUpgradeLandmark(index);
                                if (!upgrade.ok) break;
                                if (!upgrade.repaired)
                                {
                                    upgraded = true;
                                    if (firstUpgradePush == 0)
                                    {
                                        firstUpgradePush = session.TotalPushes;
                                        if (firstUpgradePush <= config.acceptance.minFtueFirstUpgradeWithinPushes) firstUpgradeWithinTwo++;
                                    }
                                }

                                if (upgrade.worldCompleted && completeDay < 0) completeDay = day + (s / (double)config.sessions.perDay);
                            }

                            if (TumbleOutcomes.IsMeaningful(result.outcome)) meaningfulGap = 0; else meaningfulGap++;
                            if (System.Array.IndexOf(config.pity.bigMoments, result.outcome) >= 0) bigGap = 0; else bigGap++;
                            if (TumbleOutcomes.IsMeaningful(result.outcome) || upgraded) visibleGap = 0; else visibleGap++;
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

                if (completeDay >= 0) completedDays.Add(completeDay);
                if (firstUpgradePush > 0 && firstUpgradePush <= 2) { }
                if (session.MaxShieldsHeld > maxShields) maxShields = session.MaxShieldsHeld;
                if (session.MaxRaidSteal > maxSteal) maxSteal = session.MaxRaidSteal;
                if (session.MinCoinsBalance < minCoins) minCoins = session.MinCoinsBalance;
                if (session.Reconcile() != 0) reconcileFailures++;
            }

            Assert.AreEqual(players, firstUpgradeWithinTwo);
            Assert.LessOrEqual(maxMeaningfulGap, config.pity.meaningfulWithinPushes - 1);
            Assert.LessOrEqual(maxBigGap, config.acceptance.maxPushesBetweenBigMoments);
            Assert.LessOrEqual(maxVisibleGap, config.acceptance.maxPushesWithoutVisibleProgress);
            Assert.LessOrEqual(maxShields, config.shields.cap);
            Assert.LessOrEqual(maxSteal, config.rivals.stealCapCoins);
            Assert.GreaterOrEqual(minCoins, 0);
            Assert.AreEqual(0, reconcileFailures);
            Assert.GreaterOrEqual(completedDays.Count * 2, players, "world completion " + completedDays.Count + "/" + players);
            completedDays.Sort();
            var median = completedDays.Count % 2 == 0
                ? (completedDays[completedDays.Count / 2 - 1] + completedDays[completedDays.Count / 2]) * 0.5
                : completedDays[completedDays.Count / 2];
            var minDays = config.acceptance.worldCompletionMedianDaysMinTenths > 0 ? config.acceptance.worldCompletionMedianDaysMinTenths / 10.0 : config.acceptance.worldCompletionMedianDaysMin;
            var maxDays = config.acceptance.worldCompletionMedianDaysMaxTenths > 0 ? config.acceptance.worldCompletionMedianDaysMaxTenths / 10.0 : config.acceptance.worldCompletionMedianDaysMax;
            Assert.LessOrEqual(median, maxDays);
            Assert.GreaterOrEqual(median, minDays);
            Debug.Log("Unity EditMode economy: " + completedDays.Count + "/" + players + " world complete, median day " + median.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ", gaps " + maxMeaningfulGap + "/" + maxBigGap + "/" + maxVisibleGap + ", pushes " + pushesTotal);
        }

        [Test]
        public void BakedSkinManifestCoversComponentsIconsAndHeroes()
        {
            var manifestPath = Path.Combine(Application.dataPath, "Resources", "UiSkin", "ui-skin.json");
            Assert.IsTrue(File.Exists(manifestPath), "ui-skin.json missing; run UiSkinBaker.Bake");
            var manifest = JsonUtility.FromJson<DominoRush.Core.UI.UiSkin.Manifest>(File.ReadAllText(manifestPath));
            Assert.IsNotNull(manifest);
            Assert.AreEqual("royal-storybook-1", manifest.version);
            var names = new HashSet<string>();
            foreach (var sprite in manifest.sprites) names.Add(sprite.name);
            var required = new[]
            {
                "panel_parchment", "panel_velvet", "panel_gold", "sheet_frame",
                "card", "card_highlight", "card_selected", "card_locked",
                "btn_primary", "btn_secondary", "btn_tertiary", "btn_generic",
                "chip_velvet", "chip_ivory", "chip_gold", "ribbon_rose", "ribbon_gold", "ribbon_velvet", "ribbon_jade",
                "medallion_gold", "medallion_ring", "switch_on", "switch_off", "speech", "toast",
                "hero_rocco", "hero_chest", "hero_royal_chest",
                "rich_coin", "rich_gem", "rich_push", "rich_shield", "rich_card", "rich_energy", "rich_chest",
                "icon_raid", "icon_album", "icon_quests", "icon_events", "icon_pass", "icon_shop", "icon_guild",
                "icon_league", "icon_awards", "icon_world", "icon_how", "icon_settings", "icon_close", "icon_check",
                "icon_lock", "icon_more", "icon_star", "icon_rocco", "icon_trophy", "icon_compass", "icon_chest",
            };
            foreach (var name in required) Assert.IsTrue(names.Contains(name), "missing baked sprite: " + name);
            var sheetsById = new Dictionary<string, DominoRush.Core.UI.UiSkin.SheetDef>();
            foreach (var sheet in manifest.sheets) sheetsById[sheet.id] = sheet;
            foreach (var sprite in manifest.sprites)
            {
                Assert.IsTrue(sheetsById.ContainsKey(sprite.sheet), "unknown sheet for " + sprite.name);
                var sheet = sheetsById[sprite.sheet];
                Assert.Greater(sprite.w, 0, sprite.name);
                Assert.Greater(sprite.h, 0, sprite.name);
                Assert.GreaterOrEqual(sprite.x, 0, sprite.name);
                Assert.GreaterOrEqual(sprite.y, 0, sprite.name);
                Assert.LessOrEqual(sprite.x + sprite.w, sheet.width, sprite.name + " overflows sheet horizontally");
                Assert.LessOrEqual(sprite.y + sprite.h, sheet.height, sprite.name + " overflows sheet vertically");
            }

            foreach (var sheet in manifest.sheets)
            {
                Assert.IsTrue(File.Exists(Path.Combine(Application.dataPath, "Resources", "UiSkin", sheet.file + ".png")), "missing sheet " + sheet.id);
            }
        }

        [Test]
        public void TextTokensMeetContrastInNormalAndHighContrast()
        {
            var previous = AccessibilitySettings.HighContrast;
            try
            {
                AccessibilitySettings.HighContrast = false;
                AssertContrast(UiTheme.Text, UiTheme.Panel, 7f, "Text on Panel");
                AssertContrast(UiTheme.Text, UiTheme.Card, 7f, "Text on Card");
                AssertContrast(UiTheme.Text, UiTheme.InfoFill, 7f, "Text on InfoFill");
                AssertContrast(UiTheme.SelectedText, UiTheme.Selected, 7f, "SelectedText on Selected");
                AssertContrast(UiTheme.SelectedMuted, UiTheme.Selected, 4.5f, "SelectedMuted on Selected");
                AssertContrast(UiTheme.Muted, UiTheme.Panel, 4.5f, "Muted on Panel");
                AssertContrast(UiTheme.Muted, UiTheme.InfoFill, 4.5f, "Muted on InfoFill");
                AssertContrast(UiTheme.QuietText, UiTheme.ButtonQuiet, 7f, "QuietText on ButtonQuiet");
                AssertContrast(UiTheme.TextOnDark, UiTheme.ButtonDark, 7f, "TextOnDark on ButtonDark");
                AssertContrast(UiTheme.PrimaryText, UiTheme.ButtonPrimary, 3f, "PrimaryText on ButtonPrimary (large bold)");
                AssertContrast(UiTheme.Muted, UiTheme.Card, 4.5f, "Muted on Card");
                AssertContrast(UiTheme.TextOnDark, UiTheme.VelvetV3, 7f, "TextOnDark on Velvet");
                AssertContrast(UiTheme.CreamHi, UiTheme.VelvetV3, 7f, "CreamHi on Velvet");
                AssertContrast(UiTheme.AccentText, UiTheme.GoldV3, 4.5f, "AccentText on Gold");
                AssertContrast(UiTheme.InkV3, UiTheme.GoldV3, 4.5f, "Ink on Gold");

                AccessibilitySettings.HighContrast = true;
                AssertContrast(UiTheme.Text, UiTheme.Panel, 12f, "HC Text on Panel");
                AssertContrast(UiTheme.Muted, UiTheme.Panel, 7f, "HC Muted on Panel");
                AssertContrast(UiTheme.AccentText, UiTheme.Accent, 12f, "HC AccentText on Accent");
            }
            finally
            {
                AccessibilitySettings.HighContrast = previous;
            }
        }

        private static void AssertContrast(Color a, Color b, float minimum, string label)
        {
            var ratio = ContrastRatio(a, b);
            Assert.GreaterOrEqual(ratio, minimum, label + " contrast " + ratio.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " < " + minimum);
        }

        private static float ContrastRatio(Color a, Color b)
        {
            var la = RelativeLuminance(a);
            var lb = RelativeLuminance(b);
            var lighter = Mathf.Max(la, lb);
            var darker = Mathf.Min(la, lb);
            return (lighter + 0.05f) / (darker + 0.05f);
        }

        private static float RelativeLuminance(Color c)
        {
            return 0.2126f * Linear(c.r) + 0.7152f * Linear(c.g) + 0.0722f * Linear(c.b);
        }

        private static float Linear(float v)
        {
            return v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        }
    }
}

using System.Collections.Generic;

namespace DominoRush.Core.Config
{
    public static class TumbleConfigValidator
    {
        public const int SupportedSchemaVersion = 3;

        private static readonly string[] OutcomeIds =
        {
            "coinsSmall", "coinsMedium", "coinsLarge", "relic", "shield", "raid", "wreck", "jackpot",
        };

        private static readonly string[] MetricIds =
        {
            "pushes", "upgrades", "raidsOrWrecks", "chargedPushes", "bigMoments", "buildWins",
        };

        public static List<string> Validate(TumbleConfig config)
        {
            var errors = new List<string>();
            if (config == null)
            {
                errors.Add("config is required");
                return errors;
            }

            if (config.schemaVersion != SupportedSchemaVersion) errors.Add("schemaVersion must be " + SupportedSchemaVersion);
            if (string.IsNullOrEmpty(config.configVersion)) errors.Add("configVersion is required");

            var pushes = config.pushes;
            if (pushes == null || pushes.start <= 0) errors.Add("pushes.start must be a positive integer");
            if (pushes == null || pushes.capacity < pushes.start) errors.Add("pushes.capacity must be >= pushes.start");
            if (pushes == null || pushes.regenMinutes <= 0) errors.Add("pushes.regenMinutes must be positive");
            if (pushes == null || pushes.ftuePushes <= 0 || pushes.ftuePushes > pushes.start) errors.Add("pushes.ftuePushes must fit within pushes.start");

            if (config.shields == null || config.shields.cap < 1) errors.Add("shields.cap must be at least 1");
            if (config.charge == null || config.charge.max < 1) errors.Add("charge.max must be positive");

            var lanes = config.lanes ?? new LaneConfig[0];
            if (lanes.Length != 3) errors.Add("exactly three lanes are required");
            var laneIds = new HashSet<string>();
            foreach (var lane in lanes)
            {
                if (lane == null || string.IsNullOrEmpty(lane.id)) continue;
                laneIds.Add(lane.id);
                if (string.IsNullOrEmpty(lane.name)) errors.Add("lane " + lane.id + " needs a name");
                ValidateLaneWeights(errors, lane.id, "weights", lane.weights);
                ValidateLaneWeights(errors, lane.id, "chargedWeights", lane.chargedWeights);
            }

            foreach (var required in new[] { "fortune", "relics", "guard" })
            {
                if (!laneIds.Contains(required)) errors.Add("lane " + required + " is required");
            }

            var policy = config.lanePolicyBp;
            var policyTotal = policy == null ? 0 : policy.fortune + policy.relics + policy.guard;
            if (policyTotal != 10000) errors.Add("lanePolicyBp must total 10000 (got " + policyTotal + ")");

            var rewards = config.rewards;
            if (rewards == null)
            {
                errors.Add("rewards is required");
            }
            else
            {
                ValidateRange(errors, "rewards.coinsSmall", rewards.coinsSmall);
                ValidateRange(errors, "rewards.coinsMedium", rewards.coinsMedium);
                ValidateRange(errors, "rewards.coinsLarge", rewards.coinsLarge);
                ValidateRange(errors, "rewards.jackpot", rewards.jackpot);
                if (rewards.shieldOverflowCoins < 0) errors.Add("rewards.shieldOverflowCoins must be non-negative");
                if (rewards.relicCards < 1) errors.Add("rewards.relicCards must be at least 1");
                if (rewards.jackpotRelicCards < 0) errors.Add("rewards.jackpotRelicCards must be non-negative");
                if (rewards.wreckShieldCoins < 1 || rewards.wreckDamageCoins < rewards.wreckShieldCoins) errors.Add("rewards wreck coins must be positive, damage at least the shield break");
            }

            var pity = config.pity;
            if (pity == null)
            {
                errors.Add("pity is required");
            }
            else
            {
                if (pity.meaningfulWithinPushes < 1) errors.Add("pity.meaningfulWithinPushes must be positive");
                if (pity.bigMomentWithinPushes < 1) errors.Add("pity.bigMomentWithinPushes must be positive");
                if (pity.firstRaidWithinPushes < 1) errors.Add("pity.firstRaidWithinPushes must be positive");
                if (pity.firstShieldWithinPushes < 1) errors.Add("pity.firstShieldWithinPushes must be positive");
                if (pity.bigMoments == null || pity.bigMoments.Length == 0) errors.Add("pity.bigMoments must list valid outcomes");
                else
                {
                    foreach (var big in pity.bigMoments)
                    {
                        if (System.Array.IndexOf(OutcomeIds, big) < 0) errors.Add("pity.bigMoments outcome " + big + " is not valid");
                    }
                }
            }

            if (config.ftue == null || config.ftue.script == null || config.ftue.script.Length == 0)
            {
                errors.Add("ftue.script must not be empty");
            }
            else
            {
                foreach (var step in config.ftue.script)
                {
                    if (step == null || step.push < 1) errors.Add("ftue step push must be positive");
                    else if (System.Array.IndexOf(OutcomeIds, step.outcome) < 0) errors.Add("ftue outcome " + step.outcome + " is not valid");
                }
            }

            if (config.ftue == null || config.ftue.stages == null || config.ftue.stages.Length == 0)
            {
                errors.Add("ftue.stages must not be empty");
            }
            else
            {
                var stageKeys = new HashSet<string>();
                foreach (var stage in config.ftue.stages)
                {
                    if (stage == null || string.IsNullOrEmpty(stage.key)) errors.Add("ftue stage needs a key");
                    else if (!stageKeys.Add(stage.key)) errors.Add("ftue stage " + stage.key + " is duplicated");
                    if (stage != null && (string.IsNullOrEmpty(stage.title) || string.IsNullOrEmpty(stage.bubble))) errors.Add("ftue stage " + stage.key + " needs a title and bubble");
                }
            }

            if (config.sessions == null || config.sessions.perDay < 1 || 1440 % config.sessions.perDay != 0) errors.Add("sessions.perDay must divide 1440");
            if (config.sessions == null || config.sessions.pushesPerSession < 1) errors.Add("sessions.pushesPerSession must be positive");

            var rivals = config.rivals;
            if (rivals == null)
            {
                errors.Add("rivals is required");
            }
            else
            {
                if (rivals.rivalCount < 1) errors.Add("rivals.rivalCount must be positive");
                if (rivals.stealShareBp <= 0 || rivals.stealShareBp > 10000) errors.Add("rivals.stealShareBp must be in (0, 10000]");
                if (rivals.stealCapCoins <= 0) errors.Add("rivals.stealCapCoins must be positive");
                if (rivals.minVaultForRaid <= 0) errors.Add("rivals.minVaultForRaid must be positive");
                if (rivals.shieldedStealBp <= 0 || rivals.shieldedStealBp > 10000) errors.Add("rivals.shieldedStealBp must be in (0, 10000]");
                if (rivals.maxAccrualDays < 1) errors.Add("rivals.maxAccrualDays must be positive");
                ValidateRivalProfiles(errors, rivals);
            }

            var raid = config.raid;
            if (raid == null)
            {
                errors.Add("raid is required");
            }
            else
            {
                if (raid.targetChoiceCount < 1) errors.Add("raid.targetChoiceCount must be positive");
                if (rivals != null && raid.targetChoiceCount > rivals.rivalCount) errors.Add("raid.targetChoiceCount cannot exceed rivals.rivalCount");
                if (raid.revengeBonusBp < 0 || raid.revengeBonusBp > 10000) errors.Add("raid.revengeBonusBp must be within 0..10000");
                if (raid.revengeHours < 1) errors.Add("raid.revengeHours must be positive");
            }

            if (config.tour == null || config.tour.growthPercent < 0 || config.tour.coinBonusPercent < 0 || config.tour.worldBonusPercent < 0 || config.tour.goalBonusPercent < 0) errors.Add("tour needs a growth and a coin bonus");

            var incoming = config.incoming;
            if (incoming == null || incoming.windowHours < 1 || incoming.maxPerReturn < 0 || incoming.startAfterPushes < 0) errors.Add("incoming needs a window, a limit per return and a start");
            else
            {
                if (incoming.attackChanceBp < 0 || incoming.attackChanceBp > 10000) errors.Add("incoming.attackChanceBp must be within 0..10000");
                if (incoming.repairCoins < 0 || incoming.blockRewardCoins < 0) errors.Add("incoming coins must be non-negative");
                if (incoming.rebuildRewardCoins < 0 || incoming.rebuildRewardCoins > incoming.repairCoins) errors.Add("incoming.rebuildRewardCoins must not exceed repairCoins");
            }

            var combo = config.combo;
            if (combo == null || combo.perfectWindowMs < 1 || combo.goodWindowMs < combo.perfectWindowMs || combo.goodWindowMs > 230) errors.Add("combo needs a perfect window inside a good window of at most 230 ms");
            else if (combo.goodCoins < 0 || combo.perfectCoins < combo.goodCoins || combo.harmonyCoins < 0 || combo.pairCoins < 0 || combo.tripleCoins < combo.pairCoins || combo.fourCoins < combo.tripleCoins) errors.Add("combo coins must be non-negative and grow with the grade and the run");
            else if (combo.goodPercent < 0 || combo.perfectPercent < combo.goodPercent || combo.harmonyPercent < 0 || combo.pairPercent < 0 || combo.triplePercent < combo.pairPercent || combo.fourPercent < combo.triplePercent) errors.Add("combo percents must be non-negative and grow with the grade and the run");
            else if (combo.stormEnergy < 1 || combo.laneGift < 0) errors.Add("combo.stormEnergy must be at least 1 and laneGift non-negative");

            if (config.worldRewards == null || config.worldRewards.landmarkGems < 0 || config.worldRewards.worldGems < 0) errors.Add("worldRewards must be non-negative");
            if (config.build == null || config.build.coinsPerStar < 0 || config.build.gemsPerStar < 0 || config.build.autoMaxStars < 1 || config.build.autoMaxStars > 3) errors.Add("build rewards must be non-negative and autoMaxStars within 1..3");

            var album = config.album;
            if (album == null)
            {
                errors.Add("album is required");
            }
            else
            {
                if (album.sets < 1) errors.Add("album.sets must be positive");
                if (album.cardsPerSet < 1) errors.Add("album.cardsPerSet must be positive");
                if (album.liveSets < 1 || album.liveSets > album.sets) errors.Add("album.liveSets must be within 1..sets");
                if (album.duplicateDust < 1) errors.Add("album.duplicateDust must be positive");
                if (album.craftCostDust < 1) errors.Add("album.craftCostDust must be positive");
                if (album.setCompletionCoins < 0) errors.Add("album.setCompletionCoins must be non-negative");
                if (album.setCompletionGems < 0 || album.completeCardCoins < 0) errors.Add("album rewards must be non-negative");
            }

            var worlds = config.worlds ?? new WorldConfig[0];
            if (worlds.Length < 2) errors.Add("at least two worlds are required");
            if (config.design != null && worlds.Length != config.design.worlds) errors.Add("worlds must match design.worlds");
            var materials = config.materials;
            if (materials == null || materials.shields == null || materials.dust == null || materials.shields.Length != worlds.Length || materials.dust.Length != worlds.Length) errors.Add("materials need one number of shields and dust for each world");
            else
            {
                foreach (var shields in materials.shields) if (shields < 0 || config.shields != null && shields > config.shields.cap) errors.Add("materials.shields must fit in the wallet");
                foreach (var dust in materials.dust) if (dust < 0) errors.Add("materials.dust must be non-negative");
                if (materials.shields[0] != 0 || materials.dust[0] != 0) errors.Add("the first world costs coins only");
            }

            var expectedLandmarks = config.design == null ? 6 : config.design.landmarksPerWorld;
            var expectedSteps = config.design == null ? 4 : config.design.upgradeStepsPerLandmark;
            var worldIds = new HashSet<string>();
            var landmarkIds = new HashSet<string>();
            foreach (var world in worlds)
            {
                if (world == null) continue;
                if (string.IsNullOrEmpty(world.id)) errors.Add("world needs an id");
                else if (!worldIds.Add(world.id)) errors.Add("world " + world.id + " is duplicated");
                if (string.IsNullOrEmpty(world.name)) errors.Add("world " + world.id + " needs a name");
                var landmarks = world.landmarks ?? new LandmarkConfig[0];
                if (landmarks.Length != expectedLandmarks) errors.Add("world " + world.id + " must have " + expectedLandmarks + " landmarks");
                foreach (var landmark in landmarks)
                {
                    if (landmark == null) continue;
                    if (string.IsNullOrEmpty(landmark.id)) errors.Add("landmark needs an id in world " + world.id);
                    else if (!landmarkIds.Add(landmark.id)) errors.Add("landmark " + landmark.id + " is duplicated");
                    var steps = landmark.steps ?? new int[0];
                    if (steps.Length != expectedSteps) errors.Add("landmark " + landmark.id + " must have " + expectedSteps + " steps");
                    for (var i = 0; i < steps.Length; i++)
                    {
                        if (steps[i] <= 0 || (i > 0 && steps[i] <= steps[i - 1]))
                        {
                            errors.Add("landmark " + landmark.id + " steps must rise");
                            break;
                        }
                    }
                }
            }

            if (config.dailies == null || config.dailies.giftPushes < 0) errors.Add("dailies.giftPushes must be non-negative");
            else if (config.dailies.minHoursForGift < 1) errors.Add("dailies.minHoursForGift must be positive");

            ValidateQuests(errors, config.quests);
            ValidateStreaks(errors, config.streaks);
            ValidateEvents(errors, config.events);
            ValidatePass(errors, config.pass);
            ValidateShop(errors, config.shop);
            ValidateAds(errors, config.ads);
            ValidateLevels(errors, config.levels);
            ValidateLeague(errors, config.league);
            ValidateGuild(errors, config.guild);
            ValidateAchievements(errors, config.achievements);
            ValidateAcceptance(errors, config.acceptance);

            return errors;
        }

        private static void ValidateRivalProfiles(List<string> errors, RivalsConfig rivals)
        {
            var profiles = rivals.profiles ?? new RivalProfile[0];
            if (profiles.Length != rivals.rivalCount) errors.Add("rivals.profiles must match rivals.rivalCount");
            var ids = new HashSet<string>();
            foreach (var profile in profiles)
            {
                if (profile == null || string.IsNullOrEmpty(profile.id) || string.IsNullOrEmpty(profile.name)) { errors.Add("rival needs an id and a name"); continue; }
                if (!ids.Add(profile.id)) errors.Add("rival " + profile.id + " is duplicated");
                if (profile.startingVaultCoins < 0 || profile.vaultIncomePerDayCoins < 0 || profile.vaultCapCoins < profile.startingVaultCoins) errors.Add("rival " + profile.id + " vault must fit within its cap");
                if (profile.shieldChanceBp < 0 || profile.shieldChanceBp > 10000) errors.Add("rival " + profile.id + " shieldChanceBp must be within 0..10000");
                if (profile.strikeWindowBp < 1000 || profile.strikeWindowBp > 20000) errors.Add("rival " + profile.id + " strikeWindowBp must be within 1000..20000");
                if (profile.strikeBonusBp < 1000 || profile.strikeBonusBp > 30000) errors.Add("rival " + profile.id + " strikeBonusBp must be within 1000..30000");
                if (profile.strikeMissBp < 1000 || profile.strikeMissBp > 10000) errors.Add("rival " + profile.id + " strikeMissBp must be within 1000..10000");
            }
        }

        private static void ValidateLaneWeights(List<string> errors, string laneId, string name, LaneWeights weights)
        {
            if (weights == null)
            {
                errors.Add("lane " + laneId + " needs " + name);
                return;
            }

            var total = 0;
            foreach (var outcome in OutcomeIds)
            {
                var weight = weights.Get(outcome);
                if (weight < 0) errors.Add("lane " + laneId + " " + name + " for " + outcome + " must be non-negative");
                total += weight;
            }

            if (total != 100) errors.Add("lane " + laneId + " " + name + " must total 100 (got " + total + ")");
            if (weights.raid <= 0) errors.Add("lane " + laneId + " must keep raid outcomes possible");
            if (weights.wreck <= 0) errors.Add("lane " + laneId + " must keep wreck outcomes possible");
            if (weights.jackpot <= 0) errors.Add("lane " + laneId + " must keep jackpot outcomes possible");
        }

        private static void ValidateQuests(List<string> errors, QuestConfig quests)
        {
            if (quests == null)
            {
                errors.Add("quests is required");
                return;
            }

            if (quests.dailySlots < 1) errors.Add("quests.dailySlots must be positive");
            var pool = quests.dailyPool ?? new QuestDef[0];
            if (pool.Length < quests.dailySlots) errors.Add("quests.dailyPool must hold at least dailySlots");
            if (quests.weekly == null || quests.weekly.Length == 0) errors.Add("quests.weekly must not be empty");
            var ids = new HashSet<string>();
            foreach (var quest in pool) ValidateQuest(errors, "daily", quest, ids);
            if (quests.weekly != null)
            {
                foreach (var quest in quests.weekly) ValidateQuest(errors, "weekly", quest, ids);
            }
        }

        private static void ValidateQuest(List<string> errors, string scope, QuestDef quest, HashSet<string> ids)
        {
            if (quest == null || string.IsNullOrEmpty(quest.id))
            {
                errors.Add(scope + " quest needs an id");
                return;
            }

            if (!ids.Add(quest.id)) errors.Add("quest " + quest.id + " is duplicated");
            if (System.Array.IndexOf(MetricIds, quest.metric) < 0) errors.Add("quest " + quest.id + " metric " + quest.metric + " is invalid");
            if (quest.target < 1) errors.Add("quest " + quest.id + " target must be positive");
            if (quest.coins < 0 || quest.card < 0 || quest.shield < 0 || quest.push < 0 || quest.gem < 0) errors.Add("quest " + quest.id + " rewards must be non-negative");
            if (quest.coins + quest.card + quest.shield + quest.push + quest.gem <= 0) errors.Add("quest " + quest.id + " must grant a reward");
        }

        private static void ValidateStreaks(List<string> errors, StreakConfig streaks)
        {
            if (streaks == null)
            {
                errors.Add("streaks is required");
                return;
            }

            if (streaks.days == null || streaks.days.Length != 7) errors.Add("streaks.days must have seven days");
            if (streaks.missFallbackDays < 1) errors.Add("streaks.missFallbackDays must be at least 1");
            if (streaks.minHoursBetween < 0) errors.Add("streaks.minHoursBetween must be non-negative");
            if (streaks.days == null) return;
            for (var i = 0; i < streaks.days.Length; i++)
            {
                var day = streaks.days[i];
                if (day == null) continue;
                if (day.day != i + 1) errors.Add("streak day at index " + i + " must be " + (i + 1));
                if (day.coins < 0 || day.push < 0 || day.card < 0 || day.shield < 0 || day.gem < 0) errors.Add("streak day " + day.day + " rewards must be non-negative");
                if (day.coins + day.push + day.card + day.shield + day.gem <= 0) errors.Add("streak day " + day.day + " must grant a reward");
            }
        }

        private static void ValidateEvents(List<string> errors, EventDef[] events)
        {
            if (events == null || events.Length == 0)
            {
                errors.Add("events must not be empty");
                return;
            }

            var ids = new HashSet<string>();
            foreach (var def in events)
            {
                if (def == null || string.IsNullOrEmpty(def.id))
                {
                    errors.Add("event needs an id");
                    continue;
                }

                if (!ids.Add(def.id)) errors.Add("event " + def.id + " is duplicated");
                if (string.IsNullOrEmpty(def.name)) errors.Add("event " + def.id + " needs a name");
                if (def.durationHours < 1) errors.Add("event " + def.id + " durationHours must be positive");
                if (def.pointsPerPush < 0 || def.pointsPerBigMoment < 0 || def.pointsPerRaidOrWreck < 0 || def.pointsPerChargedPush < 0) errors.Add("event " + def.id + " points must be non-negative");
                var milestones = def.milestones ?? new int[0];
                if (milestones.Length == 0) errors.Add("event " + def.id + " needs milestones");
                for (var i = 0; i < milestones.Length; i++)
                {
                    if (milestones[i] <= 0 || (i > 0 && milestones[i] <= milestones[i - 1])) errors.Add("event " + def.id + " milestones must rise");
                }

                if (def.milestoneCoins == null || def.milestoneCoins.Length != milestones.Length) errors.Add("event " + def.id + " milestoneCoins must match milestones");
                if (def.milestoneCards == null || def.milestoneCards.Length != milestones.Length) errors.Add("event " + def.id + " milestoneCards must match milestones");
                if (def.milestoneShields == null || def.milestoneShields.Length != milestones.Length) errors.Add("event " + def.id + " milestoneShields must match milestones");
            }
        }

        private static void ValidatePass(List<string> errors, PassConfig pass)
        {
            if (pass == null)
            {
                errors.Add("pass is required");
                return;
            }

            if (pass.tiers != 30) errors.Add("pass.tiers must be 30");
            if (pass.xpPerTier < 1) errors.Add("pass.xpPerTier must be positive");
            if (pass.freeTierCoins < 0 || pass.premiumTierCoins < 0) errors.Add("pass tier coins must be non-negative");
            if (pass.seasonDays < 1) errors.Add("pass.seasonDays must be positive");
            if (pass.freeEveryTiers < 1 || pass.freeMilestoneGems < 0) errors.Add("pass free milestones must be valid");
            if (pass.premiumEveryTiers < 1) errors.Add("pass.premiumEveryTiers must be positive");
        }

        private static void ValidateShop(List<string> errors, ShopConfig shop)
        {
            if (shop == null)
            {
                errors.Add("shop is required");
                return;
            }

            if (shop.dailySpendCapGems < 0) errors.Add("shop.dailySpendCapGems must be non-negative");
            var skus = shop.skus ?? new ShopSku[0];
            if (skus.Length == 0) errors.Add("shop.skus must not be empty");
            var ids = new HashSet<string>();
            foreach (var sku in skus)
            {
                if (sku == null || string.IsNullOrEmpty(sku.id))
                {
                    errors.Add("shop sku needs an id");
                    continue;
                }

                if (!ids.Add(sku.id)) errors.Add("shop sku " + sku.id + " is duplicated");
                if (string.IsNullOrEmpty(sku.name)) errors.Add("shop sku " + sku.id + " needs a name");
                if (sku.coins < 0 || sku.cards < 0 || sku.shields < 0 || sku.pushes < 0 || sku.gems < 0 || sku.priceCents < 0) errors.Add("shop sku " + sku.id + " values must be non-negative");
                // No store billing exists yet: an item with a money price could only be given away or faked.
                if (sku.gems < 1 || sku.priceCents != 0) errors.Add("shop sku " + sku.id + " must cost gems, not money");
                if (string.IsNullOrEmpty(sku.priceLabel)) errors.Add("shop sku " + sku.id + " needs a deterministic priceLabel");
            }
        }

        private static void ValidateAds(List<string> errors, AdsConfig ads)
        {
            if (ads == null)
            {
                errors.Add("ads is required");
                return;
            }

            if (string.IsNullOrEmpty(ads.label)) errors.Add("ads.label is required");
            if (ads.interstitials) errors.Add("ads.interstitials must stay false (no interstitials)");
            var placements = ads.placements ?? new AdPlacement[0];
            var ids = new HashSet<string>();
            foreach (var placement in placements)
            {
                if (placement == null || string.IsNullOrEmpty(placement.id))
                {
                    errors.Add("ad placement needs an id");
                    continue;
                }

                if (!ids.Add(placement.id)) errors.Add("ad placement " + placement.id + " is duplicated");
                if (string.IsNullOrEmpty(placement.rewardType)) errors.Add("ad placement " + placement.id + " needs a rewardType");
                if (placement.amount < 1) errors.Add("ad placement " + placement.id + " amount must be positive");
                if (placement.dailyCap < 1) errors.Add("ad placement " + placement.id + " dailyCap must be positive");
            }
        }

        private static readonly string[] AchievementMetrics =
        {
            "pushes", "upgrades", "bigMoments", "raidsOrWrecks", "chargedPushes", "cards", "setsCompleted",
            "worldsCompleted", "landmarksCompleted", "level", "streakClaims", "questsClaimed", "eventsClaimed",
            "passTiersClaimed", "shopPurchases", "buildStars",
        };

        private static void ValidateAchievements(List<string> errors, AchievementDef[] achievements)
        {
            var list = achievements ?? new AchievementDef[0];
            if (list.Length < 12) { errors.Add("achievements must define at least 12 entries"); return; }
            var ids = new HashSet<string>();
            foreach (var def in list)
            {
                if (def == null || string.IsNullOrEmpty(def.id)) { errors.Add("achievement needs an id"); continue; }
                if (!ids.Add(def.id)) errors.Add("achievement " + def.id + " is duplicated");
                if (string.IsNullOrEmpty(def.name) || string.IsNullOrEmpty(def.description)) errors.Add("achievement " + def.id + " needs a name and description");
                if (System.Array.IndexOf(AchievementMetrics, def.metric) < 0) errors.Add("achievement " + def.id + " metric " + def.metric + " is invalid");
                if (def.target < 1) errors.Add("achievement " + def.id + " target must be positive");
                if (def.coins < 0 || def.cards < 0 || def.shields < 0 || def.pushes < 0) errors.Add("achievement " + def.id + " rewards must be non-negative");
                if (def.coins + def.cards + def.shields + def.pushes <= 0) errors.Add("achievement " + def.id + " must grant a reward");
            }
        }

        private static void ValidateLevels(List<string> errors, LevelsConfig levels)
        {
            if (levels == null || levels.thresholds == null || levels.thresholds.Length == 0) { errors.Add("levels.thresholds must not be empty"); return; }
            for (var i = 0; i < levels.thresholds.Length; i++)
            {
                if (levels.thresholds[i] <= 0 || (i > 0 && levels.thresholds[i] <= levels.thresholds[i - 1])) { errors.Add("levels.thresholds must rise"); break; }
            }

            if (levels.levelUpPushes < 0 || levels.levelUpCoins < 0 || levels.levelUpGems < 0) errors.Add("levels rewards must be non-negative");
        }

        private static void ValidateLeague(List<string> errors, LeagueConfig league)
        {
            if (league == null) { errors.Add("league is required"); return; }
            if (league.size < 2) errors.Add("league.size must be at least 2");
            if (league.tierMaxRanks == null || league.tierCoins == null || league.tierMaxRanks.Length != league.tierCoins.Length || league.tierMaxRanks.Length == 0) errors.Add("league tier rewards must align");
            if (league.upgradeCrowns < 0 || league.raidCrowns < 0 || league.milestoneCrowns < 0) errors.Add("league crowns must be non-negative");
        }

        private static void ValidateGuild(List<string> errors, GuildConfig guild)
        {
            if (guild == null) { errors.Add("guild is required"); return; }
            if (guild.size < 1) errors.Add("guild.size must be positive");
            if (guild.requestCoins < 0 || guild.cardsPerRequest < 0 || guild.chestXpPerAction < 0 || guild.chestXpPerLevel < 1) errors.Add("guild values must be valid");
            if (guild.quickChat == null || guild.quickChat.Length != 3) errors.Add("guild.quickChat must have three canned phrases");
        }

        private static void ValidateAcceptance(List<string> errors, AcceptanceConfig acceptance)
        {
            if (acceptance == null || acceptance.coinFlowBandsBp == null)
            {
                errors.Add("acceptance coin flow bands are required");
                return;
            }

            ValidateBand(errors, "tumble", acceptance.coinFlowBandsBp.tumble);
            ValidateBand(errors, "raid", acceptance.coinFlowBandsBp.raid);
            ValidateBand(errors, "questsEvents", acceptance.coinFlowBandsBp.questsEvents);
            ValidateBand(errors, "giftsAds", acceptance.coinFlowBandsBp.giftsAds);
            if (acceptance.worldCompletionMedianDaysMax < acceptance.worldCompletionMedianDaysMin) errors.Add("acceptance world completion min must not exceed max");
            if (acceptance.worldCompletionMedianDaysMinTenths > 0 && acceptance.worldCompletionMedianDaysMaxTenths < acceptance.worldCompletionMedianDaysMinTenths) errors.Add("acceptance world completion tenths min must not exceed max");
        }

        private static void ValidateRange(List<string> errors, string name, CoinRange range)
        {
            if (range == null || range.min <= 0 || range.max < range.min) errors.Add(name + " needs 0 < min <= max");
        }

        private static void ValidateBand(List<string> errors, string name, int[] band)
        {
            if (band == null || band.Length != 2 || band[0] < 0 || band[1] > 10000 || band[0] > band[1])
            {
                errors.Add("acceptance band for " + name + " must be [low, high] within 0..10000");
            }
        }
    }
}

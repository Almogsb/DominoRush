using System;
using System.Collections.Generic;
using DominoRush.Core.Accessibility;
using DominoRush.Core.Config;
using DominoRush.Core.Save;
using DominoRush.Features.Album;
using DominoRush.Features.Build;
using DominoRush.Features.Guild;
using DominoRush.Features.Kingdom;
using DominoRush.Features.Progression;
using DominoRush.Features.Shop;
using DominoRush.Features.Raid;
using DominoRush.Features.Tumble;

namespace DominoRush.Core.State
{
    public interface ILocalGameApi
    {
        TumbleResult Push(string lane);
        RaidLaunchResult ResolveRaid(string targetId, int stokeBonusBp = -1);
        WreckResult ResolveWreck(string targetId);
        KingdomUpgradeResult TryUpgradeLandmark(int index);
        IncomingWreckResult SimulateIncomingWreck();
        int Coins { get; }
        int Shields { get; }
        int Pushes { get; }
        int Revision { get; }
    }

    public sealed class IncomingWreckResult
    {
        public bool ok;
        public bool blocked;
        public string landmarkId;
        public int landmarkIndex = -1;
        public string attackerId;
        public bool revengeGranted;
        public int coins;
    }

    public sealed class BuildRewardResult
    {
        public int newStars;
        public int coins;
        public int gems;
        public int countedStars;
    }

    public sealed class PrototypeSession : ILocalGameApi
    {
        public readonly TumbleConfig Config;
        public readonly SeededRng Rng;
        public readonly TumbleRunService Run;
        public readonly RaidService RaidSvc;
        public readonly KingdomState Kingdom;
        public readonly RaidState Raids;
        public readonly AlbumState Album;
        public readonly QuestBoard Quests;
        public readonly StreakBoard Streak;
        public readonly EventBoard Events;
        public readonly PassBoard Pass;
        public readonly LeagueBoard League;
        public readonly GuildPreview Guild;
        public readonly ShopState Shop;
        public readonly AdState Ads;
        public readonly AchievementBoard Achievements;
        public Func<DateTime> Clock = () => DateTime.UtcNow;

        public TumbleResolverState ResolverState => Run.State;
        public int Coins { get; private set; }
        public int Gems { get; private set; }
        public int Shields { get; private set; }
        public int Pushes { get; private set; }
        public int Revision { get; private set; }
        public int TotalPushes => Run.State.totalPushes;
        public int Charge => Run.Charge;
        public int ChargeMax => Run.ChargeMax;
        public bool FirstSocialWin { get; private set; }
        public int BigMoments { get; private set; }
        public int WrecksResolved { get; private set; }
        public int StreakClaims { get; private set; }
        public int QuestsClaimed { get; private set; }
        public int EventMilestonesClaimed { get; private set; }
        public int PassTiersClaimed { get; private set; }
        public int ShopPurchases { get; private set; }
        public int RaidsToday { get; private set; }
        public int XP { get; private set; }
        public int Level { get; private set; } = 1;

        public DateTime LastRefillUtc { get; private set; }
        public DateTime LastGiftUtc { get; private set; }
        public DateTime LastRivalDayUtc { get; private set; }
        public DateTime LastAttackCheckUtc { get; private set; }
        public int GemsEarned { get; private set; }
        private readonly List<IncomingWreckResult> incomingReports = new List<IncomingWreckResult>();

        public int FaucetTumble { get; private set; }
        public int FaucetRaid { get; private set; }
        public int FaucetQuestsEvents { get; private set; }
        public int FaucetGiftsAds { get; private set; }
        public int SinkCoins { get; private set; }
        public int MinCoinsBalance { get; private set; }
        public int MaxShieldsHeld { get; private set; }
        public int MaxRaidSteal { get; private set; }

        public int RelicsGranted { get; private set; }
        public int Jackpots { get; private set; }
        public int RaidsLaunched { get; private set; }
        public int WreckShieldBreaks { get; private set; }
        public int WreckDamages { get; private set; }
        public int IncomingWrecks { get; private set; }
        public int IncomingBlocked { get; private set; }
        public int IncomingDamaged { get; private set; }
        public int Upgrades { get; private set; }
        public int ChargedPushes { get; private set; }
        public int ChargedBigMoments { get; private set; }
        public int SetCompletionRewards { get; private set; }
        public int PushesToday { get; private set; }
        public int UpgradesToday { get; private set; }
        public int RaidsOrWrecksToday { get; private set; }
        public int DailyCycles { get; private set; }
        public int DailyGiftCount { get; private set; }
        public string TodayKey { get; private set; }
        public int DuplicateCards => Album.Duplicates;
        public int CraftedCards => Album.Crafted;

        public TumbleResult LastResult { get; private set; }
        public TumbleResult PreviousResult { get; private set; }
        public RaidLaunchResult LastRaidResolution { get; private set; }
        public WreckResult LastWreckResolution { get; private set; }
        public int FirstRaidPush { get; private set; }
        public int FirstShieldPush { get; private set; }
        public int FirstRelicPush { get; private set; }
        public string LastLane { get; private set; } = LaneIds.Fortune;
        public readonly List<TumbleResult> History = new List<TumbleResult>();
        public uint SeedValue { get; private set; }

        public bool WorldCompleted => Kingdom.IsComplete;
        public bool FtueFinished { get; private set; }
        public string BuildStars { get; private set; } = string.Empty;

        // Hints of today, saved: a restart does not buy the stars back, a new day does.
        private string buildHints = string.Empty;
        private string buildHintsDay = string.Empty;

        public int HintsUsed(string levelId)
        {
            return buildHintsDay == DayKey(Clock()) ? BuildCampaign.GetStars(BuildCampaign.ParseStars(buildHints), levelId) : 0;
        }

        // Counts to three, where a puzzle already pays its last star.
        public int UseHint(string levelId)
        {
            var used = Math.Min(3, HintsUsed(levelId) + 1);
            if (buildHintsDay != DayKey(Clock())) buildHints = string.Empty;
            buildHintsDay = DayKey(Clock());
            buildHints = BuildCampaign.EncodeStars(BuildCampaign.MergeBest(BuildCampaign.ParseStars(buildHints), levelId, used));
            Revision++;
            return used;
        }

        // The first hint is free; every further one costs a star, down to the one that opens the next puzzle.
        public int StarsWithHints(int hints)
        {
            return hints <= 1 ? 3 : Math.Max(Config.build.autoMaxStars, 4 - hints);
        }

        // Pays for stars above the best result of the level, so replaying a level never pays twice.
        public BuildRewardResult RecordBuildResult(string levelId, int stars, int hints)
        {
            var result = new BuildRewardResult { countedStars = Math.Min(stars, StarsWithHints(hints)) };
            if (string.IsNullOrEmpty(levelId) || stars <= 0) return result;
            var now = Clock();
            EnsureDay(now);
            Quests.EnsurePeriod(now);
            Quests.Record("buildWins");
            var best = BuildCampaign.ParseStars(BuildStars);
            result.newStars = Math.Max(0, result.countedStars - BuildCampaign.GetStars(best, levelId));
            if (result.newStars > 0)
            {
                BuildStars = BuildCampaign.EncodeStars(BuildCampaign.MergeBest(best, levelId, result.countedStars));
                result.coins = result.newStars * Config.build.coinsPerStar;
                result.gems = result.newStars * Config.build.gemsPerStar;
                AddCoins(result.coins, Faucet.QuestsEvents);
                AddGems(result.gems);
            }

            Revision++;
            return result;
        }

        public int BuildStarsTotal
        {
            get
            {
                var total = 0;
                foreach (var pair in BuildCampaign.ParseStars(BuildStars)) total += pair.Value;
                return total;
            }
        }

        // Returns the pushes that the end of the lessons pays, once.
        public int MarkFtueFinished()
        {
            if (FtueFinished) return 0;
            FtueFinished = true;
            Pushes += Config.pushes.ropesGift;
            Revision++;
            return Config.pushes.ropesGift;
        }

        public bool FtueConsumed()
        {
            return FtueFinished;
        }

        public int FtueProgress()
        {
            if (TotalPushes == 0) return 0;
            if (Upgrades == 0) return 1;
            if (RaidsLaunched == 0) return 2;
            if (FirstRelicPush == 0) return 3;
            if (FirstShieldPush == 0) return 4;
            return 5;
        }
        public bool HasPendingToken => RaidSvc.HasPendingToken;
        public string PendingTokenKind => RaidSvc.PendingTokenKind;
        public string PendingTokenId => RaidSvc.PendingTokenId;
        public string RevengeTargetId => RaidSvc.ActiveRevengeTarget(Clock());
        public string RevengeOwnerId => RaidSvc.RevengeTargetId;
        public DateTime RevengeExpiresUtc => RaidSvc.RevengeExpiresUtc;

        public PrototypeSession(TumbleConfig config, uint seed, Func<DateTime> clock = null)
        {
            Config = config;
            SeedValue = seed;
            Rng = new SeededRng(seed);
            if (clock != null) Clock = clock;
            Run = new TumbleRunService(config);
            RaidSvc = new RaidService(config);
            Kingdom = new KingdomState(config);
            Raids = RaidSvc.Raids;
            Album = new AlbumState(config);
            var now = Clock();
            Quests = new QuestBoard(config, now);
            Streak = new StreakBoard(config);
            Events = new EventBoard(config, now);
            Pass = new PassBoard(config);
            League = new LeagueBoard(config, now);
            Guild = new GuildPreview(config, now);
            Shop = new ShopState(config);
            Ads = new AdState(config, now);
            Achievements = new AchievementBoard();
            Pushes = config.pushes.start;
            LastRefillUtc = now;
            LastGiftUtc = now;
            LastRivalDayUtc = now;
            LastAttackCheckUtc = now;
            TodayKey = DayKey(now);
            Revision = 0;
        }

        public bool RevengeActive
        {
            get
            {
                var target = RaidSvc.ActiveRevengeTarget(Clock());
                return !string.IsNullOrEmpty(target);
            }
        }

        public TumbleResult Push(string lane)
        {
            if (RaidSvc.HasPendingToken)
            {
                ResolvePendingOnRecommended();
            }

            var chosenLane = string.IsNullOrEmpty(lane) ? TumbleOutcomeResolver.ChooseLane(Config, Rng) : lane;
            if (Pushes <= 0)
            {
                return new TumbleResult
                {
                    ok = false,
                    error = "NoPushes",
                    lane = chosenLane,
                    configVersion = Config.configVersion,
                    revision = Revision,
                    pushBalance = Pushes,
                    coins = Coins,
                    shields = Shields,
                    uniqueCards = Album.UniqueCards,
                    totalPushes = TotalPushes,
                    charge = Run.Charge,
                    chargeMax = Run.ChargeMax,
                    timeline = new TumbleTimelineEvent[0],
                };
            }

            LastLane = chosenLane;
            Pushes--;
            Run.State.totalPushes++;
            Revision++;
            var charged = Run.IsCharged;
            var ftuePush = TotalPushes <= Config.pushes.ftuePushes ? TotalPushes : 0;
            var outcome = TumbleOutcomeResolver.Resolve(Config, chosenLane, Run.State, Rng, ftuePush, charged);
            var rewards = new TumbleRewardSummary();
            var gainedCards = 0;

            if (charged)
            {
                Run.ResetCharge();
                Run.AddCharge();
                ChargedPushes++;
                if (TumbleOutcomes.IsBigMoment(outcome)) ChargedBigMoments++;
            }
            else
            {
                Run.AddCharge();
            }

            rewards.charged = charged;
            rewards.chargeAfter = Run.Charge;

            switch (outcome)
            {
                case TumbleOutcomes.CoinsSmall:
                    rewards.coins = PushCoins(Config.rewards.coinsSmall);
                    AddCoins(rewards.coins, Faucet.Tumble);
                    break;
                case TumbleOutcomes.CoinsMedium:
                    rewards.coins = PushCoins(Config.rewards.coinsMedium);
                    AddCoins(rewards.coins, Faucet.Tumble);
                    break;
                case TumbleOutcomes.CoinsLarge:
                    rewards.coins = PushCoins(Config.rewards.coinsLarge);
                    AddCoins(rewards.coins, Faucet.Tumble);
                    break;
                case TumbleOutcomes.Jackpot:
                    Jackpots++;
                    rewards.coins = PushCoins(Config.rewards.jackpot);
                    AddCoins(rewards.coins, Faucet.Tumble);
                    gainedCards = Config.rewards.jackpotRelicCards;
                    break;
                case TumbleOutcomes.Relic:
                    gainedCards = Config.rewards.relicCards;
                    break;
                case TumbleOutcomes.Shield:
                    if (Shields < Config.shields.cap)
                    {
                        Shields++;
                        rewards.shieldDelta = 1;
                        if (Shields > MaxShieldsHeld) MaxShieldsHeld = Shields;
                    }
                    else
                    {
                        rewards.shieldOverflow = true;
                        rewards.coins = Config.rewards.shieldOverflowCoins;
                        AddCoins(rewards.coins, Faucet.Tumble);
                    }

                    break;
                case TumbleOutcomes.Raid:
                    rewards.raidToken = true;
                    rewards.raidTargetId = RaidSvc.RecommendedTargetId("raid");
                    RaidSvc.GrantToken("raid");
                    break;
                case TumbleOutcomes.Wreck:
                    rewards.wreckToken = true;
                    rewards.wreckTargetId = RaidSvc.RecommendedTargetId("wreck");
                    RaidSvc.GrantToken("wreck");
                    break;
            }

            // Every push pays some coins, so the combo always has something to multiply.
            if (rewards.coins == 0)
            {
                rewards.coins = PushCoins(Config.rewards.pocketCoins);
                AddCoins(rewards.coins, Faucet.Tumble);
            }

            GrantCards(gainedCards, rewards);
            rewards.coins += rewards.setCompletionCoins + rewards.cardCoins;
            rewards.relicCards = gainedCards;

            if (TumbleOutcomes.IsMeaningful(outcome)) Run.State.pushesSinceMeaningful = 0;
            else Run.State.pushesSinceMeaningful++;

            if (ArrayContains(Config.pity.bigMoments, outcome)) Run.State.pushesSinceBigMoment = 0;
            else Run.State.pushesSinceBigMoment++;

            if (outcome == TumbleOutcomes.Raid)
            {
                Run.State.everRaid = true;
                if (FirstRaidPush == 0) FirstRaidPush = TotalPushes;
            }

            if (outcome == TumbleOutcomes.Shield)
            {
                Run.State.everShield = true;
                if (FirstShieldPush == 0) FirstShieldPush = TotalPushes;
            }

            if (outcome == TumbleOutcomes.Relic && FirstRelicPush == 0) FirstRelicPush = TotalPushes;

            if (Coins < MinCoinsBalance) MinCoinsBalance = Coins;

            var result = new TumbleResult
            {
                ok = true,
                outcomeId = "tum_" + TotalPushes + "_" + Revision,
                lane = chosenLane,
                configVersion = Config.configVersion,
                revision = Revision,
                pushBalance = Pushes,
                outcome = outcome,
                bigMoment = TumbleOutcomes.IsBigMoment(outcome),
                charged = charged,
                charge = Run.Charge,
                chargeMax = Run.ChargeMax,
                rewards = rewards,
                coins = Coins,
                shields = Shields,
                uniqueCards = Album.UniqueCards,
                totalPushes = TotalPushes,
            };
            result.timeline = TumbleTimelineBuilder.Build(Config, chosenLane, result);
            result.replayHash = TumbleRunService.ReplayHash(result);
            var pushNow = Clock();
            EnsureDay(pushNow);
            Quests.EnsurePeriod(pushNow);
            Quests.Record("pushes");
            if (result.bigMoment) { Quests.Record("bigMoments"); BigMoments++; }
            if (charged) Quests.Record("chargedPushes");
            Events.RecordPush(result, pushNow);
            League.EnsureWeek(pushNow);
            PreviousResult = LastResult;
            LastResult = result;
            History.Add(result);
            PushesToday++;
            return result;
        }

        private int comboPush;

        // Filled by caught beats, one meter for each element. A full one makes the next push its storm.
        public readonly int[] ElementEnergy = new int[ElementCombo.Signs.Length];

        public int StormElement => Array.FindIndex(ElementEnergy, e => e >= Config.combo.stormEnergy);

        // The player keeps a ready storm for a better push, such as a charged one.
        public bool StormSaved;

        public bool StormNext => StormElement >= 0 && !StormSaved;

        public ElementCombo DealCombo()
        {
            var storm = StormElement;
            return StormNext
                ? new ElementCombo(Config.combo, new[] { storm, storm, storm, storm }, true)
                : new ElementCombo(Config.combo, ElementCombo.Deal(SeedValue, TotalPushes));
        }

        // Pays the combo of the push that just ran, once.
        public int ClaimCombo(ElementCombo combo)
        {
            if (combo == null || comboPush == TotalPushes) return 0;
            comboPush = TotalPushes;
            var pushCoins = LastResult == null ? 0 : LastResult.rewards.coins;
            var coins = combo.Coins() + (pushCoins * combo.Percent() / 100);
            if (!combo.IsStorm)
            {
                for (var beat = 0; beat < ElementCombo.Beats; beat++)
                {
                    var element = combo.Element(beat);
                    ElementEnergy[element] = Math.Min(Config.combo.stormEnergy, ElementEnergy[element] + combo.Energy(beat));
                }
            }
            else if (combo.Percent() > 0) ElementEnergy[combo.Element(0)] = 0; // a skipped storm waits for the next push

            RaidComboPercent = LastResult != null && LastResult.rewards.raidToken ? combo.Percent() : 0;
            AddCoins(coins, Faucet.Tumble);
            ComboCards = ComboShields = 0;
            int lastBeat;
            if (combo.IsHarmony || combo.LongestRun(out lastBeat) == ElementCombo.Beats)
            {
                if (LastLane == LaneIds.Relics) ComboCards = Config.combo.laneGift;
                if (LastLane == LaneIds.Guard) ComboShields = Config.combo.laneGift;
                var spare = 0;
                ApplyRewards(ref spare, ComboCards, ref ComboShields, 0, Faucet.Tumble);
                coins += spare;
            }

            Revision++;
            return coins;
        }

        // What the last combo gave besides coins: a full one pays in the kind of its lane.
        public int ComboCards;
        public int ComboShields;

        public List<RaidTargetView> RaidTargets()
        {
            var kind = RaidSvc.PendingTokenKind ?? "raid";
            return RaidSvc.Targets(kind, Clock());
        }

        // stokeBonusBp: 0 is a strike that missed, -1 a raid without a strike.
        public RaidLaunchResult ResolveRaid(string targetId, int stokeBonusBp = -1)
        {
            var now = Clock();
            EnsureDay(now);
            Events.Refresh(now);
            var extraBonusBp = (RaidsDouble ? 10000 : 0) + StrikeBonus(targetId, Math.Max(0, stokeBonusBp)) + (RaidComboPercent * 100);
            var launch = RaidSvc.ResolveRaid(targetId, now, extraBonusBp, stokeBonusBp == 0);
            if (!launch.ok) return launch;
            RaidComboPercent = 0;
            RaidsLaunched++;
            RaidsOrWrecksToday++;
            RaidsToday++;
            FirstSocialWin = true;
            Quests.Record("raidsOrWrecks");
            Pass.AddXp(15);
            League.AddCrowns(Config.league.raidCrowns, now);
            LastRaidResolution = launch;
            AddCoins(launch.stolen, Faucet.Raid);
            MaxRaidSteal = Math.Max(MaxRaidSteal, launch.vaultBefore - launch.vaultAfter);
            if (Coins < MinCoinsBalance) MinCoinsBalance = Coins;
            Revision++;
            return launch;
        }

        // The combo of a push that found a raid pays when the raid does.
        public int RaidComboPercent { get; private set; }

        public bool RaidsDouble => Events.VaultRaidDoubles(Clock(), RaidsToday);

        private int StrikeBonus(string targetId, int bonusBp)
        {
            var rival = Raids.Rivals.Find(r => r.id == targetId);
            return rival == null ? bonusBp : (int)((long)bonusBp * rival.profile.strikeBonusBp / 10000L);
        }

        public WreckResult ResolveWreck(string targetId)
        {
            var wreck = RaidSvc.ResolveWreck(targetId);
            if (!wreck.ok) return wreck;
            wreck.coins += wreck.coins * RaidComboPercent / 100;
            RaidComboPercent = 0;
            var now = Clock();
            EnsureDay(now);
            RaidsOrWrecksToday++;
            WrecksResolved++;
            FirstSocialWin = true;
            Quests.Record("raidsOrWrecks");
            Pass.AddXp(15);
            League.AddCrowns(Config.league.raidCrowns, now);
            LastWreckResolution = wreck;
            AddCoins(wreck.coins, Faucet.Raid);
            if (wreck.shieldBroken) WreckShieldBreaks++;
            if (wreck.landmarkDamaged) WreckDamages++;
            Revision++;
            return wreck;
        }

        public void ResolvePendingOnRecommended()
        {
            if (!RaidSvc.HasPendingToken) return;
            if (RaidSvc.PendingTokenKind == "raid")
            {
                ResolveRaid(RaidSvc.RecommendedTargetId("raid"));
            }
            else if (RaidSvc.PendingTokenKind == "wreck")
            {
                ResolveWreck(RaidSvc.RecommendedTargetId("wreck"));
            }
            else
            {
                RaidSvc.ClearPendingToken();
            }
        }

        // What the home screen points at: a broken landmark, else the cheapest step that can be built now, else the cheapest one.
        public int GoalIndex()
        {
            var broken = Kingdom.Landmarks.FindIndex(l => l.damaged);
            if (broken >= 0) return broken;
            var index = CheapestBuildable();
            return index >= 0 ? index : Kingdom.CheapestAffordableIndex(int.MaxValue - 1, int.MaxValue, int.MaxValue);
        }

        public int MissingShields(LandmarkProgress landmark)
        {
            return Math.Max(0, Kingdom.ShieldsFor(landmark) - Shields);
        }

        public int MissingDust(LandmarkProgress landmark)
        {
            return Math.Max(0, Kingdom.DustFor(landmark) - Album.Dust);
        }

        public int CheapestBuildable()
        {
            return Kingdom.CheapestAffordableIndex(Coins, Shields, Album.Dust);
        }

        public KingdomUpgradeResult TryUpgradeLandmark(int index)
        {
            var coins = Coins;
            var result = Kingdom.TryUpgrade(index, ref coins, Shields, Album.Dust, Config.incoming.repairCoins);
            if (result.ok)
            {
                Coins = coins;
                Shields -= result.shields;
                Album.SpendDust(result.dust);
                SinkCoins += result.cost;
                Revision++;
                if (result.repaired)
                {
                    Coins += Config.incoming.rebuildRewardCoins;
                    FaucetQuestsEvents += Config.incoming.rebuildRewardCoins;
                }
                else
                {
                    Upgrades++;
                    UpgradesToday++;
                    ApplyXp(result.cost);
                    var now = Clock();
                    EnsureDay(now);
                    Quests.Record("upgrades");
                    Pass.AddXp(5);
                    if (result.landmarkCompleted) AddGems(Config.worldRewards.landmarkGems);
                    if (result.worldCompleted) AddGems(Config.worldRewards.worldGems);
                    League.AddCrowns(Config.league.upgradeCrowns, now);
                }

                if (Coins < MinCoinsBalance) MinCoinsBalance = Coins;
            }

            return result;
        }

        public void AdvanceWorldIfComplete()
        {
            if (!Kingdom.AdvanceWorld()) return;
            OpenAlbum();
            Raids.SetCoinPercent(CoinPercent);
        }

        private void OpenAlbum()
        {
            Album.OpenFor(Kingdom.Tour > 0 ? Kingdom.Worlds.Count : Kingdom.WorldIndex);
        }

        // One rival strikes: a shield stops it and pays, otherwise a built landmark needs repair.
        // With nothing built there is nothing to hit, so no shield is spent either.
        public IncomingWreckResult SimulateIncomingWreck()
        {
            if (!Kingdom.Landmarks.Exists(l => l.step > 0 && !l.damaged)) return new IncomingWreckResult { ok = false };
            IncomingWrecks++;
            var now = Clock();
            var attackerId = Raids.Rivals.Count > 0 ? Raids.Rivals[(IncomingWrecks - 1) % Raids.Rivals.Count].id : null;
            RaidSvc.RegisterIncoming(now, attackerId);
            if (Shields > 0)
            {
                Shields--;
                IncomingBlocked++;
                Revision++;
                AddCoins(Config.incoming.blockRewardCoins, Faucet.Raid);
                return new IncomingWreckResult { ok = true, blocked = true, attackerId = attackerId, revengeGranted = attackerId != null, coins = Config.incoming.blockRewardCoins };
            }

            IncomingDamaged++;
            int index;
            var damaged = Kingdom.DamageFirstBuilt(TotalPushes, out index);
            Revision++;
            return new IncomingWreckResult
            {
                ok = damaged,
                blocked = false,
                landmarkIndex = index,
                landmarkId = index >= 0 ? Kingdom.Landmarks[index].id : null,
                attackerId = attackerId,
                revengeGranted = attackerId != null,
            };
        }

        // What happened while the player was away: rivals earned coins, and some of them attacked.
        private void ResolveAbsence(DateTime now)
        {
            if (LastRivalDayUtc > now) LastRivalDayUtc = now; // the device clock was set back
            var days = (int)(now - LastRivalDayUtc).TotalDays;
            if (days > 0)
            {
                for (var i = 0; i < Math.Min(days, Config.rivals.maxAccrualDays); i++) Raids.AccrueDaily(Rng);
                LastRivalDayUtc = LastRivalDayUtc.AddDays(days);
                Revision++;
            }

            if (LastAttackCheckUtc > now || TotalPushes < Config.incoming.startAfterPushes) LastAttackCheckUtc = now;
            var windows = (int)((now - LastAttackCheckUtc).TotalHours / Config.incoming.windowHours);
            if (windows <= 0) return;
            LastAttackCheckUtc = LastAttackCheckUtc.AddHours((double)windows * Config.incoming.windowHours);
            var attacks = 0;
            for (var i = 0; i < windows && attacks < Config.incoming.maxPerReturn; i++)
            {
                if (Rng.Range(0, 9999) >= Config.incoming.attackChanceBp) continue;
                var attack = SimulateIncomingWreck();
                if (!attack.ok) break;
                attacks++;
                incomingReports.Add(attack);
            }
        }

        public List<IncomingWreckResult> TakeIncomingReports()
        {
            var reports = new List<IncomingWreckResult>(incomingReports);
            incomingReports.Clear();
            return reports;
        }

        private void EnsureSeason(DateTime now)
        {
            if (!Pass.SeasonEnded(now)) return;
            for (var tier = 1; tier <= Pass.Tier; tier++) ClaimPassTier(tier, false); // earned rewards are paid, never lost
            Pass.StartSeason(now);
        }

        public void Tick()
        {
            var now = Clock();
            EnsureDay(now);
            ApplyRegen();
            ResolveAbsence(now);
            EnsureSeason(now);
            if (LastGiftUtc > now) LastGiftUtc = now; // the device clock was set back
            Streak.ClockSetBack(now);
            AdvanceWorldIfComplete(); // a save from before the tours may rest on the finished last world
            Quests.EnsurePeriod(now);
            Events.Refresh(now);
            League.EnsureWeek(now);
            Guild.EnsureDay(now);
            Shop.EnsureDay(now);
            Ads.EnsureDay(now);
            PayLate();
        }

        // What the game paid by itself because its day, event or week was over. The screen shows it once.
        public TumbleRewardSummary LatePay = new TumbleRewardSummary();

        private void PayLate()
        {
            foreach (var quest in Quests.Unpaid) PayLate(GoalCoins(quest.coins), quest.cards, quest.shields, quest.gems);
            foreach (var prize in Events.Unpaid) PayLate(GoalCoins(prize.coins), prize.cards, prize.shields, 0);
            if (League.Unpaid > 0) PayLate(GoalCoins(League.Unpaid), 0, 0, 0);
            Quests.Unpaid.Clear();
            Events.Unpaid.Clear();
            League.Unpaid = 0;
        }

        private void PayLate(int coins, int cards, int shields, int gems)
        {
            ApplyRewards(ref coins, cards, ref shields, 0, Faucet.QuestsEvents, gems);
            LatePay.coins += coins;
            LatePay.relicCards += cards;
            LatePay.shieldDelta += shields;
            LatePay.setCompletionGems += gems;
            Revision++;
        }

        private void EnsureDay(DateTime nowUtc)
        {
            var key = DayKey(nowUtc);
            if (key == TodayKey) return;
            TodayKey = key;
            PushesToday = 0;
            UpgradesToday = 0;
            RaidsOrWrecksToday = 0;
            RaidsToday = 0;
        }

        public void ApplyXp(int amount)
        {
            if (amount <= 0) return;
            XP += amount;
            var thresholds = Config.levels.thresholds ?? new int[0];
            while (Level - 1 < thresholds.Length && XP >= thresholds[Level - 1])
            {
                Level++;
                Pushes += Config.levels.levelUpPushes; // rewards may go over the capacity, so a full wallet loses nothing
                AddGems(Config.levels.levelUpGems);
                if (Config.levels.levelUpCoins > 0) AddCoins(Config.levels.levelUpCoins, Faucet.QuestsEvents);
                if (Coins < MinCoinsBalance) MinCoinsBalance = Coins;
            }
        }

        public void AddGems(int amount)
        {
            if (amount <= 0) return;
            Gems += amount;
            GemsEarned += amount;
        }

        private void GrantCards(int count, TumbleRewardSummary summary)
        {
            for (var i = 0; i < count; i++)
            {
                var grant = Album.GrantCard(Config, Rng, Kingdom.DustGoal);
                RelicsGranted++;
                summary.cardCoins += grant.coins;
                if (!grant.setCompleted) continue;
                SetCompletionRewards++;
                summary.setCompletionCoins += Config.album.setCompletionCoins;
                summary.setCompletionGems += Config.album.setCompletionGems;
            }

            AddCoins(summary.setCompletionCoins + summary.cardCoins, Faucet.QuestsEvents);
            AddGems(summary.setCompletionGems);
        }

        // A shield that does not fit pays coins, and the claim then says so.
        private void ApplyRewards(ref int coins, int cards, ref int shields, int pushes, Faucet faucet, int gems = 0)
        {
            var spare = Math.Max(0, Shields + shields - Config.shields.cap);
            shields -= spare;
            coins += spare * Config.rewards.shieldOverflowCoins;
            if (coins > 0) AddCoins(coins, faucet);
            if (cards > 0) GrantCards(cards, new TumbleRewardSummary());
            AddGems(gems);

            if (shields > 0)
            {
                Shields += shields;
                if (Shields > MaxShieldsHeld) MaxShieldsHeld = Shields;
            }

            if (pushes > 0) Pushes += pushes;
            if (Coins < MinCoinsBalance) MinCoinsBalance = Coins;
        }

        public QuestClaim ClaimDailyQuest(int slot)
        {
            var claim = Quests.ClaimDaily(slot, Clock());
            if (!claim.ok) return claim;
            claim.coins = GoalCoins(claim.coins);
            ApplyRewards(ref claim.coins, claim.cards, ref claim.shields, claim.pushes, Faucet.QuestsEvents, claim.gems);
            QuestsClaimed++;
            Pass.AddXp(10);
            Revision++;
            return claim;
        }

        public QuestClaim ClaimWeeklyQuest()
        {
            var claim = Quests.ClaimWeekly(Clock());
            if (!claim.ok) return claim;
            claim.coins = GoalCoins(claim.coins);
            ApplyRewards(ref claim.coins, claim.cards, ref claim.shields, claim.pushes, Faucet.QuestsEvents, claim.gems);
            QuestsClaimed++;
            Pass.AddXp(25);
            Revision++;
            return claim;
        }

        public StreakClaim ClaimStreak()
        {
            var claim = Streak.TryClaim(Clock());
            if (!claim.ok) return claim;
            claim.coins = GoalCoins(claim.coins);
            ApplyRewards(ref claim.coins, claim.card, ref claim.shield, claim.push, Faucet.GiftsAds, claim.gems);
            StreakClaims++;
            Revision++;
            return claim;
        }

        public EventClaim ClaimEventMilestone(int eventIndex, int milestoneIndex)
        {
            var now = Clock();
            var claim = Events.Claim(eventIndex, milestoneIndex, now);
            if (!claim.ok) return claim;
            claim.coins = GoalCoins(claim.coins);
            ApplyRewards(ref claim.coins, claim.cards, ref claim.shields, 0, Faucet.QuestsEvents);
            EventMilestonesClaimed++;
            League.AddCrowns(Config.league.milestoneCrowns, now);
            Pass.AddXp(10);
            Revision++;
            return claim;
        }

        public PassClaim ClaimPassTier(int tier, bool premium)
        {
            var claim = Pass.Claim(tier, premium);
            if (!claim.ok) return claim;
            claim.coins = GoalCoins(claim.coins);
            var none = 0;
            ApplyRewards(ref claim.coins, claim.cards, ref none, 0, Faucet.QuestsEvents, claim.gems);
            PassTiersClaimed++;
            Revision++;
            return claim;
        }

        public LeagueClaim ClaimLeagueReward()
        {
            var claim = League.Claim(Clock());
            if (!claim.ok) return claim;
            claim.coins = GoalCoins(claim.coins);
            AddCoins(claim.coins, Faucet.QuestsEvents);
            Revision++;
            return claim;
        }

        public AdClaim WatchAd(string placementId)
        {
            var now = Clock();
            var claim = Ads.Watch(placementId, now, Pushes >= Config.pushes.capacity);
            if (!claim.ok) return claim;
            if (claim.rewardType == "push") Pushes = Math.Min(Config.pushes.capacity, Pushes + claim.amount);
            else if (claim.rewardType == "coins") AddCoins(claim.amount, Faucet.GiftsAds);
            else if (claim.rewardType == "questDouble") Quests.EnableQuestDouble();
            if (Coins < MinCoinsBalance) MinCoinsBalance = Coins;
            Revision++;
            return claim;
        }

        public ShopPurchase PurchaseSku(string id)
        {
            var now = Clock();
            EnsureDay(now);
            Shop.EnsureDay(now);
            var purchase = Shop.Purchase(id, FirstSocialWin, Gems, now, Pushes >= Config.pushes.capacity, Config.shields.cap - Shields);
            if (!purchase.ok) return purchase;
            if (purchase.gemsCost > 0) Gems -= purchase.gemsCost;
            ApplyRewards(ref purchase.coins, purchase.cards, ref purchase.shields, purchase.pushes, Faucet.GiftsAds);
            if (purchase.unlocksPass) Pass.UnlockPremium();
            ShopPurchases++;
            Revision++;
            return purchase;
        }

        public GuildAction RequestGuildCard()
        {
            if (!Config.guild.enabled) return new GuildAction { ok = false, error = "GuildDisabled" };
            var action = Guild.RequestCard(Clock());
            if (!action.ok) return action;
            GrantCards(action.cards, new TumbleRewardSummary());
            Revision++;
            return action;
        }

        public GuildAction GiftGuildCoins()
        {
            if (!Config.guild.enabled) return new GuildAction { ok = false, error = "GuildDisabled" };
            var action = Guild.GiftCoins(Clock());
            if (!action.ok) return action;
            AddCoins(action.coins, Faucet.GiftsAds);
            Revision++;
            return action;
        }

        public int LandmarksCompletedTotal
        {
            get
            {
                var count = 0;
                foreach (var world in Kingdom.Worlds) count += world.CompletedLandmarks + (Kingdom.Tour * world.Landmarks.Count);
                return count;
            }
        }

        public int AchievementProgress(AchievementDef def)
        {
            if (def == null) return 0;
            switch (def.metric)
            {
                case "pushes": return TotalPushes;
                case "upgrades": return Upgrades;
                case "bigMoments": return BigMoments;
                case "raidsOrWrecks": return RaidsLaunched + WrecksResolved;
                case "chargedPushes": return ChargedPushes;
                case "cards": return Album.UniqueCards;
                case "setsCompleted": return Album.CompletedSets;
                case "worldsCompleted": return Kingdom.CompletedWorlds;
                case "landmarksCompleted": return LandmarksCompletedTotal;
                case "level": return Level;
                case "streakClaims": return StreakClaims;
                case "questsClaimed": return QuestsClaimed;
                case "eventsClaimed": return EventMilestonesClaimed;
                case "passTiersClaimed": return PassTiersClaimed;
                case "shopPurchases": return ShopPurchases;
                case "buildStars": return BuildStarsTotal;
                default: return 0;
            }
        }

        public List<AchievementView> AchievementViews()
        {
            var views = new List<AchievementView>();
            if (Config.achievements == null) return views;
            foreach (var def in Config.achievements)
            {
                if (def == null) continue;
                var progress = Math.Min(def.target, AchievementProgress(def));
                views.Add(new AchievementView
                {
                    id = def.id,
                    name = def.name,
                    description = def.description,
                    metric = def.metric,
                    target = def.target,
                    progress = progress,
                    coins = def.coins,
                    cards = def.cards,
                    shields = def.shields,
                    pushes = def.pushes,
                    claimed = Achievements.IsClaimed(def.id),
                });
            }

            return views;
        }

        public int ReadyAchievementCount()
        {
            return Achievements.ReadyCount(Config, AchievementProgress);
        }

        public AchievementClaim ClaimAchievement(string id)
        {
            AchievementDef def = null;
            if (Config.achievements != null)
            {
                foreach (var entry in Config.achievements)
                {
                    if (entry != null && entry.id == id) { def = entry; break; }
                }
            }

            if (def == null) return new AchievementClaim { ok = false, error = "UnknownAchievement", id = id };
            if (Achievements.IsClaimed(id)) return new AchievementClaim { ok = false, error = "AlreadyClaimed", id = id, name = def.name };
            if (AchievementProgress(def) < def.target) return new AchievementClaim { ok = false, error = "NotReady", id = id, name = def.name };
            Achievements.MarkClaimed(id);
            var claim = new AchievementClaim { ok = true, id = id, name = def.name, coins = def.coins, cards = def.cards, shields = def.shields, pushes = def.pushes };
            ApplyRewards(ref claim.coins, claim.cards, ref claim.shields, claim.pushes, Faucet.QuestsEvents);
            Pass.AddXp(20);
            Revision++;
            return claim;
        }

        public void ApplyRegen()
        {
            var now = Clock();
            var pushes = Pushes;
            var last = LastRefillUtc;
            ProfileService.ApplyRegen(Config.pushes.capacity, Config.pushes.regenMinutes, ref pushes, ref last, now);
            Pushes = pushes;
            LastRefillUtc = last;
        }

        public int SecondsToNextPush()
        {
            return ProfileService.SecondsToNextPush(Pushes, Config.pushes.capacity, Config.pushes.regenMinutes, LastRefillUtc, Clock());
        }

        public bool TryDailyGift()
        {
            var now = Clock();
            var pushes = Pushes;
            var last = LastGiftUtc;
            if (!ProfileService.TryDailyGift(Config.dailies.giftPushes, Config.dailies.minHoursForGift, ref pushes, Config.pushes.capacity, ref last, now)) return false;
            Pushes = pushes;
            LastGiftUtc = last;
            DailyGiftCount++;
            Revision++;
            return true;
        }

        // Developer tool: one day of rival income and full pushes without waiting.
        public void ApplyDailyGrants()
        {
            Raids.AccrueDaily(Rng);
            Pushes = Config.pushes.start;
            Revision++;
            DailyCycles++;
            PushesToday = 0;
            UpgradesToday = 0;
            RaidsOrWrecksToday = 0;
            TodayKey = DayKey(Clock());
        }

        public void RefillPushes()
        {
            Pushes = Config.pushes.start;
        }

        public void TopUpPushes(int target)
        {
            if (target > Pushes) Pushes = Math.Min(Config.pushes.capacity, target);
        }

        public void AddCoinsForTesting(int amount, int faucet)
        {
            AddCoins(amount, (Faucet)faucet);
        }

        public static string DayKey(DateTime utc)
        {
            return utc.ToUniversalTime().ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        }

        public int TotalFaucets => FaucetTumble + FaucetRaid + FaucetQuestsEvents + FaucetGiftsAds;

        public int Reconcile()
        {
            return TotalFaucets - SinkCoins - Coins;
        }

        public SaveData CaptureState()
        {
            PayLate(); // the boards do not save what they still owe
            var data = new SaveData();
            data.SetLong("seed", SeedValue);
            data.SetLong("rngState", Rng.State);
            data.SetInt("coins", Coins);
            data.SetInt("gems", Gems);
            data.SetInt("pushes", Pushes);
            data.SetInt("shields", Shields);
            data.SetInt("xp", XP);
            data.SetInt("level", Level);
            data.SetLong("lastRefillUtcTicks", LastRefillUtc.ToUniversalTime().Ticks);
            data.SetLong("lastGiftUtcTicks", LastGiftUtc.ToUniversalTime().Ticks);
            data.SetLong("lastRivalDayTicks", LastRivalDayUtc.ToUniversalTime().Ticks);
            data.SetLong("lastAttackCheckTicks", LastAttackCheckUtc.ToUniversalTime().Ticks);
            data.SetInt("gemsEarned", GemsEarned);
            data.SetInt("revision", Revision);
            data.SetInt("totalPushes", TotalPushes);
            data.SetInt("pushesSinceMeaningful", Run.State.pushesSinceMeaningful);
            data.SetInt("pushesSinceBigMoment", Run.State.pushesSinceBigMoment);
            data.SetBool("everRaid", Run.State.everRaid);
            data.SetBool("everShield", Run.State.everShield);
            data.SetInt("firstRaidPush", FirstRaidPush);
            data.SetInt("firstShieldPush", FirstShieldPush);
            data.SetInt("firstRelicPush", FirstRelicPush);
            data.SetString("lastLane", LastLane);
            data.SetInt("charge", Run.Charge);
            for (var i = 0; i < ElementEnergy.Length; i++) data.SetInt("energy_" + ElementCombo.Signs[i], ElementEnergy[i]);
            data.SetInt("kingdomWorld", Kingdom.WorldIndex);
            data.SetInt("kingdomTour", Kingdom.Tour);
            data.SetBool("stormSaved", StormSaved);
            data.SetInt("raidComboPercent", RaidComboPercent);
            data.SetString("kingdomWorlds", EncodeKingdom());
            data.SetString("rivals", EncodeRivals());
            data.SetString("albumMask", Album.ExportCardMask());
            data.SetInt("albumDust", Album.Dust);
            data.SetInt("albumDuplicates", Album.Duplicates);
            data.SetInt("albumCrafted", Album.Crafted);
            data.SetInt("albumCompletedMask", Album.CompletedSetMask);
            data.SetString("tokenKind", RaidSvc.PendingTokenKind);
            data.SetString("tokenId", RaidSvc.PendingTokenId);
            data.SetInt("tokenSequence", RaidSvc.TokenSequence);
            data.SetString("revengeTarget", RaidSvc.RevengeTargetId);
            data.SetLong("revengeExpiresTicks", RaidSvc.RevengeExpiresUtc == default(DateTime) ? 0L : RaidSvc.RevengeExpiresUtc.ToUniversalTime().Ticks);
            data.SetInt("incomingCount", RaidSvc.IncomingQueueCount);
            data.SetString("incomingAttacker", RaidSvc.LastIncomingAttackerId);
            data.SetInt("faucetTumble", FaucetTumble);
            data.SetInt("faucetRaid", FaucetRaid);
            data.SetInt("faucetQuestsEvents", FaucetQuestsEvents);
            data.SetInt("faucetGiftsAds", FaucetGiftsAds);
            data.SetInt("sinkCoins", SinkCoins);
            data.SetInt("minCoins", MinCoinsBalance);
            data.SetInt("maxShields", MaxShieldsHeld);
            data.SetInt("maxRaidSteal", MaxRaidSteal);
            data.SetInt("relicsGranted", RelicsGranted);
            data.SetInt("jackpots", Jackpots);
            data.SetInt("raidsLaunched", RaidsLaunched);
            data.SetInt("wreckShieldBreaks", WreckShieldBreaks);
            data.SetInt("wreckDamages", WreckDamages);
            data.SetInt("incomingWrecks", IncomingWrecks);
            data.SetInt("incomingBlocked", IncomingBlocked);
            data.SetInt("incomingDamaged", IncomingDamaged);
            data.SetInt("upgrades", Upgrades);
            data.SetInt("chargedPushes", ChargedPushes);
            data.SetInt("chargedBigMoments", ChargedBigMoments);
            data.SetInt("setCompletionRewards", SetCompletionRewards);
            data.SetInt("pushesToday", PushesToday);
            data.SetInt("upgradesToday", UpgradesToday);
            data.SetInt("raidsOrWrecksToday", RaidsOrWrecksToday);
            data.SetInt("dailyCycles", DailyCycles);
            data.SetInt("dailyGiftCount", DailyGiftCount);
            data.SetString("todayKey", TodayKey);
            data.SetBool("ftueFinished", FtueFinished);
            data.SetString("buildStars", BuildStars);
            data.SetString("buildHints", buildHints);
            data.SetString("buildHintsDay", buildHintsDay);
            data.SetInt("gems", Gems);
            data.SetString("metaQuests", Quests.Encode());
            data.SetString("metaStreak", Streak.Encode());
            data.SetString("metaEvents", Events.Encode());
            data.SetString("metaPass", Pass.Encode());
            data.SetString("metaLeague", League.Encode());
            data.SetString("metaGuild", Guild.Encode());
            data.SetString("metaShop", Shop.Encode());
            data.SetString("metaAds", Ads.Encode());
            data.SetBool("firstSocialWin", FirstSocialWin);
            data.SetInt("raidsToday", RaidsToday);
            data.SetInt("bigMoments", BigMoments);
            data.SetInt("wrecksResolved", WrecksResolved);
            data.SetInt("streakClaims", StreakClaims);
            data.SetInt("questsClaimed", QuestsClaimed);
            data.SetInt("eventMilestonesClaimed", EventMilestonesClaimed);
            data.SetInt("passTiersClaimed", PassTiersClaimed);
            data.SetInt("shopPurchases", ShopPurchases);
            data.SetString("achievements", Achievements.Encode());
            data.SetBool("setReducedMotion", AccessibilitySettings.ReducedMotion);
            data.SetBool("setHighContrast", AccessibilitySettings.HighContrast);
            data.SetBool("setHaptics", AccessibilitySettings.HapticsEnabled);
            data.SetBool("setAudio", AccessibilitySettings.AudioEnabled);
            data.SetBool("setAutoFast", AccessibilitySettings.AutoFast);
            data.SetFloat("setMasterVolume", AccessibilitySettings.MasterVolume);
            data.SetFloat("setMusicVolume", AccessibilitySettings.MusicVolume);
            data.SetFloat("setSfxVolume", AccessibilitySettings.SfxVolume);
            data.SetFloat("setUiVolume", AccessibilitySettings.UiVolume);
            data.SetInt("setTextSize", AccessibilitySettings.TextSizeStep);
            data.SetBool("setConsent", AccessibilitySettings.AnalyticsConsent);
            data.SetInt("setSpendCap", AccessibilitySettings.DailySpendCapGems);
            return data;
        }

        public static PrototypeSession FromSave(TumbleConfig config, SaveData data, Func<DateTime> clock = null)
        {
            var seed = (uint)Math.Max(0L, data.GetLong("seed", 0L));
            var session = new PrototypeSession(config, seed, clock);
            session.RestoreState(data);
            return session;
        }

        public void RestoreState(SaveData data)
        {
            if (data == null) return;
            SeedValue = (uint)Math.Max(0L, data.GetLong("seed", 0L));
            var rngState = data.GetLong("rngState", -1L);
            Rng.State = rngState >= 0 && rngState <= uint.MaxValue ? (uint)rngState : SeedValue; // saves from before rngState existed
            Coins = data.GetInt("coins");
            Gems = data.GetInt("gems");
            Pushes = Math.Max(0, data.GetInt("pushes"));
            Shields = Math.Min(Config.shields.cap, Math.Max(0, data.GetInt("shields")));
            XP = data.GetInt("xp");
            Level = Math.Max(1, data.GetInt("level", 1));
            LastRefillUtc = TicksToUtc(data.GetLong("lastRefillUtcTicks", Clock().ToUniversalTime().Ticks));
            LastGiftUtc = TicksToUtc(data.GetLong("lastGiftUtcTicks", Clock().ToUniversalTime().Ticks));
            LastRivalDayUtc = TicksToUtc(data.GetLong("lastRivalDayTicks", Clock().ToUniversalTime().Ticks));
            LastAttackCheckUtc = TicksToUtc(data.GetLong("lastAttackCheckTicks", Clock().ToUniversalTime().Ticks));
            GemsEarned = data.GetInt("gemsEarned", data.GetInt("gems"));
            Revision = data.GetInt("revision");
            Run.State.totalPushes = data.GetInt("totalPushes");
            Run.State.pushesSinceMeaningful = data.GetInt("pushesSinceMeaningful");
            Run.State.pushesSinceBigMoment = data.GetInt("pushesSinceBigMoment");
            Run.State.everRaid = data.GetBool("everRaid");
            Run.State.everShield = data.GetBool("everShield");
            FirstRaidPush = data.GetInt("firstRaidPush");
            FirstShieldPush = data.GetInt("firstShieldPush");
            FirstRelicPush = data.GetInt("firstRelicPush");
            LastLane = data.GetString("lastLane", LaneIds.Fortune);
            Run.SetCharge(data.GetInt("charge"));
            for (var i = 0; i < ElementEnergy.Length; i++) ElementEnergy[i] = Math.Max(0, Math.Min(Config.combo.stormEnergy, data.GetInt("energy_" + ElementCombo.Signs[i])));
            Kingdom.SetTour(data.GetInt("kingdomTour"));
            DecodeKingdom(data.GetString("kingdomWorlds", string.Empty), data.GetInt("kingdomWorld", 0));
            DecodeRivals(data.GetString("rivals", string.Empty));
            Album.RestoreState(data.GetString("albumMask", string.Empty), data.GetInt("albumDust"), data.GetInt("albumDuplicates"), data.GetInt("albumCrafted"), data.GetInt("albumCompletedMask"));
            OpenAlbum();
            Raids.SetCoinPercent(CoinPercent);
            StormSaved = data.GetBool("stormSaved");
            RaidComboPercent = Math.Max(0, data.GetInt("raidComboPercent"));
            RaidSvc.SetPendingToken(data.GetString("tokenKind"), data.GetString("tokenId"));
            RaidSvc.SetTokenSequence(data.GetInt("tokenSequence"));
            var revengeTarget = data.GetString("revengeTarget");
            var revengeTicks = data.GetLong("revengeExpiresTicks", 0L);
            RaidSvc.SetRevenge(string.IsNullOrEmpty(revengeTarget) ? null : revengeTarget, revengeTicks > 0 ? TicksToUtc(revengeTicks) : default(DateTime));
            SetIncoming(data.GetInt("incomingCount"), data.GetString("incomingAttacker"));
            FaucetTumble = data.GetInt("faucetTumble");
            FaucetRaid = data.GetInt("faucetRaid");
            FaucetQuestsEvents = data.GetInt("faucetQuestsEvents");
            FaucetGiftsAds = data.GetInt("faucetGiftsAds");
            SinkCoins = data.GetInt("sinkCoins");
            MinCoinsBalance = data.GetInt("minCoins");
            MaxShieldsHeld = data.GetInt("maxShields");
            MaxRaidSteal = data.GetInt("maxRaidSteal");
            RelicsGranted = data.GetInt("relicsGranted");
            Jackpots = data.GetInt("jackpots");
            RaidsLaunched = data.GetInt("raidsLaunched");
            WreckShieldBreaks = data.GetInt("wreckShieldBreaks");
            WreckDamages = data.GetInt("wreckDamages");
            IncomingWrecks = data.GetInt("incomingWrecks");
            IncomingBlocked = data.GetInt("incomingBlocked");
            IncomingDamaged = data.GetInt("incomingDamaged");
            Upgrades = data.GetInt("upgrades");
            ChargedPushes = data.GetInt("chargedPushes");
            ChargedBigMoments = data.GetInt("chargedBigMoments");
            SetCompletionRewards = data.GetInt("setCompletionRewards");
            PushesToday = data.GetInt("pushesToday");
            UpgradesToday = data.GetInt("upgradesToday");
            RaidsOrWrecksToday = data.GetInt("raidsOrWrecksToday");
            DailyCycles = data.GetInt("dailyCycles");
            DailyGiftCount = data.GetInt("dailyGiftCount");
            TodayKey = data.GetString("todayKey", DayKey(Clock()));
            FtueFinished = data.GetBool("ftueFinished");
            BuildStars = data.GetString("buildStars", string.Empty) ?? string.Empty;
            buildHints = data.GetString("buildHints", string.Empty) ?? string.Empty;
            buildHintsDay = data.GetString("buildHintsDay", string.Empty) ?? string.Empty;
            Gems = data.GetInt("gems");
            FirstSocialWin = data.GetBool("firstSocialWin");
            RaidsToday = data.GetInt("raidsToday");
            BigMoments = data.GetInt("bigMoments");
            WrecksResolved = data.GetInt("wrecksResolved");
            StreakClaims = data.GetInt("streakClaims");
            QuestsClaimed = data.GetInt("questsClaimed");
            EventMilestonesClaimed = data.GetInt("eventMilestonesClaimed");
            PassTiersClaimed = data.GetInt("passTiersClaimed");
            ShopPurchases = data.GetInt("shopPurchases");
            Achievements.Restore(data.GetString("achievements"));
            Quests.Restore(data.GetString("metaQuests"));
            Streak.Restore(data.GetString("metaStreak"));
            Events.Restore(data.GetString("metaEvents"));
            Pass.Restore(data.GetString("metaPass"));
            League.Restore(data.GetString("metaLeague"));
            Guild.Restore(data.GetString("metaGuild"));
            Shop.Restore(data.GetString("metaShop"));
            Ads.Restore(data.GetString("metaAds"));
            AccessibilitySettings.ReducedMotion = data.GetBool("setReducedMotion");
            AccessibilitySettings.HighContrast = data.GetBool("setHighContrast");
            AccessibilitySettings.HapticsEnabled = data.GetBool("setHaptics", true);
            AccessibilitySettings.AudioEnabled = data.GetBool("setAudio", true);
            AccessibilitySettings.AutoFast = data.GetBool("setAutoFast");
            AccessibilitySettings.MasterVolume = data.GetFloat("setMasterVolume", 1f);
            AccessibilitySettings.MusicVolume = data.GetFloat("setMusicVolume", 1f);
            AccessibilitySettings.SfxVolume = data.GetFloat("setSfxVolume", 1f);
            AccessibilitySettings.UiVolume = data.GetFloat("setUiVolume", 1f);
            AccessibilitySettings.TextSizeStep = data.GetInt("setTextSize", 1);
            AccessibilitySettings.AnalyticsConsent = data.GetBool("setConsent");
            AccessibilitySettings.DailySpendCapGems = data.GetInt("setSpendCap", 500);
        }

        private void SetIncoming(int count, string attacker)
        {
            RaidSvc.SetIncomingState(count, attacker);
        }

        private static DateTime TicksToUtc(long ticks)
        {
            if (ticks <= 0 || ticks > DateTime.MaxValue.Ticks) return DateTime.UtcNow;
            return new DateTime(ticks, DateTimeKind.Utc);
        }

        private string EncodeKingdom()
        {
            var worlds = new List<string>();
            for (var w = 0; w < Kingdom.Worlds.Count; w++)
            {
                var world = Kingdom.Worlds[w];
                var steps = new List<string>();
                var damaged = new List<string>();
                foreach (var landmark in world.Landmarks)
                {
                    steps.Add(landmark.step.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    damaged.Add(landmark.damaged ? "1" : "0");
                }

                worlds.Add(w + ":" + string.Join(",", steps.ToArray()) + ":" + string.Join(",", damaged.ToArray()));
            }

            return string.Join("|", worlds.ToArray());
        }

        private void DecodeKingdom(string encoded, int worldIndex)
        {
            if (string.IsNullOrEmpty(encoded))
            {
                Kingdom.SetWorldIndex(worldIndex);
                return;
            }

            var worlds = encoded.Split('|');
            for (var w = 0; w < worlds.Length && w < Kingdom.Worlds.Count; w++)
            {
                var parts = worlds[w].Split(':');
                if (parts.Length < 3) continue;
                var steps = parts[1].Split(',');
                var damaged = parts[2].Split(',');
                var landmarks = Kingdom.Worlds[w].Landmarks;
                for (var i = 0; i < landmarks.Count && i < steps.Length; i++)
                {
                    int step;
                    if (int.TryParse(steps[i], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out step))
                    {
                        landmarks[i].step = Math.Max(0, Math.Min(landmarks[i].steps.Length, step));
                    }

                    if (i < damaged.Length) landmarks[i].damaged = damaged[i] == "1";
                }
            }

            Kingdom.SetWorldIndex(worldIndex);
        }

        private string EncodeRivals()
        {
            var parts = new List<string>();
            foreach (var rival in Raids.Rivals)
            {
                parts.Add(rival.vault.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                          rival.shield.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                          rival.damagedLandmarks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            return string.Join("|", parts.ToArray());
        }

        private void DecodeRivals(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return;
            var parts = encoded.Split('|');
            for (var i = 0; i < parts.Length && i < Raids.Rivals.Count; i++)
            {
                var fields = parts[i].Split(',');
                int vault, shield, damaged;
                if (fields.Length >= 3 &&
                    int.TryParse(fields[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out vault) &&
                    int.TryParse(fields[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out shield) &&
                    int.TryParse(fields[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out damaged))
                {
                    Raids.Rivals[i].vault = Math.Max(0, Math.Min(Raids.Rivals[i].profile.vaultCapCoins, vault));
                    Raids.Rivals[i].shield = Math.Max(0, Math.Min(1, shield));
                    Raids.Rivals[i].damagedLandmarks = Math.Max(0, damaged);
                }
            }
        }

        private enum Faucet
        {
            Tumble,
            Raid,
            QuestsEvents,
            GiftsAds,
        }

        private void AddCoins(int amount, Faucet faucet)
        {
            if (amount <= 0) return;
            Coins += amount;
            switch (faucet)
            {
                case Faucet.Tumble: FaucetTumble += amount; break;
                case Faucet.Raid: FaucetRaid += amount; break;
                case Faucet.QuestsEvents: FaucetQuestsEvents += amount; break;
                case Faucet.GiftsAds: FaucetGiftsAds += amount; break;
            }
        }

        private int PushCoins(CoinRange range)
        {
            return Rng.Range(range.min, range.max) * CoinPercent / 100;
        }

        // Prices grow with the worlds, so the coins do too.
        public int CoinPercent => GrowthPercent(Config.tour.worldBonusPercent);

        // Quests, streaks, events, the pass and the league grow faster than pushes: there are only a few of them a day.
        public int GoalCoins(int coins) => coins * GrowthPercent(Config.tour.goalBonusPercent) / 100;

        private int GrowthPercent(int perWorld)
        {
            return 100 + ((Kingdom.Tour > 0 ? Kingdom.Worlds.Count - 1 : Kingdom.WorldIndex) * perWorld) + (Kingdom.Tour * Config.tour.coinBonusPercent);
        }

        private static bool ArrayContains(string[] values, string value)
        {
            if (values == null) return false;
            for (var i = 0; i < values.Length; i++)
            {
                if (values[i] == value) return true;
            }

            return false;
        }
    }
}

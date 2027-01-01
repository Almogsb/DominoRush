using System;

namespace DominoRush.Core.Config
{
    [Serializable]
    public sealed class TumbleConfig
    {
        public int schemaVersion;
        public string configVersion;
        public string description;
        public DesignConfig design;
        public PushesConfig pushes;
        public ShieldsConfig shields;
        public ChargeConfig charge;
        public LaneConfig[] lanes;
        public LanePolicyConfig lanePolicyBp;
        public RewardsConfig rewards;
        public PityConfig pity;
        public FtueConfig ftue;
        public SessionsConfig sessions;
        public RivalsConfig rivals;
        public RaidChoiceConfig raid;
        public IncomingConfig incoming;
        public ComboConfig combo;
        public MaterialsConfig materials;
        public TourConfig tour;
        public AlbumConfig album;
        public DailiesConfig dailies;
        public WorldConfig[] worlds;
        public WorldRewardsConfig worldRewards;
        public BuildRewardsConfig build;
        public QuestConfig quests;
        public StreakConfig streaks;
        public EventDef[] events;
        public PassConfig pass;
        public ShopConfig shop;
        public AdsConfig ads;
        public LevelsConfig levels;
        public LeagueConfig league;
        public GuildConfig guild;
        public AchievementDef[] achievements;
        public AcceptanceConfig acceptance;
    }

    [Serializable]
    public sealed class DesignConfig
    {
        public int worlds;
        public int landmarksPerWorld;
        public int upgradeStepsPerLandmark;
    }

    [Serializable]
    public sealed class PushesConfig
    {
        public int start;
        public int capacity;
        public int regenMinutes;
        public int ftuePushes;
        public int ropesGift; // paid once, when the scripted first pushes are over
    }

    [Serializable]
    public sealed class ShieldsConfig
    {
        public int cap;
    }

    [Serializable]
    public sealed class ChargeConfig
    {
        public int max;
    }

    [Serializable]
    public sealed class LaneWeights
    {
        public int coinsSmall;
        public int coinsMedium;
        public int coinsLarge;
        public int relic;
        public int shield;
        public int raid;
        public int wreck;
        public int jackpot;

        public int Get(string outcome)
        {
            switch (outcome)
            {
                case "coinsSmall": return coinsSmall;
                case "coinsMedium": return coinsMedium;
                case "coinsLarge": return coinsLarge;
                case "relic": return relic;
                case "shield": return shield;
                case "raid": return raid;
                case "wreck": return wreck;
                case "jackpot": return jackpot;
                default: return 0;
            }
        }

        public void Set(string outcome, int value)
        {
            switch (outcome)
            {
                case "coinsSmall": coinsSmall = value; break;
                case "coinsMedium": coinsMedium = value; break;
                case "coinsLarge": coinsLarge = value; break;
                case "relic": relic = value; break;
                case "shield": shield = value; break;
                case "raid": raid = value; break;
                case "wreck": wreck = value; break;
                case "jackpot": jackpot = value; break;
            }
        }
    }

    [Serializable]
    public sealed class LaneConfig
    {
        public string id;
        public string name;
        public string focus;
        public LaneWeights weights;
        public LaneWeights chargedWeights;
    }

    [Serializable]
    public sealed class LanePolicyConfig
    {
        public int fortune;
        public int relics;
        public int guard;

        public int Get(string laneId)
        {
            switch (laneId)
            {
                case "fortune": return fortune;
                case "relics": return relics;
                case "guard": return guard;
                default: return 0;
            }
        }
    }

    [Serializable]
    public sealed class CoinRange
    {
        public int min;
        public int max;
    }

    [Serializable]
    public sealed class RewardsConfig
    {
        public CoinRange coinsSmall;
        public CoinRange coinsMedium;
        public CoinRange coinsLarge;
        public CoinRange jackpot;
        public int shieldOverflowCoins;
        public CoinRange pocketCoins; // what a push pays besides a card, a shield, a raid or a wreck
        public int relicCards;
        public int jackpotRelicCards;
        public int wreckShieldCoins;
        public int wreckDamageCoins;
    }

    [Serializable]
    public sealed class PityConfig
    {
        public int meaningfulWithinPushes;
        public int bigMomentWithinPushes;
        public int firstRaidWithinPushes;
        public int firstShieldWithinPushes;
        public string[] bigMoments;
    }

    [Serializable]
    public sealed class FtueStep
    {
        public int push;
        public string outcome;
    }

    [Serializable]
    public sealed class FtueOverlayStep
    {
        public string key;
        public string title;
        public string bubble;
        public string highlight;
    }

    [Serializable]
    public sealed class FtueConfig
    {
        public FtueStep[] script;
        public FtueOverlayStep[] stages;
    }

    [Serializable]
    public sealed class SessionsConfig
    {
        public int perDay;
        public int pushesPerSession;
    }

    [Serializable]
    public sealed class RivalsConfig
    {
        public string label;
        public int rivalCount;
        public int stealShareBp;
        public int stealCapCoins;
        public int minVaultForRaid;
        public int shieldedStealBp;
        public int maxAccrualDays;
        public RivalProfile[] profiles;
    }

    [Serializable]
    public sealed class RivalProfile
    {
        public string id;
        public string name;
        public int startingVaultCoins;
        public int vaultIncomePerDayCoins;
        public int vaultCapCoins;
        public int shieldChanceBp;
        public int strikeWindowBp;
        public int strikeBonusBp; // how much of the strike bonus this rival pays: the narrow window earns more
        public int strikeMissBp; // what is left of the haul when the strike misses
    }

    [Serializable]
    public sealed class RaidChoiceConfig
    {
        public int targetChoiceCount;
        public int revengeBonusBp;
        public int revengeHours;
    }

    [Serializable]
    public sealed class ComboConfig
    {
        public int goodWindowMs;
        public int perfectWindowMs;
        public int goodCoins;
        public int perfectCoins;
        public int pairCoins;
        public int tripleCoins;
        public int fourCoins;
        public int harmonyCoins;
        // Added to the coins of the push, in percent.
        public int goodPercent;
        public int perfectPercent;
        public int pairPercent;
        public int triplePercent;
        public int fourPercent;
        public int harmonyPercent;
        public int stormEnergy;
        public int laneGift; // cards (Relics) or shields (Guard) for a harmony or four in a row
    }

    // What a landmark costs besides coins: one step takes shields, one takes relic dust. One number for each world.
    [Serializable]
    public sealed class MaterialsConfig
    {
        public int shieldStep;
        public int[] shields;
        public int dustStep;
        public int[] dust;
    }

    // After the last world the journey starts again with taller prices and a lasting bonus.
    [Serializable]
    public sealed class TourConfig
    {
        public int growthPercent;
        public int coinBonusPercent;
        public int worldBonusPercent; // pushes and raids pay more in every later world
        public int goalBonusPercent; // the same for quests, streaks, events, the pass and the league
    }

    [Serializable]
    public sealed class IncomingConfig
    {
        public int windowHours;
        public int attackChanceBp;
        public int maxPerReturn;
        public int startAfterPushes;
        public int repairCoins;
        public int rebuildRewardCoins;
        public int blockRewardCoins;
    }

    [Serializable]
    public sealed class AlbumConfig
    {
        public int sets;
        public int cardsPerSet;
        public int liveSets;
        public int duplicateDust;
        public int craftCostDust;
        public int setCompletionCoins;
        public int setCompletionGems;
        public int completeCardCoins;
    }

    [Serializable]
    public sealed class WorldRewardsConfig
    {
        public int landmarkGems;
        public int worldGems;
    }

    [Serializable]
    public sealed class BuildRewardsConfig
    {
        public int coinsPerStar;
        public int gemsPerStar;
        public int autoMaxStars;
    }

    [Serializable]
    public sealed class DailiesConfig
    {
        public int giftPushes;
        public int minHoursForGift;
    }

    [Serializable]
    public sealed class LandmarkConfig
    {
        public string id;
        public string name;
        public int[] steps;
    }

    [Serializable]
    public sealed class WorldConfig
    {
        public string id;
        public string name;
        public LandmarkConfig[] landmarks;
    }

    [Serializable]
    public sealed class QuestDef
    {
        public string id;
        public string metric;
        public int target;
        public int coins;
        public int card;
        public int shield;
        public int push;
        public int gem;
    }

    [Serializable]
    public sealed class QuestConfig
    {
        public int dailySlots;
        public QuestDef[] dailyPool;
        public QuestDef[] weekly;
    }

    [Serializable]
    public sealed class StreakDay
    {
        public int day;
        public int coins;
        public int push;
        public int card;
        public int shield;
        public int gem;
    }

    [Serializable]
    public sealed class StreakConfig
    {
        public int missFallbackDays;
        public int minHoursBetween;
        public StreakDay[] days;
    }

    [Serializable]
    public sealed class EventDef
    {
        public string id;
        public string name;
        public string kind;
        public int durationHours;
        public int cooldownHours;
        public bool enabled;
        public string epochUtc;
        public int[] weekendDays;
        public int doubleStealFirstRaids;
        public int pointsPerPush;
        public int pointsPerBigMoment;
        public int pointsPerRaidOrWreck;
        public int pointsPerChargedPush;
        public int[] milestones;
        public int[] milestoneCoins;
        public int[] milestoneCards;
        public int[] milestoneShields;
    }

    [Serializable]
    public sealed class PassConfig
    {
        public int tiers;
        public int xpPerTier;
        public int seasonDays;
        public string epochUtc;
        public int freeTierCoins;
        public int freeTierCoinsStep;
        public int freeEveryTiers;
        public int freeMilestoneGems;
        public int premiumTierCoins;
        public int premiumTierCoinsStep;
        public int premiumEveryTiers;
        public int premiumMilestoneCards;
        public string premiumPriceLabel;
    }

    [Serializable]
    public sealed class ShopSku
    {
        public string id;
        public string name;
        public int coins;
        public int cards;
        public int shields;
        public int pushes;
        public int gems;
        public string priceLabel;
        public int priceCents;
        public string cosmetic;
        public bool unlocksPass;
        public bool oneTime;
        public bool requiresFirstSocialWin;
    }

    [Serializable]
    public sealed class ShopConfig
    {
        public int dailySpendCapGems;
        public ShopSku[] skus;
    }

    [Serializable]
    public sealed class AdPlacement
    {
        public string id;
        public string name;
        public string rewardType;
        public int amount;
        public int dailyCap;
    }

    [Serializable]
    public sealed class AdsConfig
    {
        public string label;
        public bool interstitials;
        public AdPlacement[] placements;
    }

    [Serializable]
    public sealed class LevelsConfig
    {
        public int[] thresholds;
        public int levelUpPushes;
        public int levelUpCoins;
        public int levelUpGems;
    }

    [Serializable]
    public sealed class LeagueConfig
    {
        public int size;
        public int upgradeCrowns;
        public int raidCrowns;
        public int milestoneCrowns;
        public int[] tierMaxRanks;
        public int[] tierCoins;
    }

    [Serializable]
    public sealed class GuildConfig
    {
        public bool enabled;
        public int size;
        public int requestCoins;
        public int cardsPerRequest;
        public int chestXpPerAction;
        public int chestXpPerLevel;
        public string[] quickChat;
    }

    [Serializable]
    public sealed class AchievementDef
    {
        public string id;
        public string name;
        public string description;
        public string metric;
        public int target;
        public int coins;
        public int cards;
        public int shields;
        public int pushes;
    }

    [Serializable]
    public sealed class CoinFlowBands
    {
        public int[] tumble;
        public int[] raid;
        public int[] questsEvents;
        public int[] giftsAds;
    }

    [Serializable]
    public sealed class AcceptanceConfig
    {
        public CoinFlowBands coinFlowBandsBp;
        public int worldCompletionMedianDaysMax;
        public int worldCompletionMedianDaysMin;
        public int worldCompletionMedianDaysMinTenths;
        public int worldCompletionMedianDaysMaxTenths;
        public int maxPushesWithoutVisibleProgress;
        public int maxPushesBetweenBigMoments;
        public int maxPushesBetweenMeaningfulOutcomes;
        public int p90MedianBalanceMaxTenths;
        public int chargeEveryPushes;
        public int chargedBigMomentRateMinBp;
        public int minFtueFirstUpgradeWithinPushes;
        public int minFtueFirstUpgradeShareBp;
        public int laneFocusLeadBp;
    }
}

using System;

namespace DominoRush.Features.Tumble
{
    public sealed class TumbleTimelineEvent
    {
        public float t;
        public string kind;
        public string outcome;
        public int amount;
        public int stones;
        public string material;
        public string targetId;
        public bool sparring;
        public float duration;

        public override string ToString()
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "t={0:0.00} {1} {2}", t, kind, outcome ?? string.Empty).Trim();
        }
    }

    public sealed class TumbleRewardSummary
    {
        public int coins;
        public int relicCards;
        public int shieldDelta;
        public bool shieldOverflow;
        public bool raid;
        public bool raidToken;
        public string raidTargetId;
        public int raidStolen;
        public int raidVaultBefore;
        public int raidVaultAfter;
        public bool raidCapped;
        public bool wreck;
        public bool wreckToken;
        public string wreckTargetId;
        public bool wreckShieldBroken;
        public bool wreckLandmarkDamaged;
        public bool charged;
        public bool chargedBonus;
        public int chargeAfter;
        public int setCompletionCoins;
        public int setCompletionGems;
        public int cardCoins;
    }

    public sealed class TumbleResult
    {
        public bool ok;
        public string error;
        public string outcomeId;
        public string lane;
        public string configVersion;
        public int revision;
        public int pushBalance;
        public string outcome;
        public bool bigMoment;
        public bool charged;
        public int charge;
        public int chargeMax;
        public TumbleRewardSummary rewards;
        public TumbleTimelineEvent[] timeline;
        public int coins;
        public int shields;
        public int uniqueCards;
        public int totalPushes;
        public string replayHash;
        public int chargeAfter => charge;
    }
}

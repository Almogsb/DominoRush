using System;

namespace DominoRush.Features.Tumble
{
    public static class TumbleOutcomes
    {
        public const string CoinsSmall = "coinsSmall";
        public const string CoinsMedium = "coinsMedium";
        public const string CoinsLarge = "coinsLarge";
        public const string Relic = "relic";
        public const string Shield = "shield";
        public const string Raid = "raid";
        public const string Wreck = "wreck";
        public const string Jackpot = "jackpot";

        public static readonly string[] All =
        {
            CoinsSmall, CoinsMedium, CoinsLarge, Relic, Shield, Raid, Wreck, Jackpot,
        };

        public static readonly string[] Meaningful =
        {
            CoinsLarge, Relic, Shield, Raid, Wreck, Jackpot,
        };

        public static bool IsMeaningful(string outcome)
        {
            return Array.IndexOf(Meaningful, outcome) >= 0;
        }

        public static bool IsBigMoment(string outcome)
        {
            return outcome == CoinsLarge || outcome == Raid || outcome == Wreck || outcome == Jackpot;
        }

        public static bool IsCoinOutcome(string outcome)
        {
            return outcome == CoinsSmall || outcome == CoinsMedium || outcome == CoinsLarge || outcome == Jackpot;
        }
    }

    public static class LaneIds
    {
        public const string Fortune = "fortune";
        public const string Relics = "relics";
        public const string Guard = "guard";

        public static readonly string[] All = { Fortune, Relics, Guard };
    }
}

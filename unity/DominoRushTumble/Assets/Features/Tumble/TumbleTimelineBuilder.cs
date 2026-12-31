using System.Collections.Generic;
using DominoRush.Core.Config;

namespace DominoRush.Features.Tumble
{
    public static class TumbleTimelineBuilder
    {
        public const float ChainStart = 0.12f;
        public const float OutcomeBannerAt = 1.55f;
        public const float SettledAt = 2.25f;

        public static TumbleTimelineEvent[] Build(TumbleConfig config, string lane, TumbleResult result, SeededRng rng)
        {
            var events = new List<TumbleTimelineEvent>();
            var outcome = result.outcome;
            var material = lane == LaneIds.Relics ? "candy" : (lane == LaneIds.Guard ? "stone" : "wood");
            if (result.charged) material = "gold";
            var baseStones = BaseStones(outcome);
            var stones = baseStones + rng.Range(0, 8);
            var chainDuration = ChainDuration(outcome);

            events.Add(new TumbleTimelineEvent { t = 0f, kind = "lineup" });
            if (result.charged)
            {
                events.Add(new TumbleTimelineEvent { t = 0.04f, kind = "charge", amount = config.charge.max, outcome = outcome });
            }

            events.Add(new TumbleTimelineEvent { t = ChainStart, kind = "chain", stones = stones, material = material, duration = chainDuration });
            if (result.charged)
            {
                events.Add(new TumbleTimelineEvent { t = ChainStart, kind = "charged_chain", stones = stones, material = "gold", duration = chainDuration, outcome = outcome });
            }

            events.Add(new TumbleTimelineEvent { t = OutcomeBannerAt, kind = "outcome_banner", outcome = outcome });

            if (TumbleOutcomes.IsBigMoment(outcome))
            {
                events.Add(new TumbleTimelineEvent { t = 1.58f, kind = "big_moment", outcome = outcome });
            }

            switch (outcome)
            {
                case TumbleOutcomes.CoinsSmall:
                case TumbleOutcomes.CoinsMedium:
                case TumbleOutcomes.CoinsLarge:
                    events.Add(new TumbleTimelineEvent { t = 1.70f, kind = "coins_fly", amount = result.rewards.coins, outcome = outcome });
                    break;
                case TumbleOutcomes.Jackpot:
                    events.Add(new TumbleTimelineEvent { t = 1.70f, kind = "coins_fly", amount = result.rewards.coins, outcome = outcome });
                    events.Add(new TumbleTimelineEvent { t = 1.88f, kind = "card_flip", amount = result.rewards.relicCards, outcome = outcome });
                    break;
                case TumbleOutcomes.Relic:
                    events.Add(new TumbleTimelineEvent { t = 1.70f, kind = "card_flip", amount = result.rewards.relicCards, outcome = outcome });
                    break;
                case TumbleOutcomes.Shield:
                    events.Add(new TumbleTimelineEvent
                    {
                        t = 1.70f,
                        kind = result.rewards.shieldOverflow ? "coins_fly" : "shield_glow",
                        amount = result.rewards.shieldOverflow ? result.rewards.coins : 1,
                        outcome = outcome,
                    });
                    break;
                case TumbleOutcomes.Raid:
                    events.Add(new TumbleTimelineEvent
                    {
                        t = 1.70f,
                        kind = "raid_prompt",
                        amount = result.rewards.raidStolen,
                        targetId = result.rewards.raidTargetId,
                        sparring = true,
                        outcome = outcome,
                    });
                    break;
                case TumbleOutcomes.Wreck:
                    events.Add(new TumbleTimelineEvent
                    {
                        t = 1.70f,
                        kind = "wreck_prompt",
                        targetId = result.rewards.wreckTargetId,
                        sparring = true,
                        outcome = outcome,
                    });
                    break;
            }

            if (result.rewards != null && result.rewards.setCompletionCoins > 0)
            {
                events.Add(new TumbleTimelineEvent { t = 2.02f, kind = "set_complete", amount = result.rewards.setCompletionCoins, outcome = outcome });
            }

            events.Add(new TumbleTimelineEvent { t = SettledAt, kind = "settled", outcome = outcome });
            events.Sort((a, b) => a.t.CompareTo(b.t));
            return events.ToArray();
        }

        public static float ChainDuration(string outcome)
        {
            switch (outcome)
            {
                case TumbleOutcomes.Jackpot: return 1.4f;
                case TumbleOutcomes.CoinsLarge: return 1.3f;
                case TumbleOutcomes.Raid:
                case TumbleOutcomes.Wreck: return 1.2f;
                case TumbleOutcomes.Relic: return 1.1f;
                case TumbleOutcomes.Shield: return 1.0f;
                case TumbleOutcomes.CoinsMedium: return 0.95f;
                default: return 0.9f;
            }
        }

        private static int BaseStones(string outcome)
        {
            switch (outcome)
            {
                case TumbleOutcomes.Jackpot: return 48;
                case TumbleOutcomes.CoinsLarge: return 34;
                case TumbleOutcomes.Raid: return 30;
                case TumbleOutcomes.Wreck: return 26;
                case TumbleOutcomes.Relic: return 24;
                case TumbleOutcomes.Shield: return 20;
                case TumbleOutcomes.CoinsMedium: return 18;
                default: return 12;
            }
        }
    }
}

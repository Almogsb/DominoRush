using System.Collections.Generic;
using DominoRush.Core.Config;

namespace DominoRush.Features.Tumble
{
    public static class TumbleTimelineBuilder
    {
        public const int CourseStones = 48; // every push topples the whole line: a run that stops half-way reads as a failure
        public const float ChainStart = 0.12f;
        public const float ChainSeconds = 2f; // the same for every outcome: the combo is a rhythm the player can learn, and the speed gives nothing away
        public const float OutcomeBannerAt = 2.15f;
        public const float SettledAt = 2.85f;

        public static TumbleTimelineEvent[] Build(TumbleConfig config, string lane, TumbleResult result)
        {
            var events = new List<TumbleTimelineEvent>();
            var outcome = result.outcome;
            var material = lane == LaneIds.Relics ? "candy" : (lane == LaneIds.Guard ? "stone" : "wood");
            if (result.charged) material = "gold";
            var stones = CourseStones;
            var chainDuration = ChainSeconds;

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
                events.Add(new TumbleTimelineEvent { t = 2.18f, kind = "big_moment", outcome = outcome });
            }

            switch (outcome)
            {
                case TumbleOutcomes.CoinsSmall:
                case TumbleOutcomes.CoinsMedium:
                case TumbleOutcomes.CoinsLarge:
                    events.Add(new TumbleTimelineEvent { t = 2.30f, kind = "coins_fly", amount = result.rewards.coins, outcome = outcome });
                    break;
                case TumbleOutcomes.Jackpot:
                    events.Add(new TumbleTimelineEvent { t = 2.30f, kind = "coins_fly", amount = result.rewards.coins, outcome = outcome });
                    events.Add(new TumbleTimelineEvent { t = 2.48f, kind = "card_flip", amount = result.rewards.relicCards, outcome = outcome });
                    break;
                case TumbleOutcomes.Relic:
                    events.Add(new TumbleTimelineEvent { t = 2.30f, kind = "card_flip", amount = result.rewards.relicCards, outcome = outcome });
                    break;
                case TumbleOutcomes.Shield:
                    events.Add(new TumbleTimelineEvent
                    {
                        t = 2.30f,
                        kind = result.rewards.shieldOverflow ? "coins_fly" : "shield_glow",
                        amount = result.rewards.shieldOverflow ? result.rewards.coins : 1,
                        outcome = outcome,
                    });
                    break;
                case TumbleOutcomes.Raid:
                    events.Add(new TumbleTimelineEvent
                    {
                        t = 2.30f,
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
                        t = 2.30f,
                        kind = "wreck_prompt",
                        targetId = result.rewards.wreckTargetId,
                        sparring = true,
                        outcome = outcome,
                    });
                    break;
            }

            if (result.rewards != null && result.rewards.setCompletionCoins > 0)
            {
                events.Add(new TumbleTimelineEvent { t = 2.62f, kind = "set_complete", amount = result.rewards.setCompletionCoins, outcome = outcome });
            }

            events.Add(new TumbleTimelineEvent { t = SettledAt, kind = "settled", outcome = outcome });
            events.Sort((a, b) => a.t.CompareTo(b.t));
            return events.ToArray();
        }
    }
}

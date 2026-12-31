using System;
using DominoRush.Core.Config;

namespace DominoRush.Features.Tumble
{
    public sealed class TumbleResolverState
    {
        public int totalPushes;
        public int pushesSinceMeaningful;
        public int pushesSinceBigMoment;
        public bool everRaid;
        public bool everShield;
    }

    public static class TumbleOutcomeResolver
    {
        public static string ChooseLane(TumbleConfig config, SeededRng rng)
        {
            var policy = config.lanePolicyBp;
            var weights = new System.Collections.Generic.Dictionary<string, int>
            {
                { LaneIds.Fortune, policy.fortune },
                { LaneIds.Relics, policy.relics },
                { LaneIds.Guard, policy.guard },
            };
            return PickWeighted(weights, rng);
        }

        public static LaneWeights GetLaneWeights(TumbleConfig config, string laneId)
        {
            foreach (var lane in config.lanes)
            {
                if (lane.id == laneId) return lane.weights;
            }

            return config.lanes[0].weights;
        }

        public static LaneWeights GetChargedLaneWeights(TumbleConfig config, string laneId)
        {
            foreach (var lane in config.lanes)
            {
                if (lane.id == laneId && lane.chargedWeights != null) return lane.chargedWeights;
            }

            return GetLaneWeights(config, laneId);
        }

        public static string Resolve(TumbleConfig config, string laneId, TumbleResolverState state, SeededRng rng, int ftuePushNumber, bool charged = false)
        {
            if (ftuePushNumber > 0 && config.ftue != null && config.ftue.script != null)
            {
                foreach (var step in config.ftue.script)
                {
                    if (step.push == ftuePushNumber) return step.outcome;
                }
            }

            var weights = charged ? GetChargedLaneWeights(config, laneId) : GetLaneWeights(config, laneId);
            if (!state.everRaid && state.totalPushes >= config.pity.firstRaidWithinPushes - 1)
            {
                return TumbleOutcomes.Raid;
            }

            if (!state.everShield && state.totalPushes >= config.pity.firstShieldWithinPushes - 1)
            {
                return TumbleOutcomes.Shield;
            }

            if (state.pushesSinceMeaningful >= config.pity.meaningfulWithinPushes - 1)
            {
                return PickWeighted(Restrict(weights, TumbleOutcomes.Meaningful), rng);
            }

            if (state.pushesSinceBigMoment >= config.pity.bigMomentWithinPushes - 1)
            {
                return PickWeighted(Restrict(weights, config.pity.bigMoments), rng);
            }

            return PickWeighted(AllWeights(weights), rng);
        }

        public static string PickFromWeights(LaneWeights weights, SeededRng rng)
        {
            return PickWeighted(AllWeights(weights), rng);
        }

        private static System.Collections.Generic.Dictionary<string, int> Restrict(LaneWeights weights, string[] allowed)
        {
            var table = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var outcome in allowed) table[outcome] = weights.Get(outcome);
            return table;
        }

        private static System.Collections.Generic.Dictionary<string, int> AllWeights(LaneWeights weights)
        {
            var table = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var outcome in TumbleOutcomes.All) table[outcome] = weights.Get(outcome);
            return table;
        }

        private static string PickWeighted(System.Collections.Generic.Dictionary<string, int> weights, SeededRng rng)
        {
            var total = 0;
            foreach (var value in weights.Values) total += value;
            if (total <= 0) return TumbleOutcomes.CoinsSmall;
            var roll = rng.NextDouble() * total;
            string last = TumbleOutcomes.CoinsSmall;
            foreach (var pair in weights)
            {
                last = pair.Key;
                roll -= pair.Value;
                if (roll < 0) return pair.Key;
            }

            return last;
        }
    }
}

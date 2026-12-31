using System;
using System.Collections.Generic;
using DominoRush.Core.Config;

namespace DominoRush.Features.Tumble
{
    public sealed class TumbleRunService
    {
        public readonly TumbleResolverState State = new TumbleResolverState();
        public int Charge { get; private set; }
        public int ChargeMax => config.charge.max;

        private readonly TumbleConfig config;

        public TumbleRunService(TumbleConfig config)
        {
            this.config = config;
        }

        public bool IsCharged => Charge >= config.charge.max;

        public void AddCharge()
        {
            if (Charge < config.charge.max) Charge++;
        }

        public void ResetCharge()
        {
            Charge = 0;
        }

        public void SetCharge(int value)
        {
            Charge = Math.Max(0, Math.Min(config.charge.max, value));
        }

        public void Reset()
        {
            State.totalPushes = 0;
            State.pushesSinceMeaningful = 0;
            State.pushesSinceBigMoment = 0;
            State.everRaid = false;
            State.everShield = false;
            Charge = 0;
        }

        public static string ReplayHash(TumbleResult result)
        {
            if (result == null) return string.Empty;
            var text = string.Join("|", new[]
            {
                result.outcomeId ?? string.Empty,
                result.configVersion ?? string.Empty,
                result.lane ?? string.Empty,
                result.outcome ?? string.Empty,
                result.charged ? "charged" : "plain",
                (result.rewards != null ? result.rewards.coins : 0).ToString(System.Globalization.CultureInfo.InvariantCulture),
                (result.rewards != null ? result.rewards.relicCards : 0).ToString(System.Globalization.CultureInfo.InvariantCulture),
                result.coins.ToString(System.Globalization.CultureInfo.InvariantCulture),
                result.shields.ToString(System.Globalization.CultureInfo.InvariantCulture),
                result.totalPushes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
            return Fnv1aHex(text);
        }

        public static string Fnv1aHex(string text)
        {
            ulong hash = 14695981039346656037UL;
            for (var i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 1099511628211UL;
            }

            return hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}

using System;
using DominoRush.Features.Tumble;

namespace DominoRush.Features.Raid
{
    // Timing bar for a raid strike, ported from the browser game's attack Stoke (src/DominoRush.Domain/Rules/StokeMath.cs):
    // a marker sweeps a 2-second bar and the tap is judged by its distance from the target.
    public static class StokeMath
    {
        public const int BarMs = 2000;
        public const int MinTapMs = 120; // faster than a human reaction: rejected as a miss
        public const int PerfectBp = 10000;
        public const int GreatBp = 5000;
        public const int GoodBp = 2000;

        // Target is derived from the raid count, not drawn from the session stream, so seeded outcomes do not shift.
        public static int TargetMs(int raidIndex)
        {
            return 500 + (int)(SeededRng.MixSeed(0x5701CEu, raidIndex) % 1300u);
        }

        // windowBp scales the zones: richer rivals are harder to hit, poorer ones easier.
        public static int BonusBp(int targetMs, int elapsedMs, int windowBp = 10000)
        {
            if (elapsedMs < MinTapMs || elapsedMs > BarMs) return 0;
            var distance = Math.Abs(elapsedMs - targetMs);
            if (distance <= HalfWindowMs(PerfectBp, windowBp)) return PerfectBp;
            if (distance <= HalfWindowMs(GreatBp, windowBp)) return GreatBp;
            if (distance <= HalfWindowMs(GoodBp, windowBp)) return GoodBp;
            return 0;
        }

        public static int HalfWindowMs(int bonusBp, int windowBp)
        {
            var half = bonusBp >= PerfectBp ? 80 : bonusBp >= GreatBp ? 250 : 500;
            return half * windowBp / 10000;
        }

        // strikeBonusBp: a rival who is hard to hit pays a larger bonus.
        public static string Times(int bonusBp, int strikeBonusBp)
        {
            return "x" + (1.0 + (bonusBp / 10000.0 * strikeBonusBp / 10000.0)).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        public static string Grade(int bonusBp, int strikeBonusBp)
        {
            if (bonusBp <= 0) return "MISS";
            return (bonusBp >= PerfectBp ? "PERFECT " : bonusBp >= GreatBp ? "GREAT " : "GOOD ") + Times(bonusBp, strikeBonusBp);
        }
    }
}

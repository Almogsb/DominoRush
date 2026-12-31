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

        public static int BonusBp(int targetMs, int elapsedMs)
        {
            if (elapsedMs < MinTapMs || elapsedMs > BarMs) return 0;
            var d2 = 2 * Math.Abs(elapsedMs - targetMs);
            if (d2 <= 160) return PerfectBp;
            if (d2 <= 500) return GreatBp;
            if (d2 <= 1000) return GoodBp;
            return 0;
        }

        public static string Grade(int bonusBp)
        {
            if (bonusBp >= PerfectBp) return "PERFECT x2";
            if (bonusBp >= GreatBp) return "GREAT x1.5";
            if (bonusBp >= GoodBp) return "GOOD x1.2";
            return "MISS";
        }
    }
}

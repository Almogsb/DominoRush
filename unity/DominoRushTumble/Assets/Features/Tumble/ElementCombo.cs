using System;
using DominoRush.Core.Config;

namespace DominoRush.Features.Tumble
{
    public enum ComboGrade
    {
        Open,
        Miss,
        Good,
        Perfect,
    }

    // The line hides four elements, dealt anew for every push and shown only as the stones fall. One beat for each:
    // tap as the wave reaches its big stone. The same element caught several times running pays more, as do all four.
    public sealed class ElementCombo
    {
        public const int Beats = 4;
        public const int StonesPerElement = TumbleTimelineBuilder.CourseStones / Beats;
        public const float StoneFall = 0.12f;
        public const float Stagger = (TumbleTimelineBuilder.ChainSeconds - StoneFall) / TumbleTimelineBuilder.CourseStones;
        public static readonly string[] Signs = { "earth", "air", "fire", "water" };

        private const float HalfBeat = StonesPerElement * Stagger * 0.5f;
        private readonly ComboGrade[] grades = new ComboGrade[Beats];
        private readonly ComboConfig config;
        private readonly int[] elements;

        public ElementCombo(ComboConfig config, int[] elements)
        {
            this.config = config;
            this.elements = elements;
        }

        // Derived from the push number, not drawn from the session stream, so seeded outcomes do not shift.
        public static int[] Deal(uint seed, int push)
        {
            var bits = SeededRng.MixSeed(seed ^ 0xE1E3E275u, push);
            var dealt = new int[Beats];
            for (var i = 0; i < Beats; i++) dealt[i] = (int)((bits >> (8 + (i * 2))) & 3u);
            return dealt;
        }

        public int Element(int beat)
        {
            return elements[beat];
        }

        // The element shows itself when the wave enters its part of the line.
        public static float RevealAt(int beat)
        {
            return beat * StonesPerElement * Stagger;
        }

        private bool Caught(int beat)
        {
            return grades[beat] >= ComboGrade.Good;
        }

        public static float BeatAt(int beat)
        {
            return (((beat + 1) * StonesPerElement) - 1) * Stagger;
        }

        public ComboGrade Grade(int beat)
        {
            return grades[beat];
        }

        // Each beat takes one tap, so hammering the button breaks the combo. Returns the beat judged, or -1.
        public int Tap(float chainTime)
        {
            for (var beat = 0; beat < Beats; beat++)
            {
                var off = Math.Abs(chainTime - BeatAt(beat));
                if (off > HalfBeat) continue;
                if (grades[beat] != ComboGrade.Open) return -1;
                grades[beat] = off * 1000f <= config.perfectWindowMs ? ComboGrade.Perfect : off * 1000f <= config.goodWindowMs ? ComboGrade.Good : ComboGrade.Miss;
                return beat;
            }

            return -1;
        }

        // Beats that went by without a tap are missed.
        public void Expire(float chainTime)
        {
            for (var beat = 0; beat < Beats; beat++)
            {
                if (grades[beat] == ComboGrade.Open && chainTime > BeatAt(beat) + (config.goodWindowMs / 1000f)) grades[beat] = ComboGrade.Miss;
            }
        }

        // All four elements caught in one push.
        public bool IsHarmony
        {
            get
            {
                var seen = 0;
                for (var beat = 0; beat < Beats; beat++) if (Caught(beat)) seen |= 1 << elements[beat];
                return seen == 15;
            }
        }

        // The longest row of caught beats with the same element, and where it ends.
        public int LongestRun(out int lastBeat)
        {
            var best = 0;
            lastBeat = 0;
            for (var beat = 0; beat < Beats; beat++)
            {
                var run = RunEndingAt(beat);
                if (run <= best) continue;
                best = run;
                lastBeat = beat;
            }

            return best;
        }

        private int RunEndingAt(int beat)
        {
            var run = 0;
            while (beat - run >= 0 && Caught(beat - run) && elements[beat - run] == elements[beat]) run++;
            return run;
        }

        public int Coins()
        {
            var coins = 0;
            foreach (var grade in grades) coins += grade == ComboGrade.Perfect ? config.perfectCoins : grade == ComboGrade.Good ? config.goodCoins : 0;
            for (var beat = 0; beat < Beats; beat++)
            {
                var run = RunEndingAt(beat);
                if (beat + 1 < Beats && RunEndingAt(beat + 1) == run + 1) continue; // still growing
                coins += run == 4 ? config.fourCoins : run == 3 ? config.tripleCoins : run == 2 ? config.pairCoins : 0;
            }

            return IsHarmony ? coins + config.harmonyCoins : coins;
        }
    }
}

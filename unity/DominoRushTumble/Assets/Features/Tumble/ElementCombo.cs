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

        // A storm: one element filled by earlier taps takes the whole line, and the player knows it before pushing.
        public readonly bool IsStorm;

        public ElementCombo(ComboConfig config, int[] elements, bool storm = false)
        {
            IsStorm = storm;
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

        // What a beat adds to its element on the way to the next storm.
        public int Energy(int beat)
        {
            return grades[beat] == ComboGrade.Perfect ? 2 : grades[beat] == ComboGrade.Good ? 1 : 0;
        }

        // Three caught so far, and the last stone can still complete four of a kind or all four elements.
        public bool OneMore
        {
            get
            {
                if (IsStorm || !Caught(0) || !Caught(1) || !Caught(2)) return false;
                var seen = (1 << elements[0]) | (1 << elements[1]) | (1 << elements[2]) | (1 << elements[3]);
                return seen == 15 || seen == 1 << elements[0];
            }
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
            return Sum(config.goodCoins, config.perfectCoins, config.pairCoins, config.tripleCoins, config.fourCoins, config.harmonyCoins);
        }

        // How much more the push itself pays.
        public int Percent()
        {
            return Sum(config.goodPercent, config.perfectPercent, config.pairPercent, config.triplePercent, config.fourPercent, config.harmonyPercent);
        }

        private int Sum(int good, int perfect, int pair, int triple, int four, int harmony)
        {
            var sum = 0;
            foreach (var grade in grades) sum += grade == ComboGrade.Perfect ? perfect : grade == ComboGrade.Good ? good : 0;
            for (var beat = 0; beat < Beats; beat++)
            {
                var run = RunEndingAt(beat);
                if (beat + 1 < Beats && RunEndingAt(beat + 1) == run + 1) continue; // still growing
                sum += run == 4 ? four : run == 3 ? triple : run == 2 ? pair : 0;
            }

            return IsHarmony ? sum + harmony : sum;
        }
    }
}

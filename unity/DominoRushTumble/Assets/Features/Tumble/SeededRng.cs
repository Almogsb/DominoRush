using System;

namespace DominoRush.Features.Tumble
{
    public sealed class SeededRng
    {
        private uint state;

        // Position in the stream; saved so a relaunch does not replay the same draws.
        public uint State { get { return state; } set { state = value; } }

        public SeededRng(uint seed)
        {
            state = seed;
        }

        public static uint NewSeed()
        {
            return unchecked((uint)Guid.NewGuid().GetHashCode());
        }

        public uint NextUInt()
        {
            unchecked
            {
                state += 0x6D2B79F5u;
                uint t = state;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return t ^ (t >> 14);
            }
        }

        public double NextDouble()
        {
            return NextUInt() / 4294967296.0;
        }

        public int Range(int minInclusive, int maxInclusive)
        {
            if (maxInclusive <= minInclusive) return minInclusive;
            var span = (uint)(maxInclusive - minInclusive + 1);
            return minInclusive + (int)(NextUInt() % span);
        }

        public static uint MixSeed(uint seed, int index)
        {
            unchecked
            {
                uint x = seed ^ (uint)((index + 1) * 0x9E3779B1);
                x = (x ^ (x >> 16)) * 0x85EBCA6Bu;
                x = (x ^ (x >> 13)) * 0xC2B2AE35u;
                return x ^ (x >> 16);
            }
        }
    }
}

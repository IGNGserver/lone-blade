using System;

namespace Westward.Content
{
    public enum StreamId : uint { Layout = 1, Waves = 2, Cards = 3, Director = 4, Mechanisms = 5 }

    // One instance per room and purpose. Mix each word with the Murmur3 finalizer
    // before advancing xorshift32 so retries never perturb other streams.
    public struct SeedStream
    {
        uint state;

        public SeedStream(uint seed)
        {
            state = seed == 0 ? 0x9E3779B9u : seed;
        }

        static uint Mix(uint x)
        {
            unchecked
            {
                x = (x ^ (x >> 16)) * 0x85EBCA6Bu;
                x = (x ^ (x >> 13)) * 0xC2B2AE35u;
                return x ^ (x >> 16);
            }
        }

        public static SeedStream For(uint seed, int mode, int cycle, int room, StreamId stream)
        {
            uint x = Mix(seed) ^ (uint)mode;
            x = Mix(x) ^ (uint)cycle;
            x = Mix(x) ^ (uint)room;
            return new SeedStream(Mix(Mix(x) ^ (uint)stream));
        }

        public uint Next()
        {
            uint x = state == 0 ? 0x9E3779B9u : state;
            x ^= x << 13;
            x ^= x >> 17;
            return state = x ^ (x << 5);
        }

        public int Index(int count)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            // The generator visits 1..uint.MaxValue. Reject the incomplete final bucket.
            uint limit = uint.MaxValue - uint.MaxValue % (uint)count;
            uint n;
            do n = Next(); while (n > limit);
            return (int)((n - 1) % (uint)count);
        }
    }
}

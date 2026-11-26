using System;

namespace Flint.Core
{
    /// <summary>PCG32 (XSH RR) pseudo random generator. A value type: copying it forks the sequence.</summary>
    public struct FlintRandom
    {
        private ulong state;
        private readonly ulong increment;

        /// <summary>Seeds the generator. Different streams are independent sequences.</summary>
        public FlintRandom(ulong seed, ulong stream = 54)
        {
            state = 0;
            increment = (stream << 1) | 1;
            NextUInt();
            state += seed;
            NextUInt();
        }

        /// <summary>Next raw 32-bit value.</summary>
        public uint NextUInt()
        {
            var old = state;
            state = unchecked(old * 6364136223846793005UL + increment);
            var shifted = (uint)(((old >> 18) ^ old) >> 27);
            var rotation = (int)(old >> 59);
            return (shifted >> rotation) | (shifted << (-rotation & 31));
        }

        /// <summary>Unbiased integer in [min, max).</summary>
        public int NextInt(int min, int max)
        {
            if (max <= min) throw new ArgumentOutOfRangeException(nameof(max), "max must be greater than min.");
            var range = unchecked((uint)(max - min));
            // Rejects the low values that would favour part of the range.
            var threshold = unchecked(0u - range) % range;
            uint value;
            do value = NextUInt();
            while (value < threshold);
            return unchecked(min + (int)(value % range));
        }

        /// <summary>Float in [0, 1).</summary>
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        /// <summary>Float in [min, max).</summary>
        public float NextFloat(float min, float max)
        {
            var value = min + (max - min) * NextFloat();
            return value < max ? value : min;
        }
    }
}

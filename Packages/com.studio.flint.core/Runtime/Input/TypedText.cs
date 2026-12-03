using System;

namespace Flint.Core
{
    /// <summary>
    /// The characters typed in one frame or step, at most <see cref="Capacity"/> of them; '\b' deletes and '\r' or
    /// '\n' enters. Plain data without allocations, so recorded input replays typing too.
    /// </summary>
    public struct TypedText
    {
        /// <summary>How many characters fit.</summary>
        public const int Capacity = 8;

        // Four characters each.
        private ulong low;
        private ulong high;

        /// <summary>How many characters there are.</summary>
        public int Count { get; private set; }

        /// <summary>A character, in the order typed.</summary>
        public char this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                return (char)((index < 4 ? low : high) >> (index % 4 * 16));
            }
        }

        /// <summary>Adds a character; false when it is full and the character is lost.</summary>
        public bool Add(char character)
        {
            if (Count >= Capacity) return false;
            var bits = (ulong)character << (Count % 4 * 16);
            if (Count < 4) low |= bits;
            else high |= bits;
            Count++;
            return true;
        }

        internal void Append(in TypedText more)
        {
            for (var i = 0; i < more.Count; i++) Add(more[i]);
        }
    }
}

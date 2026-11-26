using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>A sortable draw entry.</summary>
    public struct SortItem
    {
        /// <summary>Sort key; only the low 48 bits are used.</summary>
        public ulong Key;
        /// <summary>Caller defined payload.</summary>
        public int Index;
    }

    /// <summary>Stable least significant digit radix sort over 48-bit keys.</summary>
    public static unsafe class RadixSort
    {
        private const int Passes = 6;
        private const int Buckets = 256;

        /// <summary>
        /// Sorts <paramref name="count"/> items using <paramref name="scratch"/> of the same size.
        /// Returns the buffer that holds the result.
        /// </summary>
        public static SortItem* Sort(SortItem* items, SortItem* scratch, int count)
        {
            if (count < 2) return items;

            // One scan fills the histograms of all six digits.
            var histogram = stackalloc int[Passes * Buckets];
            UnsafeUtility.MemClear(histogram, Passes * Buckets * sizeof(int));
            for (var i = 0; i < count; i++)
            {
                var key = items[i].Key;
                for (var pass = 0; pass < Passes; pass++) histogram[pass * Buckets + (int)((key >> (pass * 8)) & 0xFF)]++;
            }

            var source = items;
            var target = scratch;
            for (var pass = 0; pass < Passes; pass++)
            {
                var counts = histogram + pass * Buckets;
                var shift = pass * 8;
                // A digit shared by every key cannot change the order.
                if (counts[(int)((source[0].Key >> shift) & 0xFF)] == count) continue;

                var offset = 0;
                for (var b = 0; b < Buckets; b++)
                {
                    var size = counts[b];
                    counts[b] = offset;
                    offset += size;
                }

                for (var i = 0; i < count; i++) target[counts[(int)((source[i].Key >> shift) & 0xFF)]++] = source[i];

                var swap = source;
                source = target;
                target = swap;
            }

            return source;
        }
    }
}

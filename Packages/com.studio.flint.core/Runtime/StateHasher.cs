using Unity.Collections;

namespace Flint.Core
{
    /// <summary>Order dependent 64-bit hash over raw memory (xxHash3 chained through the seed).</summary>
    public unsafe struct StateHasher
    {
        /// <summary>The hash of everything appended so far.</summary>
        public ulong Value { get; private set; }

        /// <summary>Appends a block of memory.</summary>
        public void Append(void* data, long length)
        {
            var hash = xxHash3.Hash64(data, length, Value);
            Value = ((ulong)hash.y << 32) | hash.x;
        }

        /// <summary>Appends an integer.</summary>
        public void Append(int value) => Append(&value, sizeof(int));
    }
}

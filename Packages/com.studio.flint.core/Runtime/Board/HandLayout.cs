using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Where the cards of a hand or a row lie.</summary>
    public static class HandLayout
    {
        /// <summary>
        /// The middle of card <paramref name="index"/> of <paramref name="count"/> in a row around
        /// <paramref name="center"/>. Neighbours are <paramref name="spacing"/> apart, closer when the first and the
        /// last would otherwise be more than <paramref name="width"/> apart.
        /// </summary>
        public static float2 Slot(int index, int count, float2 center, float spacing, float width)
        {
            if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
            var step = count > 1 ? math.min(spacing, width / (count - 1)) : 0;
            return new float2(center.x + (index - (count - 1) * 0.5f) * step, center.y);
        }
    }
}

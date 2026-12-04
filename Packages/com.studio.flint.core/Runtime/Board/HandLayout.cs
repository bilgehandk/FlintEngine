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

        /// <summary>
        /// The middle and <paramref name="rotation"/> of card <paramref name="index"/> of <paramref name="count"/> held
        /// as a fan: the cards lie on an arc of <paramref name="radius"/> whose top is <paramref name="center"/>.
        /// Neighbours are <paramref name="angleStep"/> radians apart, closer when the first and the last would
        /// otherwise be more than <paramref name="maxAngle"/> apart. The rotation is that of
        /// <see cref="Sprite2D.Rotation"/>, so that every card points away from the middle of the arc.
        /// </summary>
        public static float2 Fan(int index, int count, float2 center, float radius, float angleStep, float maxAngle, out float rotation)
        {
            if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
            var step = count > 1 ? math.min(angleStep, maxAngle / (count - 1)) : 0;
            rotation = ((count - 1) * 0.5f - index) * step;
            return center + radius * new float2(-math.sin(rotation), math.cos(rotation) - 1);
        }
    }
}

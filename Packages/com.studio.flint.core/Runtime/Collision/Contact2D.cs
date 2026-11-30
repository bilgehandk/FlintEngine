using System;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Two overlapping colliders.</summary>
    public struct Contact2D
    {
        /// <summary>The body that comes first in the collider store.</summary>
        public Entity A;
        /// <summary>The other body.</summary>
        public Entity B;
        /// <summary>Unit direction from A to B.</summary>
        public float2 Normal;
        /// <summary>Distance B has to move along the normal to separate.</summary>
        public float Depth;
    }

    /// <summary>
    /// Unmanaged, read only window onto the contacts of a <see cref="CollisionDetector"/> for systems and Burst jobs.
    /// Valid until the next detection.
    /// </summary>
    public readonly unsafe struct ContactList
    {
        [NativeDisableUnsafePtrRestriction] private readonly Contact2D* data;

        internal ContactList(Contact2D* data, int length)
        {
            this.data = data;
            Length = length;
        }

        /// <summary>Number of contacts.</summary>
        public int Length { get; }

        /// <summary>One contact.</summary>
        public Contact2D this[int index] =>
            (uint)index < (uint)Length ? data[index] : throw new ArgumentOutOfRangeException(nameof(index));
    }
}

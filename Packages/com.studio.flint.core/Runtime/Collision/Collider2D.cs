using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Shape of a <see cref="Collider2D"/>.</summary>
    public enum ColliderShape
    {
        /// <summary>Axis aligned box.</summary>
        Box = 0,
        /// <summary>Circle with the radius in <c>HalfSize.x</c>.</summary>
        Circle = 1,
    }

    /// <summary>
    /// Collision shape of an entity, centered on its <see cref="Position2D"/> plus <see cref="Offset"/>. Shapes do not
    /// rotate. A collider that is all zeros collides with nothing; use <see cref="Box"/> or <see cref="Circle"/>.
    /// </summary>
    public struct Collider2D
    {
        /// <summary>Half extents of a box, or the radius of a circle in x. Both used values must be positive.</summary>
        public float2 HalfSize;
        /// <summary>Center of the shape relative to the position.</summary>
        public float2 Offset;
        /// <summary>Bit mask of the layers this body is on.</summary>
        public uint Layers;
        /// <summary>Bit mask of the layers this body collides with.</summary>
        public uint Mask;
        /// <summary>Box or circle.</summary>
        public ColliderShape Shape;

        /// <summary>A box collider.</summary>
        public static Collider2D Box(float2 halfSize, uint layers = 1, uint mask = uint.MaxValue) =>
            new Collider2D { HalfSize = halfSize, Layers = layers, Mask = mask, Shape = ColliderShape.Box };

        /// <summary>A circle collider.</summary>
        public static Collider2D Circle(float radius, uint layers = 1, uint mask = uint.MaxValue) =>
            new Collider2D { HalfSize = radius, Layers = layers, Mask = mask, Shape = ColliderShape.Circle };

        /// <summary>Whether the layers and masks allow a contact: each body's mask must accept the other's layers.</summary>
        public bool CanCollide(in Collider2D other) => (Mask & other.Layers) != 0 && (other.Mask & Layers) != 0;

        // Whether the sizes describe a shape with an area.
        internal bool HasValidSize => Shape == ColliderShape.Circle
            ? HalfSize.x > 0 && math.isfinite(HalfSize.x)
            : math.all(HalfSize > 0) && math.all(math.isfinite(HalfSize));

        // Half extents of the bounding box.
        internal float2 Extents => Shape == ColliderShape.Circle ? new float2(HalfSize.x) : HalfSize;
    }
}

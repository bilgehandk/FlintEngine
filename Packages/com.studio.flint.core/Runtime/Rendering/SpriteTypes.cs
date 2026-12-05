using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Handle of a sprite in a <see cref="SpriteTable"/>. The default value is "no sprite".</summary>
    public readonly struct SpriteId
    {
        /// <summary>Table index plus one.</summary>
        public readonly int Value;

        internal SpriteId(int value) => Value = value;
    }

    /// <summary>Per sprite switches.</summary>
    [Flags]
    public enum SpriteFlags : ushort
    {
        /// <summary>Draw in storage order within the layer.</summary>
        None = 0,
        /// <summary>Within the layer, draw higher positions first so lower ones overlap them.</summary>
        YSort = 1,
    }

    /// <summary>Draws a sprite at the entity's <see cref="Position2D"/>.</summary>
    public struct Sprite2D
    {
        /// <summary>Which sprite.</summary>
        public SpriteId Sprite;
        /// <summary>Tint as packed RGBA bytes, red in the lowest byte.</summary>
        public uint Color;
        /// <summary>Scale factor; negative values mirror.</summary>
        public float2 Scale;
        /// <summary>Counter clockwise rotation in radians.</summary>
        public float Rotation;
        /// <summary>Sorting layer; higher layers draw on top.</summary>
        public short Layer;
        /// <summary>Switches.</summary>
        public SpriteFlags Flags;
    }

    /// <summary>
    /// Turns the entity's <see cref="Sprite2D"/> about the axes that lie in the screen. Seen from straight ahead the
    /// side turned away gets shorter, by the cosine of the angle, and past a quarter turn the mirrored back shows. The
    /// turn about the third axis is <see cref="Sprite2D.Rotation"/>.
    /// </summary>
    public struct Tilt2D
    {
        /// <summary>Radians about the horizontal axis (x), which shortens the height, and the vertical axis (y), which shortens the width.</summary>
        public float2 Angles;
    }

    /// <summary>
    /// The other side of a <see cref="Sprite2D"/> with a <see cref="Tilt2D"/>, such as the back of a card: while the
    /// entity is turned away, this sprite is drawn instead, not mirrored. It is drawn where the front would be, so give
    /// both the same size and pivot.
    /// </summary>
    public struct Back2D
    {
        /// <summary>The picture of the far side; without one the front shows mirrored.</summary>
        public SpriteId Sprite;
    }

    /// <summary>
    /// Draws the entity's <see cref="Sprite2D"/> nine sliced to a size: the corners of the picture keep their shape, the
    /// edges stretch along one direction and the middle along both. The sprite's pivot, scale and rotation apply to the
    /// whole. It stays one entry in the draw order and takes no extra draw call. Unity calls this the sliced draw mode.
    /// </summary>
    public struct Sliced2D
    {
        /// <summary>Width and height in world units at scale one; nothing is drawn unless both are positive.</summary>
        public float2 Size;
        /// <summary>
        /// Left, bottom, right and top border in world units of the picture. Opposite borders that are wider than the
        /// picture together are cut to it; where <see cref="Size"/> is too small for two borders, they shrink.
        /// </summary>
        public float4 Border;
    }

    /// <summary>A rectangle around the entity's <see cref="Position2D"/> that sprites with <see cref="Masked2D"/> show in.</summary>
    public struct Mask2D
    {
        /// <summary>Width and height in world units.</summary>
        public float2 Size;
    }

    /// <summary>
    /// Shows the entity's <see cref="Sprite2D"/> only inside a mask. What sticks out is trimmed; a turned sprite cannot
    /// be trimmed and stays whole while its center is inside. Without a live entity with <see cref="Mask2D"/> and
    /// <see cref="Position2D"/> the sprite is not drawn. Takes no extra draw call.
    /// </summary>
    public struct Masked2D
    {
        /// <summary>The entity that has the <see cref="Mask2D"/>.</summary>
        public Entity Mask;
    }

    /// <summary>Static data of a sprite inside an atlas.</summary>
    public struct SpriteInfo
    {
        /// <summary>Atlas rectangle as (uMin, vMin, uMax, vMax).</summary>
        public float4 Uv;
        /// <summary>Size in world units at scale one.</summary>
        public float2 Size;
        /// <summary>Anchor inside the sprite: (0,0) bottom left, (1,1) top right.</summary>
        public float2 Pivot;
        /// <summary>Atlas page, which selects the material the sprite is drawn with.</summary>
        public int Page;
    }

    /// <summary>A run of consecutive quads that share a chunk and an atlas page: one draw call.</summary>
    public struct SpriteBatch
    {
        /// <summary>Chunk holding the quads.</summary>
        public int Chunk;
        /// <summary>First quad inside the chunk.</summary>
        public int FirstQuad;
        /// <summary>Number of quads.</summary>
        public int QuadCount;
        /// <summary>Atlas page.</summary>
        public int Page;
    }

    /// <summary>An axis aligned rectangle.</summary>
    public struct Rect2D
    {
        /// <summary>Lower left corner.</summary>
        public float2 Min;
        /// <summary>Upper right corner.</summary>
        public float2 Max;

        /// <summary>Creates a rectangle from its corners.</summary>
        public Rect2D(float2 min, float2 max)
        {
            Min = min;
            Max = max;
        }

        /// <summary>Visible rectangle of an orthographic camera.</summary>
        public static Rect2D FromCamera(float2 center, float halfHeight, float aspect)
        {
            var half = new float2(halfHeight * aspect, halfHeight);
            return new Rect2D(center - half, center + half);
        }

        /// <summary>True when the interiors intersect; touching edges do not count.</summary>
        public bool Overlaps(in Rect2D other) => math.all(Min < other.Max & other.Min < Max);

        /// <summary>True when the point lies inside or on the left or lower edge.</summary>
        public bool Contains(float2 point) => math.all(point >= Min & point < Max);
    }

    /// <summary>
    /// What the compact output holds of one visible sprite, 24 bytes: the vertex shader makes the four corners from it
    /// and the sprite table. The scale is kept in half precision.
    /// </summary>
    public struct SpriteInstance2D
    {
        /// <summary>Where the pivot is drawn.</summary>
        public float2 Position;
        /// <summary>Scale after any tilt; negative values mirror.</summary>
        public half2 Scale;
        /// <summary>Counter clockwise rotation in radians.</summary>
        public float Rotation;
        /// <summary>Tint as packed RGBA bytes.</summary>
        public uint Color;
        /// <summary>Index into the <see cref="SpriteTable"/>.</summary>
        public uint Sprite;
    }

    /// <summary>One vertex of a sprite quad, laid out as position, color, UV (Unity's attribute order).</summary>
    public struct SpriteVertex
    {
        /// <summary>World position.</summary>
        public float3 Position;
        /// <summary>Packed RGBA bytes.</summary>
        public uint Color;
        /// <summary>Atlas coordinate.</summary>
        public float2 Uv;
    }
}

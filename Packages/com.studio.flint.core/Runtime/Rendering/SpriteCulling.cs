using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>The four transformed corners of a sprite quad.</summary>
    internal struct QuadCorners
    {
        public float2 BottomLeft, TopLeft, TopRight, BottomRight;
    }

    /// <summary>
    /// Culling and sort key generation shared by every sprite writer.
    /// Burst compiles these as part of the calling job.
    /// </summary>
    internal static unsafe class SpriteCulling
    {
        /// <summary>
        /// Writes one <see cref="SortItem"/> per visible sprite into <paramref name="items"/> and returns how many.
        /// <see cref="SortItem.Index"/> is the dense slot in <paramref name="sprites"/>.
        /// </summary>
        public static int Cull(in ComponentView<Sprite2D> sprites, in ComponentView<Position2D> positions,
            in ComponentView<PreviousPosition2D> previous, float alpha,
            SpriteInfo* table, int tableCount, in Rect2D view, SortItem* items)
        {
            var visible = 0;
            for (var i = 0; i < sprites.Count; i++)
            {
                ref var sprite = ref sprites.Data[i];
                var id = sprite.Sprite.Value - 1;
                if ((uint)id >= (uint)tableCount) continue;
                var p = positions.IndexOf(sprites.Entities[i]);
                if (p < 0) continue;

                var position = DrawPosition(sprites.Entities[i], positions.Data[p].Value, previous, alpha);
                if (TryKey(sprite, table[id], position, view, out var key)) items[visible++] = new SortItem { Key = key, Index = i };
            }

            return visible;
        }

        /// <summary>
        /// Appends the visible streamed sprites after <paramref name="visible"/> items and returns the new count.
        /// Their <see cref="SortItem.Index"/> starts at <paramref name="firstIndex"/>.
        /// </summary>
        public static int CullStream(StreamedSprite* stream, int count, int firstIndex,
            SpriteInfo* table, int tableCount, in Rect2D view, SortItem* items, int visible)
        {
            for (var i = 0; i < count; i++)
            {
                var id = stream[i].Sprite.Sprite.Value - 1;
                if ((uint)id < (uint)tableCount && TryKey(stream[i].Sprite, table[id], stream[i].Position, view, out var key))
                    items[visible++] = new SortItem { Key = key, Index = firstIndex + i };
            }

            return visible;
        }

        // Whether the sprite is inside the view, and its place in the draw order.
        private static bool TryKey(in Sprite2D sprite, in SpriteInfo info, float2 position, in Rect2D view, out ulong key)
        {
            key = 0;
            if (!view.Overlaps(Bounds(Transform(sprite, info, position)))) return false;
            var depth = (sprite.Flags & SpriteFlags.YSort) != 0 ? DepthKey(position.y) : 0u;
            var layer = (ulong)(ushort)(sprite.Layer - short.MinValue);
            key = (layer << 32) | depth;
            return true;
        }

        /// <summary>
        /// Where an entity is drawn: between its snapshot and <paramref name="current"/>, or at
        /// <paramref name="current"/> without a snapshot. A default view means no interpolation at all.
        /// </summary>
        public static float2 DrawPosition(Entity entity, float2 current, in ComponentView<PreviousPosition2D> previous, float alpha)
        {
            var p = previous.IndexOf(entity);
            return p < 0 ? current : math.lerp(previous.Data[p].Value, current, alpha);
        }

        /// <summary>Applies pivot, scale, rotation and position.</summary>
        public static QuadCorners Transform(in Sprite2D sprite, in SpriteInfo info, float2 position)
        {
            var min = -info.Pivot * info.Size * sprite.Scale;
            var max = (1 - info.Pivot) * info.Size * sprite.Scale;
            var corners = new QuadCorners
            {
                BottomLeft = min,
                TopLeft = new float2(min.x, max.y),
                TopRight = max,
                BottomRight = new float2(max.x, min.y),
            };

            if (sprite.Rotation != 0)
            {
                math.sincos(sprite.Rotation, out var sin, out var cos);
                var x = new float2(cos, sin);
                var y = new float2(-sin, cos);
                corners.BottomLeft = x * corners.BottomLeft.x + y * corners.BottomLeft.y;
                corners.TopLeft = x * corners.TopLeft.x + y * corners.TopLeft.y;
                corners.TopRight = x * corners.TopRight.x + y * corners.TopRight.y;
                corners.BottomRight = x * corners.BottomRight.x + y * corners.BottomRight.y;
            }

            corners.BottomLeft += position;
            corners.TopLeft += position;
            corners.TopRight += position;
            corners.BottomRight += position;
            return corners;
        }

        private static Rect2D Bounds(in QuadCorners c) => new Rect2D(
            math.min(math.min(c.BottomLeft, c.TopLeft), math.min(c.TopRight, c.BottomRight)),
            math.max(math.max(c.BottomLeft, c.TopLeft), math.max(c.TopRight, c.BottomRight)));

        // Maps -y to an unsigned key with the same order, so higher sprites come first.
        // Every non NaN float maps above zero, which keeps unsorted sprites underneath.
        private static uint DepthKey(float y)
        {
            var value = -y;
            if (value == 0) value = 0; // folds negative zero into zero
            var bits = math.asuint(value);
            return (bits & 0x80000000u) != 0 ? ~bits : bits | 0x80000000u;
        }
    }
}

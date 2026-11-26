using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct PrepareSpritesJob : IJob
    {
        public ComponentView<Sprite2D> Sprites;
        public ComponentView<Position2D> Positions;
        [NativeDisableUnsafePtrRestriction] public SpriteInfo* Table;
        public int TableCount;
        public Rect2D View;
        [NativeDisableUnsafePtrRestriction] public SortItem* Items;
        [NativeDisableUnsafePtrRestriction] public SortItem* Scratch;
        [NativeDisableUnsafePtrRestriction] public SpriteVertex* Vertices;
        [NativeDisableUnsafePtrRestriction] public int* QuadCount;

        private struct Corners
        {
            public float2 BottomLeft, TopLeft, TopRight, BottomRight;
        }

        public void Execute()
        {
            var visible = Cull();
            var sorted = RadixSort.Sort(Items, Scratch, visible);
            Write(sorted, visible);
            *QuadCount = visible;
        }

        private int Cull()
        {
            var visible = 0;
            for (var i = 0; i < Sprites.Count; i++)
            {
                ref var sprite = ref Sprites.Data[i];
                var id = sprite.Sprite.Value - 1;
                if ((uint)id >= (uint)TableCount) continue;
                var p = Positions.IndexOf(Sprites.Entities[i]);
                if (p < 0) continue;

                var position = Positions.Data[p].Value;
                var corners = Transform(sprite, Table[id], position);
                var bounds = new Rect2D(
                    math.min(math.min(corners.BottomLeft, corners.TopLeft), math.min(corners.TopRight, corners.BottomRight)),
                    math.max(math.max(corners.BottomLeft, corners.TopLeft), math.max(corners.TopRight, corners.BottomRight)));
                if (!View.Overlaps(bounds)) continue;

                var depth = (sprite.Flags & SpriteFlags.YSort) != 0 ? DepthKey(position.y) : 0u;
                var layer = (ulong)(ushort)(sprite.Layer - short.MinValue);
                Items[visible++] = new SortItem { Key = (layer << 32) | depth, Index = i };
            }

            return visible;
        }

        private void Write(SortItem* sorted, int count)
        {
            for (var quad = 0; quad < count; quad++)
            {
                var i = sorted[quad].Index;
                ref var sprite = ref Sprites.Data[i];
                ref var info = ref Table[sprite.Sprite.Value - 1];
                var corners = Transform(sprite, info, Positions.Data[Positions.IndexOf(Sprites.Entities[i])].Value);
                var v = Vertices + quad * 4;
                v[0] = new SpriteVertex { Position = new float3(corners.BottomLeft, 0), Color = sprite.Color, Uv = info.Uv.xy };
                v[1] = new SpriteVertex { Position = new float3(corners.TopLeft, 0), Color = sprite.Color, Uv = info.Uv.xw };
                v[2] = new SpriteVertex { Position = new float3(corners.TopRight, 0), Color = sprite.Color, Uv = info.Uv.zw };
                v[3] = new SpriteVertex { Position = new float3(corners.BottomRight, 0), Color = sprite.Color, Uv = info.Uv.zy };
            }
        }

        private static Corners Transform(in Sprite2D sprite, in SpriteInfo info, float2 position)
        {
            var min = -info.Pivot * info.Size * sprite.Scale;
            var max = (1 - info.Pivot) * info.Size * sprite.Scale;
            var corners = new Corners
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

using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Cuts the streamed sprites from an index on to a rectangle, keeping their order.</summary>
    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct ClipSpritesJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public UnsafeList<StreamedSprite>* Items;
        [NativeDisableUnsafePtrRestriction] public UnsafeList<float4>* Parts;
        public int First;
        public Rect2D Area;
        [NativeDisableUnsafePtrRestriction] public SpriteInfo* Table;
        public int TableCount;

        public void Execute()
        {
            var kept = First;
            for (var i = First; i < Items->Length; i++)
            {
                var item = Items->Ptr[i];
                if (!Cut(ref item)) continue;
                Items->Ptr[kept++] = item;
            }

            Items->Length = kept;
        }

        private bool Cut(ref StreamedSprite item)
        {
            var id = item.Sprite.Sprite.Value - 1;
            // Left to the renderer, which skips it.
            if ((uint)id >= (uint)TableCount) return true;
            var info = Table[id];
            var part = item.Part == 0 ? new float4(0, 0, 1, 1) : Parts->Ptr[item.Part - 1];
            var extent = info.Size * item.Sprite.Scale;
            if (item.Sprite.Rotation != 0)
            {
                var middle = ((part.xy + part.zw) * 0.5f - info.Pivot) * extent;
                math.sincos(item.Sprite.Rotation, out var sin, out var cos);
                var center = item.Position + new float2(cos * middle.x - sin * middle.y, sin * middle.x + cos * middle.y);
                return math.all(center >= Area.Min & center <= Area.Max);
            }

            if (math.any(extent == 0)) return false;
            // The rectangle in fractions of the picture; a mirrored sprite turns it around.
            var a = (Area.Min - item.Position) / extent + info.Pivot;
            var b = (Area.Max - item.Position) / extent + info.Pivot;
            var cut = new float4(math.max(part.xy, math.min(a, b)), math.min(part.zw, math.max(a, b)));
            if (!math.all(cut.zw > cut.xy)) return false;
            if (math.all(cut == part)) return true;
            if (item.Part == 0)
            {
                Parts->Add(cut);
                item.Part = Parts->Length;
            }
            else
            {
                Parts->Ptr[item.Part - 1] = cut;
            }

            return true;
        }
    }
}

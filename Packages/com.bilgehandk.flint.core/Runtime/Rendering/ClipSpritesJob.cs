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
                return SpriteRegions.CenterInside(part, info.Pivot, extent, item.Position, item.Sprite.Rotation, Area);
            if (!SpriteRegions.TryCut(part, info.Pivot, extent, item.Position, Area, out var cut)) return false;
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

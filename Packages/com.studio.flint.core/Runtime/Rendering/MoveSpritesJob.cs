using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Scales the streamed sprites from an index on around a point, shifts them and fades them.</summary>
    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct MoveSpritesJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public UnsafeList<StreamedSprite>* Items;
        public int First;
        public float2 Pivot;
        public float Scale;
        public float2 Offset;
        public float Alpha;

        public void Execute()
        {
            for (var i = First; i < Items->Length; i++)
            {
                ref var item = ref Items->Ptr[i];
                item.Position = Pivot + (item.Position - Pivot) * Scale + Offset;
                item.Sprite.Scale *= Scale;
                var color = item.Sprite.Color;
                var faded = (uint)((color >> 24) * Alpha + 0.5f);
                item.Sprite.Color = color & 0x00FFFFFF | faded << 24;
            }
        }
    }
}

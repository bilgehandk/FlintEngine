using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Culls, sorts and writes four vertices per visible sprite.</summary>
    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct PrepareSpritesJob : IJob
    {
        public ComponentView<Sprite2D> Sprites;
        public ComponentView<Position2D> Positions;
        /// <summary>Default when the frame is not interpolated.</summary>
        public ComponentView<PreviousPosition2D> Previous;
        public float Alpha;
        [NativeDisableUnsafePtrRestriction] public StreamedSprite* Stream;
        public int StreamCount;
        [NativeDisableUnsafePtrRestriction] public SpriteInfo* Table;
        public int TableCount;
        public Rect2D View;
        [NativeDisableUnsafePtrRestriction] public SortItem* Items;
        [NativeDisableUnsafePtrRestriction] public SortItem* Scratch;
        [NativeDisableUnsafePtrRestriction] public SpriteVertex* Vertices;
        [NativeDisableUnsafePtrRestriction] public int* QuadCount;
        [NativeDisableUnsafePtrRestriction] public SpriteBatch* Batches;
        [NativeDisableUnsafePtrRestriction] public int* BatchCount;

        public void Execute()
        {
            var visible = SpriteCulling.Cull(Sprites, Positions, Previous, Alpha, Table, TableCount, View, Items);
            visible = SpriteCulling.CullStream(Stream, StreamCount, Sprites.Count, Table, TableCount, View, Items, visible);
            var sorted = RadixSort.Sort(Items, Scratch, visible);
            Write(sorted, visible);
            *QuadCount = visible;
        }

        private void Write(SortItem* sorted, int count)
        {
            var batches = 0;
            for (var quad = 0; quad < count; quad++)
            {
                var i = sorted[quad].Index;
                Sprite2D sprite;
                float2 position;
                if (i < Sprites.Count)
                {
                    sprite = Sprites.Data[i];
                    var entity = Sprites.Entities[i];
                    position = SpriteCulling.DrawPosition(entity, Positions.Data[Positions.IndexOf(entity)].Value, Previous, Alpha);
                }
                else
                {
                    sprite = Stream[i - Sprites.Count].Sprite;
                    position = Stream[i - Sprites.Count].Position;
                }

                ref var info = ref Table[sprite.Sprite.Value - 1];
                var inChunk = quad % QuadIndices.MaxQuadsPerChunk;
                if (inChunk == 0 || info.Page != Batches[batches - 1].Page)
                    Batches[batches++] = new SpriteBatch { Chunk = quad / QuadIndices.MaxQuadsPerChunk, FirstQuad = inChunk, Page = info.Page };
                Batches[batches - 1].QuadCount++;
                var corners = SpriteCulling.Transform(sprite, info, position);
                var v = Vertices + quad * 4;
                v[0] = new SpriteVertex { Position = new float3(corners.BottomLeft, 0), Color = sprite.Color, Uv = info.Uv.xy };
                v[1] = new SpriteVertex { Position = new float3(corners.TopLeft, 0), Color = sprite.Color, Uv = info.Uv.xw };
                v[2] = new SpriteVertex { Position = new float3(corners.TopRight, 0), Color = sprite.Color, Uv = info.Uv.zw };
                v[3] = new SpriteVertex { Position = new float3(corners.BottomRight, 0), Color = sprite.Color, Uv = info.Uv.zy };
            }

            *BatchCount = batches;
        }
    }
}

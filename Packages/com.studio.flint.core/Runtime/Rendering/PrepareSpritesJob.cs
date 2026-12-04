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
        /// <summary>Default when nothing is tilted.</summary>
        public ComponentView<Tilt2D> Tilts;
        /// <summary>Default when no sprite has a far side.</summary>
        public ComponentView<Back2D> Backs;
        [NativeDisableUnsafePtrRestriction] public StreamedSprite* Stream;
        public int StreamCount;
        [NativeDisableUnsafePtrRestriction] public float4* StreamParts;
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
            SpriteInfo partial;
            for (var quad = 0; quad < count; quad++)
            {
                var i = sorted[quad].Index;
                Sprite2D sprite;
                float2 position;
                SpriteInfo* info;
                if (i < Sprites.Count)
                {
                    sprite = Sprites.Data[i];
                    var entity = Sprites.Entities[i];
                    position = SpriteCulling.DrawPosition(entity, Positions.Data[Positions.IndexOf(entity)].Value, Previous, Alpha);
                    info = Table + (sprite.Sprite.Value - 1);
                    if (Tilts.Count > 0)
                    {
                        // Culling used the untilted size, which a tilt only makes smaller.
                        var tilt = Tilts.IndexOf(entity);
                        if (tilt >= 0)
                        {
                            var turn = math.cos(Tilts.Data[tilt].Angles.yx);
                            // Turned about one axis past a quarter: the far side faces the viewer.
                            if (turn.x * turn.y < 0 && TryBack(entity, out var back))
                            {
                                sprite.Sprite = back;
                                info = Table + (back.Value - 1);
                                turn = math.abs(turn);
                            }

                            sprite.Scale *= turn;
                        }
                    }
                }
                else
                {
                    sprite = Stream[i - Sprites.Count].Sprite;
                    position = Stream[i - Sprites.Count].Position;
                    info = Table + (sprite.Sprite.Value - 1);
                    var part = Stream[i - Sprites.Count].Part;
                    if (part != 0)
                    {
                        partial = Part(*info, StreamParts[part - 1]);
                        info = &partial;
                    }
                }

                var inChunk = quad % QuadIndices.MaxQuadsPerChunk;
                if (inChunk == 0 || info->Page != Batches[batches - 1].Page)
                    Batches[batches++] = new SpriteBatch { Chunk = quad / QuadIndices.MaxQuadsPerChunk, FirstQuad = inChunk, Page = info->Page };
                Batches[batches - 1].QuadCount++;
                var corners = SpriteCulling.Transform(sprite, *info, position);
                var v = Vertices + quad * 4;
                v[0] = new SpriteVertex { Position = new float3(corners.BottomLeft, 0), Color = sprite.Color, Uv = info->Uv.xy };
                v[1] = new SpriteVertex { Position = new float3(corners.TopLeft, 0), Color = sprite.Color, Uv = info->Uv.xw };
                v[2] = new SpriteVertex { Position = new float3(corners.TopRight, 0), Color = sprite.Color, Uv = info->Uv.zw };
                v[3] = new SpriteVertex { Position = new float3(corners.BottomRight, 0), Color = sprite.Color, Uv = info->Uv.zy };
            }

            *BatchCount = batches;
        }

        private bool TryBack(Entity entity, out SpriteId sprite)
        {
            sprite = default;
            if (Backs.Count == 0) return false;
            var index = Backs.IndexOf(entity);
            if (index < 0) return false;
            sprite = Backs.Data[index].Sprite;
            return (uint)(sprite.Value - 1) < (uint)TableCount;
        }

        // The sprite that shows only (left, bottom, right, top) of the picture, around the same pivot point.
        private static SpriteInfo Part(SpriteInfo info, float4 part)
        {
            var span = part.zw - part.xy;
            return new SpriteInfo
            {
                Uv = new float4(math.lerp(info.Uv.xy, info.Uv.zw, part.xy), math.lerp(info.Uv.xy, info.Uv.zw, part.zw)),
                Size = info.Size * span, Pivot = (info.Pivot - part.xy) / span, Page = info.Page,
            };
        }
    }
}

using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// Culls, sorts and writes four vertices per visible sprite, on the calling thread.
    /// <see cref="ParallelPreparation"/> runs the same steps over blocks on several threads.
    /// </summary>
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
        /// <summary>Default when nothing is sliced.</summary>
        public ComponentView<Sliced2D> Slices;
        /// <summary>Default when there are no masks.</summary>
        public ComponentView<Mask2D> Masks;
        /// <summary>Default when nothing is masked.</summary>
        public ComponentView<Masked2D> Masked;
        [NativeDisableUnsafePtrRestriction] public StreamedSprite* Stream;
        public int StreamCount;
        [NativeDisableUnsafePtrRestriction] public float4* StreamParts;
        [NativeDisableUnsafePtrRestriction] public SpriteInfo* Table;
        public int TableCount;
        public Rect2D View;
        [NativeDisableUnsafePtrRestriction] public SortItem* Items;
        [NativeDisableUnsafePtrRestriction] public SortItem* Scratch;
        [NativeDisableUnsafePtrRestriction] public SpriteVertex* Vertices;
        /// <summary>Null for the vertex output. Only frames without <see cref="Shapes"/> and parts of pictures have records.</summary>
        [NativeDisableUnsafePtrRestriction] public SpriteInstance2D* Records;
        [NativeDisableUnsafePtrRestriction] public int* QuadCount;
        [NativeDisableUnsafePtrRestriction] public SpriteBatch* Batches;
        [NativeDisableUnsafePtrRestriction] public int* BatchCount;

        public void Execute()
        {
            var visible = SpriteCulling.Cull(Sprites, Positions, Previous, Alpha, Slices, Table, TableCount, View, Items);
            visible = SpriteCulling.CullStream(Stream, StreamCount, Sprites.Count, Table, TableCount, View, Items, visible);
            var sorted = RadixSort.Sort(Items, Scratch, visible);
            // One loop for each case: with the answer known, Burst leaves the shapes out of the plain one.
            int quads, batches;
            if (Records != null) Write(sorted, 0, visible, false, true, out quads, out batches);
            else if (Shapes) Write(sorted, 0, visible, true, false, out quads, out batches);
            else Write(sorted, 0, visible, false, false, out quads, out batches);
            *QuadCount = quads;
            *BatchCount = batches;
        }

        /// <summary>Whether a sprite can be more or less than one quad.</summary>
        public bool Shapes => Slices.Count > 0 || Masked.Count > 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Write(SortItem* sorted, int from, int to, bool shapes, bool compact, out int endQuad, out int written)
        {
            // Without shapes every item is one quad, so a range of items can be written on its own.
            var quads = from;
            var batches = 0;
            SpriteInfo partial;
            for (var item = from; item < to; item++)
            {
                var i = sorted[item].Index;
                if (i >= Sprites.Count)
                {
                    var streamed = Stream + (i - Sprites.Count);
                    if (compact)
                    {
                        Record(streamed->Sprite, streamed->Position, Table[streamed->Sprite.Sprite.Value - 1].Page, ref quads, ref batches);
                        continue;
                    }

                    var info = Table + (streamed->Sprite.Sprite.Value - 1);
                    if (streamed->Part != 0)
                    {
                        partial = Part(*info, StreamParts[streamed->Part - 1]);
                        info = &partial;
                    }

                    Quad(SpriteCulling.Transform(streamed->Sprite, *info, streamed->Position), streamed->Sprite.Color, info->Uv,
                        info->Page, ref quads, ref batches);
                    continue;
                }

                var entity = Sprites.Entities[i];
                var sprite = Sprites.Data[i];
                var position = SpriteCulling.DrawPosition(entity, Positions.Data[Positions.IndexOf(entity)].Value, Previous, Alpha);
                var picture = Table + (sprite.Sprite.Value - 1);
                if (Tilts.Count > 0) Tilt(entity, ref sprite, ref picture);
                if (compact)
                {
                    Record(sprite, position, picture->Page, ref quads, ref batches);
                    continue;
                }

                var sliced = shapes && Slices.Count > 0 ? Slices.IndexOf(entity) : -1;
                var masked = shapes && Masked.Count > 0 ? Masked.IndexOf(entity) : -1;
                if (sliced < 0 && masked < 0)
                    Quad(SpriteCulling.Transform(sprite, *picture, position), sprite.Color, picture->Uv, picture->Page, ref quads, ref batches);
                else Shaped(sprite, *picture, position, sliced, masked, ref quads, ref batches);
            }

            endQuad = quads;
            written = batches;
        }

        // A sprite that is sliced, masked or both.
        private void Shaped(in Sprite2D sprite, SpriteInfo info, float2 position, int sliced, int masked, ref int quads, ref int batches)
        {
            var picture = info.Size;
            if (sliced >= 0) info.Size = Slices.Data[sliced].Size;
            var whole = new float4(0, 0, 1, 1);
            var clip = false;
            Rect2D mask = default;
            if (masked >= 0)
            {
                if (!TryArea(Masked.Data[masked].Mask, out mask)) return;
                // A turned sprite cannot be trimmed: all of it or nothing.
                clip = sprite.Rotation == 0;
                if (!clip && !SpriteRegions.CenterInside(whole, info.Pivot, info.Size * sprite.Scale, position, sprite.Rotation, mask)) return;
            }

            if (sliced < 0)
            {
                Region(sprite, info, position, whole, info.Uv, clip, mask, ref quads, ref batches);
                return;
            }

            if (!math.all(picture > 0)) return;
            var border = math.max(Slices.Data[sliced].Border, 0);
            // The borders as the picture has them, then as the drawn size has room for them.
            var u = SpriteRegions.SliceCuts(border.x, border.z, picture.x);
            var v = SpriteRegions.SliceCuts(border.y, border.w, picture.y);
            var x = SpriteRegions.SliceCuts(u.y * picture.x, (1 - u.z) * picture.x, info.Size.x);
            var y = SpriteRegions.SliceCuts(v.y * picture.y, (1 - v.z) * picture.y, info.Size.y);
            // The nine regions from the bottom row up; empty ones are left out.
            for (var row = 0; row < 3; row++)
            for (var column = 0; column < 3; column++)
            {
                var region = new float4(x[column], y[row], x[column + 1], y[row + 1]);
                var from = new float4(u[column], v[row], u[column + 1], v[row + 1]);
                if (math.all(region.zw - region.xy > 1e-6f & from.zw - from.xy > 1e-6f))
                    Region(sprite, info, position, region, Within(info.Uv, from), clip, mask, ref quads, ref batches);
            }
        }

        // Writes the region of a sprite that shows the atlas rectangle `uv`, unless the mask leaves nothing of it.
        private void Region(in Sprite2D sprite, in SpriteInfo info, float2 position, float4 region, float4 uv, bool clip, in Rect2D mask,
            ref int quads, ref int batches)
        {
            if (clip)
            {
                if (!SpriteRegions.TryCut(region, info.Pivot, info.Size * sprite.Scale, position, mask, out var cut)) return;
                if (math.any(cut != region))
                {
                    var start = region.xyxy;
                    uv = Within(uv, (cut - start) / (region.zwzw - start));
                    region = cut;
                }
            }

            Quad(SpriteCulling.Transform(region, sprite, info, position), sprite.Color, uv, info.Page, ref quads, ref batches);
        }

        // The part of a rectangle given as (left, bottom, right, top) fractions of it.
        private static float4 Within(float4 rect, float4 part) =>
            new float4(math.lerp(rect.xy, rect.zw, part.xy), math.lerp(rect.xy, rect.zw, part.zw));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Record(in Sprite2D sprite, float2 position, int page, ref int quads, ref int batches)
        {
            // No 16-bit indices, so a run of a page is one draw however long it is.
            if (batches == 0 || page != Batches[batches - 1].Page)
                Batches[batches++] = new SpriteBatch { FirstQuad = quads, Page = page };
            Batches[batches - 1].QuadCount++;
            Records[quads++] = new SpriteInstance2D
            {
                Position = position, Scale = (half2)sprite.Scale, Rotation = sprite.Rotation, Color = sprite.Color,
                Sprite = (uint)(sprite.Sprite.Value - 1),
            };
        }

        // Inlined so that the counters of the plain loop stay in registers.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Quad(in QuadCorners corners, uint color, float4 uv, int page, ref int quads, ref int batches)
        {
            var inChunk = quads % QuadIndices.MaxQuadsPerChunk;
            if (batches == 0 || inChunk == 0 || page != Batches[batches - 1].Page)
                Batches[batches++] = new SpriteBatch { Chunk = quads / QuadIndices.MaxQuadsPerChunk, FirstQuad = inChunk, Page = page };
            Batches[batches - 1].QuadCount++;
            var v = Vertices + quads * 4;
            v[0] = new SpriteVertex { Position = new float3(corners.BottomLeft, 0), Color = color, Uv = uv.xy };
            v[1] = new SpriteVertex { Position = new float3(corners.TopLeft, 0), Color = color, Uv = uv.xw };
            v[2] = new SpriteVertex { Position = new float3(corners.TopRight, 0), Color = color, Uv = uv.zw };
            v[3] = new SpriteVertex { Position = new float3(corners.BottomRight, 0), Color = color, Uv = uv.zy };
            quads++;
        }

        // Culling used the untilted size, which a tilt only makes smaller.
        private void Tilt(Entity entity, ref Sprite2D sprite, ref SpriteInfo* info)
        {
            var tilt = Tilts.IndexOf(entity);
            if (tilt < 0) return;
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

        private bool TryArea(Entity mask, out Rect2D area)
        {
            area = default;
            if (Masks.Count == 0) return false;
            var index = Masks.IndexOf(mask);
            var at = Positions.IndexOf(mask);
            if (index < 0 || at < 0) return false;
            var center = SpriteCulling.DrawPosition(mask, Positions.Data[at].Value, Previous, Alpha);
            var half = Masks.Data[index].Size * 0.5f;
            area = new Rect2D(center - half, center + half);
            return true;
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

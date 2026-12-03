using System;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// A sprite drawn into rectangles of any size without stretching its frame: the corners keep their shape, the edges
    /// stretch along one direction and the middle along both. Unity calls this a sliced image.
    /// </summary>
    public readonly struct NineSlice
    {
        private readonly SpriteId sprite;
        private readonly float2 size;
        private readonly float2 pivot;
        // Left, bottom, right, top in world units of the picture.
        private readonly float4 border;

        private NineSlice(SpriteId sprite, in SpriteInfo info, float4 border)
        {
            this.sprite = sprite;
            size = info.Size;
            pivot = info.Pivot;
            this.border = border;
        }

        /// <summary>A slice with the same border on every side, in world units of the sprite.</summary>
        public static NineSlice Create(SpriteLibrary library, string name, float border) => Create(library, name, new float4(border));

        /// <summary>
        /// A slice of the sprite <paramref name="name"/> with a border of (left, bottom, right, top) world units of the
        /// sprite. Opposite borders together may not be wider than the sprite.
        /// </summary>
        public static NineSlice Create(SpriteLibrary library, string name, float4 border)
        {
            if (library == null) throw new ArgumentNullException(nameof(library));
            var sprite = library.Find(name);
            var info = library.Table.Info(sprite);
            if (!math.all(border >= 0) || !math.all(border.xy + border.zw <= info.Size + 1e-5f))
                throw new ArgumentOutOfRangeException(nameof(border), $"The borders do not fit into '{name}'.");
            return new NineSlice(sprite, info, border);
        }

        /// <summary>
        /// Adds up to nine sprites that fill <paramref name="rect"/>. <paramref name="scale"/> is how large the picture's
        /// own size is drawn; where a rectangle is too small for two borders, they shrink in that direction.
        /// </summary>
        public unsafe void Draw(SpriteStream stream, in Rect2D rect, float scale, uint color, short layer)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            var room = rect.Max - rect.Min;
            if (!math.all(room > 0) || !(scale > 0) || !math.all(size > 0)) return;
            var shared = new Sprite2D { Sprite = sprite, Color = color, Layer = layer };
            NineSliceEmitter.Emit(this, rect, scale, shared, stream.Items, stream.PartList);
            stream.Track();
        }

        // Writes the nine parts; compiled by Burst, because a menu or a list draws many of them every frame.
        internal unsafe void Emit(in Rect2D rect, float scale, Sprite2D drawn, UnsafeList<StreamedSprite>* items, UnsafeList<float4>* parts)
        {
            var low = border.xy * scale;
            var high = border.zw * scale;
            var fit = math.min(1, (rect.Max - rect.Min) / math.max(low + high, 1e-9f));
            low *= fit;
            high *= fit;

            // Where the cuts are, on the screen and in fractions of the picture.
            var x = new float4(rect.Min.x, rect.Min.x + low.x, rect.Max.x - high.x, rect.Max.x);
            var y = new float4(rect.Min.y, rect.Min.y + low.y, rect.Max.y - high.y, rect.Max.y);
            var u = new float4(0, border.x / size.x, 1 - border.z / size.x, 1);
            var v = new float4(0, border.y / size.y, 1 - border.w / size.y, 1);
            for (var row = 0; row < 3; row++)
            for (var column = 0; column < 3; column++)
            {
                var width = x[column + 1] - x[column];
                var height = y[row + 1] - y[row];
                var wide = u[column + 1] - u[column];
                var tall = v[row + 1] - v[row];
                if (!(width > 1e-6f && height > 1e-6f && wide > 1e-6f && tall > 1e-6f)) continue;
                var stretch = new float2(width / (wide * size.x), height / (tall * size.y));
                var position = new float2(x[column], y[row]) + (pivot - new float2(u[column], v[row])) * size * stretch;
                drawn.Scale = stretch;
                parts->Add(new float4(u[column], v[row], u[column + 1], v[row + 1]));
                items->Add(new StreamedSprite { Sprite = drawn, Position = position, Part = parts->Length });
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    internal static unsafe class NineSliceEmitter
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void Emit(in NineSlice slice, in Rect2D rect, float scale, in Sprite2D drawn,
            UnsafeList<StreamedSprite>* items, UnsafeList<float4>* parts) => slice.Emit(rect, scale, drawn, items, parts);
    }
}

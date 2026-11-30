using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// A fixed width bitmap font that draws through the sprite path: each character becomes a sprite of a
    /// <see cref="SpriteStream"/>. Drawing allocates nothing on the managed heap.
    /// </summary>
    public sealed unsafe class BitmapFont : IDisposable
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Text.Draw");

        private UnsafeList<int> glyphs;
        private readonly int fallback;
        private readonly float2 step;

        private BitmapFont(UnsafeList<int> glyphs, int fallback, float2 step)
        {
            this.glyphs = glyphs;
            this.fallback = fallback;
            this.step = step;
        }

        /// <summary>Distance between two lines at scale one.</summary>
        public float LineHeight => step.y;

        /// <summary>
        /// Cuts the glyphs out of the sheet sprite and adds them to the library as <c>name/code</c>. Missing lower case
        /// letters use the upper case glyph; other missing characters show '?' when the font has it.
        /// Throws <see cref="FlintAssetException"/> before adding anything when the sheet is missing or the name is taken.
        /// </summary>
        public static BitmapFont Create(FontAsset asset, SpriteLibrary library, string name)
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (library == null) throw new ArgumentNullException(nameof(library));
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A font needs a name.", nameof(name));
            var sheet = library.Table.Pointer[library.Find(asset.Sheet).Value - 1];

            int columns = 0, highest = 0;
            foreach (var row in asset.Rows)
            {
                columns = math.max(columns, row.Length);
                foreach (var character in row)
                {
                    if (character == ' ') continue;
                    if (library.TryFind(GlyphName(name, character), out _))
                        throw new FlintAssetException($"There already is a font called '{name}'.");
                    highest = math.max(highest, math.max((int)character, (int)char.ToLowerInvariant(character)));
                }
            }

            var glyphs = new UnsafeList<int>(highest + 1, Allocator.Persistent);
            glyphs.Resize(highest + 1, NativeArrayOptions.ClearMemory);
            var cells = new float2(columns, asset.Rows.Count);
            var uvSize = (sheet.Uv.zw - sheet.Uv.xy) / cells;
            var size = sheet.Size / cells;
            for (var r = 0; r < asset.Rows.Count; r++)
            for (var c = 0; c < asset.Rows[r].Length; c++)
            {
                var character = asset.Rows[r][c];
                if (character == ' ') continue;
                // The first row is at the top of the sheet; texture coordinates grow upwards.
                var min = new float2(sheet.Uv.x + c * uvSize.x, sheet.Uv.w - (r + 1) * uvSize.y);
                var info = new SpriteInfo { Uv = new float4(min, min + uvSize), Size = size, Pivot = 0, Page = sheet.Page };
                glyphs[character] = library.Add(GlyphName(name, character), info).Value;
            }

            foreach (var row in asset.Rows)
            foreach (var character in row)
            {
                var lower = char.ToLowerInvariant(character);
                if (character != ' ' && glyphs[lower] == 0) glyphs[lower] = glyphs[character];
            }

            var fallback = '?' < glyphs.Length ? glyphs['?'] : 0;
            return new BitmapFont(glyphs, fallback, size * new float2(asset.Advance, asset.LineHeight));
        }

        /// <summary>
        /// Adds the text to a stream. <paramref name="position"/> is the lower edge of the first line at its left,
        /// center or right end, by alignment; further lines go downwards. Returns the pen position after the last character.
        /// </summary>
        public float2 Draw(SpriteStream stream, ReadOnlySpan<char> text, float2 position, in TextStyle style)
        {
            ThrowIfDisposed();
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            float2 end;
            using (Marker.Auto())
            {
                fixed (char* characters = text)
                {
                    new DrawTextJob
                    {
                        Text = characters, Length = text.Length, Glyphs = glyphs.Ptr, GlyphCount = glyphs.Length, Fallback = fallback,
                        Position = position, Step = step * style.Scale, Style = style, Output = stream.Items, End = &end,
                    }.Run();
                }
            }

            stream.Track();
            return end;
        }

        /// <summary>Like <see cref="Draw"/> for a whole number, without creating a string.</summary>
        public float2 DrawNumber(SpriteStream stream, long value, float2 position, in TextStyle style)
        {
            // 19 digits and a sign.
            var buffer = stackalloc char[20];
            var first = 20;
            // Negating the smallest value overflows a long but not an unsigned one.
            var magnitude = value < 0 ? unchecked((ulong)-value) : (ulong)value;
            do
            {
                buffer[--first] = (char)('0' + (int)(magnitude % 10));
                magnitude /= 10;
            } while (magnitude != 0);

            if (value < 0) buffer[--first] = '-';
            return Draw(stream, new ReadOnlySpan<char>(buffer + first, 20 - first), position, style);
        }

        /// <summary>Width of the widest line and height of all lines.</summary>
        public float2 Measure(ReadOnlySpan<char> text, float scale)
        {
            ThrowIfDisposed();
            int widest = 0, current = 0, lines = 1;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n')
                {
                    lines++;
                    current = 0;
                }
                else if (text[i] != '\r')
                {
                    widest = math.max(widest, ++current);
                }
            }

            return new float2(widest, lines) * step * scale;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (glyphs.IsCreated) glyphs.Dispose();
        }

        private static string GlyphName(string font, char character) => $"{font}/{(int)character}";

        private void ThrowIfDisposed()
        {
            if (!glyphs.IsCreated) throw new ObjectDisposedException(nameof(BitmapFont));
        }
    }
}

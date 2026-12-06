using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>What a character draws and how far it moves the pen.</summary>
    internal struct GlyphEntry
    {
        public int Sprite;
        public float Advance;
    }

    /// <summary>
    /// A font that draws through the sprite path: each character becomes a sprite of a <see cref="SpriteStream"/>. It is
    /// either a fixed width sheet (<see cref="FontAsset"/>) or proportional (<see cref="GlyphFontAsset"/>). Drawing
    /// allocates nothing on the managed heap.
    /// </summary>
    public sealed unsafe class BitmapFont : IDisposable
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Text.Draw");

        // One entry per character code up to the highest one of the font.
        private UnsafeList<GlyphEntry> glyphs;
        private readonly GlyphEntry fallback;
        private readonly float lineHeight;

        private BitmapFont(UnsafeList<GlyphEntry> glyphs, GlyphEntry fallback, float lineHeight)
        {
            this.glyphs = glyphs;
            this.fallback = fallback;
            this.lineHeight = lineHeight;
        }

        /// <summary>Distance between two lines at scale one.</summary>
        public float LineHeight => lineHeight;

        /// <summary>
        /// Reads a font file of either kind and creates the font as <see cref="Create"/> or
        /// <see cref="CreateProportional"/> does.
        /// </summary>
        public static BitmapFont Load(byte[] bytes, SpriteLibrary library, string name)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            return ContentFormat.KindOf(bytes) == ContentFormat.GlyphFontKind
                ? CreateProportional(GlyphFontAsset.Load(bytes), library, name)
                : Create(FontAsset.Load(bytes), library, name);
        }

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

            var sprites = new int[highest + 1];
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
                sprites[character] = library.Add(GlyphName(name, character), info).Value;
            }

            foreach (var row in asset.Rows)
            foreach (var character in row)
            {
                var lower = char.ToLowerInvariant(character);
                if (character != ' ' && sprites[lower] == 0) sprites[lower] = sprites[character];
            }

            var step = size.x * asset.Advance;
            var fallback = new GlyphEntry { Sprite = '?' < sprites.Length ? sprites['?'] : 0, Advance = step };
            var glyphs = Table(sprites.Length, fallback);
            for (var code = 0; code < sprites.Length; code++)
                if (sprites[code] != 0) glyphs[code] = new GlyphEntry { Sprite = sprites[code], Advance = step };
            if (' ' < glyphs.Length) glyphs[' '] = new GlyphEntry { Advance = step };
            return new BitmapFont(glyphs, fallback, size.y * asset.LineHeight);
        }

        /// <summary>
        /// Like <see cref="Create"/> for a proportional font. Missing characters show '?' when the font has it.
        /// </summary>
        public static BitmapFont CreateProportional(GlyphFontAsset asset, SpriteLibrary library, string name)
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (library == null) throw new ArgumentNullException(nameof(library));
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A font needs a name.", nameof(name));
            var sheet = library.Table.Pointer[library.Find(asset.Sheet).Value - 1];

            var highest = ' ' + 0;
            foreach (var glyph in asset.Glyphs)
            {
                if (library.TryFind(GlyphName(name, glyph.Character), out _))
                    throw new FlintAssetException($"There already is a font called '{name}'.");
                highest = math.max(highest, glyph.Character);
            }

            var sheetPixels = new float2(asset.SheetWidth, asset.SheetHeight);
            var unitsPerPixel = sheet.Size / sheetPixels;
            var uvPerPixel = (sheet.Uv.zw - sheet.Uv.xy) / sheetPixels;
            var entries = new GlyphEntry[highest + 1];
            var known = new bool[highest + 1];
            foreach (var glyph in asset.Glyphs)
            {
                var entry = new GlyphEntry { Advance = glyph.Advance * unitsPerPixel.x };
                if (glyph.Width > 0 && glyph.Height > 0)
                {
                    var pixels = new float2(glyph.Width, glyph.Height);
                    var min = sheet.Uv.xy + new float2(glyph.X, glyph.Y) * uvPerPixel;
                    var info = new SpriteInfo
                    {
                        Uv = new float4(min, min + pixels * uvPerPixel), Size = pixels * unitsPerPixel,
                        // A pivot outside the picture places it relative to the pen.
                        Pivot = -new float2(glyph.OffsetX, glyph.OffsetY) / pixels, Page = sheet.Page,
                    };
                    entry.Sprite = library.Add(GlyphName(name, glyph.Character), info).Value;
                }

                entries[glyph.Character] = entry;
                known[glyph.Character] = true;
            }

            var fallback = known['?' < known.Length ? '?' : 0]
                ? entries['?']
                : new GlyphEntry { Advance = entries[' '].Advance };
            var table = Table(entries.Length, fallback);
            for (var code = 0; code < entries.Length; code++)
                if (known[code]) table[code] = entries[code];
            return new BitmapFont(table, fallback, asset.LineHeight * unitsPerPixel.y);
        }

        // A line break's other half takes no room.
        private static UnsafeList<GlyphEntry> Table(int length, GlyphEntry fallback)
        {
            var table = new UnsafeList<GlyphEntry>(length, Allocator.Persistent);
            table.Resize(length, NativeArrayOptions.UninitializedMemory);
            for (var code = 0; code < length; code++) table[code] = code == '\r' ? default : fallback;
            return table;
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
                    var job = new DrawTextJob
                    {
                        Text = characters, Length = text.Length, Glyphs = glyphs.Ptr, GlyphCount = glyphs.Length, Fallback = fallback,
                        Position = position, LineStep = lineHeight * style.Scale, Style = style, Output = stream.Items, End = &end,
                    };
                    DrawText.Run(&job);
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
            float widest = 0, current = 0;
            var lines = 1;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n')
                {
                    lines++;
                    current = 0;
                }
                else if (text[i] != '\r')
                {
                    current += Advance(text[i]);
                    widest = math.max(widest, current);
                }
            }

            return new float2(widest, lines * lineHeight) * scale;
        }

        /// <summary>
        /// Like <see cref="TextWrap.Next"/> with a line that is <paramref name="width"/> units wide at
        /// <paramref name="scale"/> instead of a number of characters.
        /// </summary>
        public bool NextLine(ReadOnlySpan<char> text, ref int position, float width, float scale, out int start, out int length)
        {
            ThrowIfDisposed();
            // A little slack, so a line as wide as its room is not broken by rounding.
            var room = width / math.max(scale, 1e-6f) + lineHeight * 1e-4f;
            var end = text.Length;
            var i = position;
            // Pointers, because the editor's runtime pays for every span access.
            fixed (char* characters = text)
            {
                var table = glyphs.Ptr;
                var count = glyphs.Length;
                var beyond = fallback.Advance;
                var used = 0f;
                for (; i < end; i++)
                {
                    var character = characters[i];
                    if (character == '\n') break;
                    used += character < count ? table[character].Advance : beyond;
                    if (used > room) return TextWrap.Next(text, ref position, i - position, out start, out length);
                }

                // The common case, a whole line that fits, needs no second look for a place to break.
                start = position;
                length = 0;
                if (position >= end) return false;
                position = i + 1;
                while (i > start && characters[i - 1] == ' ') i--;
            }

            length = i - start;
            return true;
        }

        private float Advance(char character) => character < glyphs.Length ? glyphs[character].Advance : fallback.Advance;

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

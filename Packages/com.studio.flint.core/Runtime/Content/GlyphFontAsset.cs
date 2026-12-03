using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>One character of a <see cref="GlyphFontAsset"/>. All lengths are pixels of the sheet.</summary>
    public readonly struct FontGlyph
    {
        /// <summary>
        /// Describes a glyph. A glyph without width or height, such as the space, draws nothing and only moves the pen.
        /// </summary>
        public FontGlyph(char character, int x, int y, int width, int height, float offsetX, float offsetY, float advance)
        {
            Character = character;
            X = x;
            Y = y;
            Width = width;
            Height = height;
            OffsetX = offsetX;
            OffsetY = offsetY;
            Advance = advance;
        }

        /// <summary>The character.</summary>
        public char Character { get; }
        /// <summary>Left edge of the picture in the sheet.</summary>
        public int X { get; }
        /// <summary>Lower edge of the picture in the sheet, counted from the bottom.</summary>
        public int Y { get; }
        /// <summary>Width of the picture.</summary>
        public int Width { get; }
        /// <summary>Height of the picture.</summary>
        public int Height { get; }
        /// <summary>From the pen to the left edge of the picture.</summary>
        public float OffsetX { get; }
        /// <summary>From the lower edge of the line to the lower edge of the picture.</summary>
        public float OffsetY { get; }
        /// <summary>How far the pen moves.</summary>
        public float Advance { get; }
    }

    /// <summary>
    /// A proportional font: a sheet sprite and where every character sits in it, with its own offset and advance. The
    /// content compiler makes it from a TrueType file.
    /// </summary>
    public sealed class GlyphFontAsset
    {
        private const int BytesPerGlyph = 32;
        private readonly FontGlyph[] glyphs;

        /// <summary>
        /// Creates a font description. <paramref name="sheetWidth"/> and <paramref name="sheetHeight"/> are the size of the
        /// sheet sprite in pixels, <paramref name="lineHeight"/> the distance between two lines in the same pixels.
        /// </summary>
        public GlyphFontAsset(string sheet, int sheetWidth, int sheetHeight, float lineHeight, IReadOnlyList<FontGlyph> glyphs)
        {
            if (string.IsNullOrEmpty(sheet)) throw new ArgumentException("A font needs a sheet sprite.", nameof(sheet));
            if (sheetWidth <= 0 || sheetHeight <= 0) throw new ArgumentException("The sheet needs a size.", nameof(sheetWidth));
            if (!(lineHeight > 0) || float.IsInfinity(lineHeight))
                throw new ArgumentException("The line height must be positive.", nameof(lineHeight));
            if (glyphs == null || glyphs.Count == 0) throw new ArgumentException("A font needs characters.", nameof(glyphs));

            this.glyphs = new FontGlyph[glyphs.Count];
            var seen = new HashSet<char>();
            for (var i = 0; i < glyphs.Count; i++)
            {
                var glyph = glyphs[i];
                if (char.IsControl(glyph.Character) || char.IsSurrogate(glyph.Character))
                    throw new ArgumentException($"Glyph {i} is a character that cannot be drawn.", nameof(glyphs));
                if (!seen.Add(glyph.Character))
                    throw new ArgumentException($"Character '{glyph.Character}' appears twice.", nameof(glyphs));
                if (glyph.X < 0 || glyph.Y < 0 || glyph.Width < 0 || glyph.Height < 0
                    || (long)glyph.X + glyph.Width > sheetWidth || (long)glyph.Y + glyph.Height > sheetHeight)
                    throw new ArgumentException($"Character '{glyph.Character}' is outside the sheet.", nameof(glyphs));
                if (!IsFinite(glyph.OffsetX) || !IsFinite(glyph.OffsetY) || !IsFinite(glyph.Advance) || glyph.Advance < 0)
                    throw new ArgumentException($"Character '{glyph.Character}' has an invalid offset or advance.", nameof(glyphs));
                this.glyphs[i] = glyph;
            }

            Sheet = sheet;
            SheetWidth = sheetWidth;
            SheetHeight = sheetHeight;
            LineHeight = lineHeight;
        }

        /// <summary>Name of the sprite that holds the glyphs.</summary>
        public string Sheet { get; }
        /// <summary>Width of the sheet in pixels.</summary>
        public int SheetWidth { get; }
        /// <summary>Height of the sheet in pixels.</summary>
        public int SheetHeight { get; }
        /// <summary>Distance between two lines in pixels.</summary>
        public float LineHeight { get; }
        /// <summary>The characters of the font.</summary>
        public IReadOnlyList<FontGlyph> Glyphs => glyphs;

        /// <summary>Serializes to the binary glyph font format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.GlyphFontKind, writer =>
        {
            writer.String(Sheet);
            writer.Int32(SheetWidth);
            writer.Int32(SheetHeight);
            writer.Single(LineHeight);
            writer.Int32(glyphs.Length);
            foreach (var glyph in glyphs)
            {
                writer.Int32(glyph.Character);
                writer.Int32(glyph.X);
                writer.Int32(glyph.Y);
                writer.Int32(glyph.Width);
                writer.Int32(glyph.Height);
                writer.Single(glyph.OffsetX);
                writer.Single(glyph.OffsetY);
                writer.Single(glyph.Advance);
            }
        });

        /// <summary>Reads the binary glyph font format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static GlyphFontAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.GlyphFontKind);
            var sheet = reader.String();
            var width = reader.Int32();
            var height = reader.Int32();
            var lineHeight = reader.Single();
            var read = new FontGlyph[reader.Count("glyph", BytesPerGlyph)];
            for (var i = 0; i < read.Length; i++)
            {
                var character = reader.Int32();
                if (character < 0 || character > char.MaxValue) throw new FlintAssetException($"Glyph {i} is not a character.");
                read[i] = new FontGlyph((char)character, reader.Int32(), reader.Int32(), reader.Int32(), reader.Int32(),
                    reader.Single(), reader.Single(), reader.Single());
            }

            reader.End();
            try
            {
                return new GlyphFontAsset(sheet, width, height, lineHeight, read);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}

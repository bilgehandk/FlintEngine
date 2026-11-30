using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>
    /// A bitmap font: which sprite holds the glyph sheet and which character sits in which cell. All cells have the
    /// same size; the sheet is divided into as many columns as the longest row and as many rows as are listed.
    /// </summary>
    public sealed class FontAsset
    {
        private readonly string[] rows;

        /// <summary>
        /// Creates a font description. <paramref name="rows"/> list the characters of the sheet from the top; a space
        /// marks an unused cell. <paramref name="advance"/> and <paramref name="lineHeight"/> are fractions of a cell.
        /// </summary>
        public FontAsset(string sheet, IReadOnlyList<string> rows, float advance = 1, float lineHeight = 1)
        {
            if (string.IsNullOrEmpty(sheet)) throw new ArgumentException("A font needs a sheet sprite.", nameof(sheet));
            if (rows == null) throw new ArgumentException("A font needs characters.", nameof(rows));
            if (!(advance > 0) || float.IsInfinity(advance)) throw new ArgumentException("The advance must be positive.", nameof(advance));
            if (!(lineHeight > 0) || float.IsInfinity(lineHeight))
                throw new ArgumentException("The line height must be positive.", nameof(lineHeight));

            this.rows = new string[rows.Count];
            var seen = new HashSet<char>();
            for (var r = 0; r < rows.Count; r++)
            {
                this.rows[r] = rows[r] ?? throw new ArgumentException($"Row {r} is null.", nameof(rows));
                foreach (var character in this.rows[r])
                {
                    if (char.IsControl(character) || char.IsSurrogate(character))
                        throw new ArgumentException($"Row {r} contains a character that cannot be a glyph.", nameof(rows));
                    if (character != ' ' && !seen.Add(character))
                        throw new ArgumentException($"Character '{character}' appears twice.", nameof(rows));
                }
            }

            if (seen.Count == 0) throw new ArgumentException("A font needs characters.", nameof(rows));
            Sheet = sheet;
            Advance = advance;
            LineHeight = lineHeight;
        }

        /// <summary>Name of the sprite that holds the glyphs.</summary>
        public string Sheet { get; }
        /// <summary>Characters of each row of the sheet, top first.</summary>
        public IReadOnlyList<string> Rows => rows;
        /// <summary>Horizontal step per character, as a fraction of the cell width.</summary>
        public float Advance { get; }
        /// <summary>Vertical step per line, as a fraction of the cell height.</summary>
        public float LineHeight { get; }

        /// <summary>Serializes to the binary font format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.FontKind, writer =>
        {
            writer.String(Sheet);
            writer.Single(Advance);
            writer.Single(LineHeight);
            writer.Int32(rows.Length);
            foreach (var row in rows) writer.String(row);
        });

        /// <summary>Reads the binary font format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static FontAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.FontKind);
            var sheet = reader.String();
            var advance = reader.Single();
            var lineHeight = reader.Single();
            var rows = new string[reader.Count("row", 2)];
            for (var i = 0; i < rows.Length; i++) rows[i] = reader.String();
            reader.End();
            try
            {
                return new FontAsset(sheet, rows, advance, lineHeight);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}

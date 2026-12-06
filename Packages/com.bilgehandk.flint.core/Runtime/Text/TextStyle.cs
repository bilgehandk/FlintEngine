namespace Flint.Core
{
    /// <summary>Horizontal placement of each line relative to the text position.</summary>
    public enum TextAlign
    {
        /// <summary>Lines start at the position.</summary>
        Left = 0,
        /// <summary>Lines are centered on it.</summary>
        Center = 1,
        /// <summary>Lines end at it.</summary>
        Right = 2,
    }

    /// <summary>How text is drawn. Create it with <see cref="Create"/>; a zeroed style is invisible.</summary>
    public struct TextStyle
    {
        /// <summary>Size factor of the glyph sprites.</summary>
        public float Scale;
        /// <summary>Tint as packed RGBA bytes, red in the lowest byte.</summary>
        public uint Color;
        /// <summary>Sorting layer.</summary>
        public short Layer;
        /// <summary>Line alignment.</summary>
        public TextAlign Align;

        /// <summary>A white, left aligned style at scale one unless said otherwise.</summary>
        public static TextStyle Create(short layer = 0, float scale = 1, uint color = uint.MaxValue, TextAlign align = TextAlign.Left) =>
            new TextStyle { Layer = layer, Scale = scale, Color = color, Align = align };
    }
}

using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Appends one glyph sprite per visible character to a sprite stream.</summary>
    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct DrawTextJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public char* Text;
        public int Length;
        /// <summary>Sprite handle value, zero where nothing is drawn, and advance per character code.</summary>
        [NativeDisableUnsafePtrRestriction] public GlyphEntry* Glyphs;
        public int GlyphCount;
        /// <summary>Used for codes beyond the table.</summary>
        public GlyphEntry Fallback;
        public float2 Position;
        /// <summary>Scaled distance between two lines.</summary>
        public float LineStep;
        public TextStyle Style;
        [NativeDisableUnsafePtrRestriction] public UnsafeList<StreamedSprite>* Output;
        [NativeDisableUnsafePtrRestriction] public float2* End;

        public void Execute()
        {
            var pen = Position;
            var start = 0;
            for (var line = 0; start <= Length; line++)
            {
                var stop = start;
                var width = 0f;
                for (; stop < Length && Text[stop] != '\n'; stop++)
                    width += Text[stop] < GlyphCount ? Glyphs[Text[stop]].Advance : Fallback.Advance;

                // Left, center and right shift a line by none, half or all of its width.
                pen = new float2(Position.x - width * Style.Scale * ((int)Style.Align * 0.5f), Position.y - line * LineStep);
                for (var i = start; i < stop; i++)
                {
                    var glyph = Text[i] < GlyphCount ? Glyphs[Text[i]] : Fallback;
                    if (glyph.Sprite != 0)
                    {
                        Output->Add(new StreamedSprite
                        {
                            Sprite = new Sprite2D { Sprite = new SpriteId(glyph.Sprite), Color = Style.Color, Scale = Style.Scale, Layer = Style.Layer },
                            Position = pen,
                        });
                    }

                    pen.x += glyph.Advance * Style.Scale;
                }

                start = stop + 1;
            }

            *End = pen;
        }
    }

    // A label is drawn by a direct call into Burst: scheduling a job costs more than a short line of text.
    [BurstCompile(CompileSynchronously = true)]
    internal static unsafe class DrawText
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void Run(DrawTextJob* job) => job->Execute();
    }
}

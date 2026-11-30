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
        /// <summary>Sprite handle value per character code, zero where the font has no glyph.</summary>
        [NativeDisableUnsafePtrRestriction] public int* Glyphs;
        public int GlyphCount;
        public int Fallback;
        public float2 Position;
        /// <summary>Scaled horizontal and vertical step.</summary>
        public float2 Step;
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
                var characters = 0;
                for (; stop < Length && Text[stop] != '\n'; stop++)
                    if (Text[stop] != '\r') characters++;

                // Left, center and right shift a line by none, half or all of its width.
                pen = new float2(Position.x - characters * Step.x * ((int)Style.Align * 0.5f), Position.y - line * Step.y);
                for (var i = start; i < stop; i++)
                {
                    var character = Text[i];
                    if (character == '\r') continue;
                    if (character != ' ')
                    {
                        var glyph = character < GlyphCount ? Glyphs[character] : 0;
                        if (glyph == 0) glyph = Fallback;
                        if (glyph != 0)
                        {
                            Output->Add(new StreamedSprite
                            {
                                Sprite = new Sprite2D { Sprite = new SpriteId(glyph), Color = Style.Color, Scale = Style.Scale, Layer = Style.Layer },
                                Position = pen,
                            });
                        }
                    }

                    pen.x += Step.x;
                }

                start = stop + 1;
            }

            *End = pen;
        }
    }
}

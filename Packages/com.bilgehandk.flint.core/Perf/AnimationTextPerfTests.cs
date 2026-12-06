using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class AnimationTextPerfTests
    {
        // 100k animated sprites spread over four looping clips of eight frames.
        [Test, Performance, Category("Performance")]
        public void Animation_Update100k()
        {
            const int count = 100000;
            using var sprites = new SpriteTable(1);
            var sprite = sprites.Add(default);
            using var clips = new AnimationTable(4);
            var ids = new AnimationId[4];
            for (var c = 0; c < ids.Length; c++)
            {
                var frames = new AnimationFrame[8];
                for (var f = 0; f < frames.Length; f++) frames[f] = new AnimationFrame(sprite, 0.05f + c * 0.01f);
                ids[c] = clips.Add(frames, true);
            }

            using var world = new World(count);
            var animations = world.Register<SpriteAnimation2D>(count);
            var drawn = world.Register<Sprite2D>(count);
            var random = new FlintRandom(7);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                var animation = SpriteAnimation2D.Play(ids[i % 4]);
                animation.Time = random.NextFloat(0, 0.4f);
                animations.Add(e, animation);
                drawn.Add(e, default);
            }

            Action step = () => new AnimateSpritesJob
            {
                Animations = animations.View(), Sprites = drawn.View(), Clips = clips.View(), DeltaTime = 1f / 60,
            }.Run();
            PerfGate.Measure("animation.update.100k", 1.0, step, samples: 100);
        }

        // 10k glyphs: 100 lines of 100 characters.
        [Test, Performance, Category("Performance")]
        public void Text_Draw10kGlyphs()
        {
            using var library = new SpriteLibrary();
            library.Add("sheet", new SpriteInfo { Uv = 1, Size = 1 });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "0123456789" }), library, "digits");
            using var stream = new SpriteStream(10000);
            var line = new string('7', 100);
            Action frame = () =>
            {
                stream.Clear();
                for (var i = 0; i < 100; i++) font.Draw(stream, line, i, TextStyle.Create());
            };
            PerfGate.Measure("text.draw.10k", 1.0, frame, samples: 100);
            Assert.AreEqual(10000, stream.Count);
            Assert.AreEqual(0, stream.GrowthCount);
        }

        // The same amount of text with a proportional font, whose advances differ per character.
        [Test, Performance, Category("Performance")]
        public void Text_Draw10kProportionalGlyphs()
        {
            using var library = new SpriteLibrary();
            library.Add("sheet", new SpriteInfo { Uv = 1, Size = 1 });
            var glyphs = new FontGlyph[10];
            for (var i = 0; i < glyphs.Length; i++) glyphs[i] = new FontGlyph((char)('0' + i), i, 0, 1, 1, 0, 0, 1 + i * 0.1f);
            using var font = BitmapFont.CreateProportional(new GlyphFontAsset("sheet", 10, 1, 1, glyphs), library, "digits");
            using var stream = new SpriteStream(10000);
            var line = new string('7', 100);
            Action frame = () =>
            {
                stream.Clear();
                for (var i = 0; i < 100; i++) font.Draw(stream, line, i, TextStyle.Create(align: TextAlign.Center));
            };
            PerfGate.Measure("text.draw.proportional.10k", 1.0, frame, samples: 100);
            Assert.AreEqual(10000, stream.Count);
            Assert.AreEqual(0, stream.GrowthCount);
        }
    }
}

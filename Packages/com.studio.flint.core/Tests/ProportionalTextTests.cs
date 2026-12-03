using System;
using System.Collections.Generic;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class ProportionalTextTests
    {
        private World world;
        private SpriteLibrary library;
        private SpriteStream stream;
        private SpriteRenderQueue queue;
        private BitmapFont font;

        // A 40 x 20 pixel sheet shown 20 x 10 units large, so one pixel is half a unit.
        private static GlyphFontAsset Asset() => new GlyphFontAsset("sheet", 40, 20, 20, new[]
        {
            new FontGlyph(' ', 0, 0, 0, 0, 0, 0, 4),
            new FontGlyph('?', 0, 0, 4, 8, 0, 4, 6),
            new FontGlyph('i', 4, 0, 2, 10, 1, 4, 4),
            new FontGlyph('W', 10, 0, 12, 10, 0, 4, 12),
            new FontGlyph('g', 22, 0, 6, 12, 1, -2, 8),
            new FontGlyph('İ', 28, 0, 4, 14, 0, 4, 6),
        });

        [SetUp]
        public void SetUp()
        {
            world = new World(1);
            world.Register<Sprite2D>(1);
            world.Register<Position2D>(1);
            library = new SpriteLibrary();
            library.Add("sheet", new SpriteInfo { Uv = new float4(0.5f, 0.5f, 1, 1), Size = new float2(20, 10), Pivot = 0.5f, Page = 2 });
            stream = new SpriteStream(64);
            queue = new SpriteRenderQueue(64);
            font = BitmapFont.CreateProportional(Asset(), library, "noto");
        }

        [TearDown]
        public void TearDown()
        {
            font.Dispose();
            queue.Dispose();
            stream.Dispose();
            library.Dispose();
            world.Dispose();
        }

        private SpriteVertex* Quads()
        {
            queue.Prepare(world.Store<Sprite2D>(), world.Store<Position2D>(), library.Table, new Rect2D(-1000, 1000), stream);
            return queue.Vertices;
        }

        private static float2 Min(SpriteVertex* v, int quad) => v[quad * 4].Position.xy;
        private static float2 Max(SpriteVertex* v, int quad) => v[quad * 4 + 2].Position.xy;

        [Test]
        public void Glyphs_SitAtTheirOffsets_AndAdvanceByTheirOwnWidth()
        {
            var end = font.Draw(stream, "iW", new float2(100, 50), TextStyle.Create());
            var v = Quads();
            Assert.AreEqual(2, queue.QuadCount);
            Assert.AreEqual(new float2(100.5f, 52), Min(v, 0), "offset 1,4 pixels");
            Assert.AreEqual(new float2(101.5f, 57), Max(v, 0), "2 x 10 pixels");
            Assert.AreEqual(new float2(102, 52), Min(v, 1), "after the advance of i");
            Assert.AreEqual(new float2(108, 57), Max(v, 1));
            Assert.AreEqual(new float2(108, 50), end);
            Assert.AreEqual(10, font.LineHeight);
            Assert.AreEqual(2, queue.Batch(0).Page);
            // Pixel 4..6 of 40 and 0..10 of 20 inside the sheet's rectangle.
            Assert.AreEqual(new float2(0.55f, 0.5f), v[0].Uv);
            Assert.AreEqual(new float2(0.575f, 0.75f), v[2].Uv);
        }

        [Test]
        public void Descenders_GoBelowTheLine_AndSpacesDrawNothing()
        {
            var end = font.Draw(stream, " g", 0, TextStyle.Create(scale: 2));
            var v = Quads();
            Assert.AreEqual(1, queue.QuadCount);
            Assert.AreEqual(new float2(5, -2), Min(v, 0));
            Assert.AreEqual(new float2(11, 10), Max(v, 0));
            Assert.AreEqual(12, end.x);
        }

        [TestCase(TextAlign.Left, 0f, 0f)]
        [TestCase(TextAlign.Center, -4f, -1f)]
        [TestCase(TextAlign.Right, -8f, -2f)]
        public void Lines_AreAlignedByTheirOwnWidth(TextAlign align, float first, float second)
        {
            // "iW" is 8 units wide, "i" 2.
            font.Draw(stream, "iW\ni", 0, TextStyle.Create(align: align));
            var v = Quads();
            Assert.AreEqual(first + 0.5f, Min(v, 0).x);
            Assert.AreEqual(second + 0.5f, Min(v, 2).x);
            Assert.AreEqual(-8, Min(v, 2).y);
        }

        [Test]
        public void Measure_AddsTheAdvances()
        {
            Assert.AreEqual(new float2(8, 20), font.Measure("iW\r\ni", 1));
            Assert.AreEqual(new float2(16, 20), font.Measure("iW", 2));
            Assert.AreEqual(new float2(0, 10), font.Measure("", 1));
        }

        [Test]
        public void MissingCharacters_ShowTheQuestionMark()
        {
            var end = font.Draw(stream, "x€İ", 0, TextStyle.Create());
            Assert.AreEqual(3, stream.Count);
            Assert.AreEqual(3 + 3 + 3, end.x);
            Assert.AreEqual(9, font.Measure("x€İ", 1).x);
        }

        [Test]
        public void NextLine_WrapsByWidth()
        {
            // At scale one: i 2, W 6, space 2.
            const string text = "ii ii W\nWW";
            var lines = new List<string>();
            for (var position = 0; font.NextLine(text, ref position, 10, 1, out var start, out var length);)
                lines.Add(text.Substring(start, length));
            CollectionAssert.AreEqual(new[] { "ii ii", "W", "W", "W" }, lines);
            var wide = 0;
            for (var position = 0; font.NextLine(text, ref position, 100, 1, out _, out _);) wide++;
            Assert.AreEqual(2, wide);
        }

        [Test]
        public void Ui_WrapsLabelsByWidth()
        {
            library.Add("white", new SpriteInfo { Uv = 1, Size = 1 });
            using var ui = new Ui(font, library, "white");
            // One hundredth of the view is one unit, so a line of height 10 draws at scale one.
            var view = new Rect2D(0, 100);
            ui.Begin(view, view, default);
            ui.Label(new Rect2D(0, new float2(18, 40)), "WW WW", 10, TextAlign.Left);
            ui.End();
            Assert.AreEqual(4, ui.Stream.Count);
            queue.Prepare(world.Store<Sprite2D>(), world.Store<Position2D>(), library.Table, new Rect2D(-1000, 1000), ui.Stream);
            Assert.AreEqual(22, Min(queue.Vertices, 0).y, "two lines around the middle");
            Assert.AreEqual(12, Min(queue.Vertices, 2).y);
        }

        [Test]
        public void Load_ReadsBothKindsOfFont()
        {
            using var proportional = BitmapFont.Load(Asset().ToBytes(), library, "again");
            Assert.AreEqual(8, proportional.Measure("iW", 1).x);
            using var grid = BitmapFont.Load(new FontAsset("sheet", new[] { "iW" }).ToBytes(), library, "grid");
            Assert.AreEqual(20, grid.Measure("iW", 1).x);
            Assert.Throws<FlintAssetException>(() => BitmapFont.Load(new byte[40], library, "junk"));
            Assert.Throws<ArgumentNullException>(() => BitmapFont.Load(null, library, "junk"));
        }

        [Test]
        public void Asset_RoundTrips()
        {
            var read = GlyphFontAsset.Load(Asset().ToBytes());
            Assert.AreEqual("sheet", read.Sheet);
            Assert.AreEqual(40, read.SheetWidth);
            Assert.AreEqual(20, read.SheetHeight);
            Assert.AreEqual(20, read.LineHeight);
            Assert.AreEqual(Asset().Glyphs.Count, read.Glyphs.Count);
            for (var i = 0; i < read.Glyphs.Count; i++) Assert.AreEqual(Asset().Glyphs[i], read.Glyphs[i]);
            var bytes = Asset().ToBytes();
            Array.Resize(ref bytes, bytes.Length - 1);
            Assert.Throws<FlintAssetException>(() => GlyphFontAsset.Load(bytes));
        }

        [Test]
        public void Asset_RejectsInvalidData()
        {
            var one = new[] { new FontGlyph('a', 0, 0, 1, 1, 0, 0, 1) };
            Assert.Throws<ArgumentException>(() => new GlyphFontAsset("", 4, 4, 4, one));
            Assert.Throws<ArgumentException>(() => new GlyphFontAsset("s", 0, 4, 4, one));
            Assert.Throws<ArgumentException>(() => new GlyphFontAsset("s", 4, 4, 0, one));
            Assert.Throws<ArgumentException>(() => new GlyphFontAsset("s", 4, 4, 4, null));
            Assert.Throws<ArgumentException>(() => new GlyphFontAsset("s", 4, 4, 4, new FontGlyph[0]));
            Assert.Throws<ArgumentException>(() => new GlyphFontAsset("s", 4, 4, 4, new[] { one[0], one[0] }));
            foreach (var bad in new[]
                     {
                         new FontGlyph('\n', 0, 0, 1, 1, 0, 0, 1), new FontGlyph('a', 4, 0, 1, 1, 0, 0, 1),
                         new FontGlyph('a', 0, -1, 1, 1, 0, 0, 1), new FontGlyph('a', 0, 0, 1, 5, 0, 0, 1),
                         new FontGlyph('a', 0, 0, 1, 1, float.NaN, 0, 1), new FontGlyph('a', 0, 0, 1, 1, 0, 0, -1),
                     })
                Assert.Throws<ArgumentException>(() => new GlyphFontAsset("s", 4, 4, 4, new[] { bad }));
        }

        [Test]
        public void Create_FailsWithoutSideEffects()
        {
            var before = library.Table.Count;
            Assert.Throws<ArgumentNullException>(() => BitmapFont.CreateProportional(null, library, "x"));
            Assert.Throws<ArgumentNullException>(() => BitmapFont.CreateProportional(Asset(), null, "x"));
            Assert.Throws<ArgumentException>(() => BitmapFont.CreateProportional(Asset(), library, ""));
            Assert.Throws<FlintAssetException>(() => BitmapFont.CreateProportional(Asset(), library, "noto"));
            using var empty = new SpriteLibrary();
            Assert.Throws<FlintAssetException>(() => BitmapFont.CreateProportional(Asset(), empty, "x"));
            Assert.AreEqual(before, library.Table.Count);
        }

        [Test]
        public void DrawingAndWrapping_DoNotAllocate()
        {
            library.Add("white", new SpriteInfo { Uv = 1, Size = 1 });
            using var ui = new Ui(font, library, "white");
            long score = 0;
            Action frame = () =>
            {
                stream.Clear();
                font.Draw(stream, "iW g İ", 0, TextStyle.Create(align: TextAlign.Center));
                font.DrawNumber(stream, score += 17, 0, TextStyle.Create());
                font.Measure("iW", 1);
                ui.Begin(new Rect2D(0, 100), new Rect2D(0, 100), default);
                ui.Label(new Rect2D(0, new float2(18, 40)), "WW WW ii", 10);
                ui.End();
            };
            AllocAssert.Zero(frame);
        }
    }
}

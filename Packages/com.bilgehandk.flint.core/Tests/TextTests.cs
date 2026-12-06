using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class TextTests
    {
        private World world;
        private SpriteLibrary library;
        private SpriteStream stream;
        private SpriteRenderQueue queue;
        private BitmapFont font;

        // A 4 x 2 grid of 1 x 2 unit cells on a 4 x 4 unit sheet: "AB0?" over "12 " and an empty cell.
        [SetUp]
        public void SetUp()
        {
            world = new World(1);
            world.Register<Sprite2D>(1);
            world.Register<Position2D>(1);
            library = new SpriteLibrary();
            library.Add("sheet", new SpriteInfo { Uv = new float4(0.5f, 0.25f, 1, 0.75f), Size = 4, Pivot = 0.5f, Page = 3 });
            stream = new SpriteStream(64);
            queue = new SpriteRenderQueue(64);
            font = BitmapFont.Create(new FontAsset("sheet", new[] { "AB0?", "12 " }), library, "mono");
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
        public void Font_CutsGlyphsOutOfTheSheet()
        {
            font.Draw(stream, "B", new float2(10, 20), TextStyle.Create());
            var v = Quads();
            Assert.AreEqual(1, queue.QuadCount);
            Assert.AreEqual(new float2(10, 20), Min(v, 0), "the position is the lower left corner of the line");
            Assert.AreEqual(new float2(11, 22), Max(v, 0));
            // Second column of the upper row of the sheet's rectangle.
            Assert.AreEqual(new float2(0.625f, 0.5f), v[0].Uv);
            Assert.AreEqual(new float2(0.75f, 0.75f), v[2].Uv);
            Assert.AreEqual(3, queue.Batch(0).Page);
            Assert.AreEqual(2, font.LineHeight);
        }

        [Test]
        public void Draw_AdvancesPerCharacter_AndSkipsSpaces()
        {
            var end = font.Draw(stream, "A 1", 0, TextStyle.Create());
            var v = Quads();
            Assert.AreEqual(2, queue.QuadCount);
            Assert.AreEqual(new float2(2, 0), Min(v, 1));
            Assert.AreEqual(new float2(3, 0), end);
        }

        [Test]
        public void Draw_AppliesScaleColorAndLayer()
        {
            font.Draw(stream, "AB", 0, TextStyle.Create(layer: 7, scale: 3, color: 0xFF00FF00));
            var v = Quads();
            Assert.AreEqual(new float2(3, 0), Min(v, 1));
            Assert.AreEqual(new float2(6, 6), Max(v, 1));
            Assert.AreEqual(0xFF00FF00, v[0].Color);
        }

        [Test]
        public void Draw_Lines_GoDownwards()
        {
            font.Draw(stream, "A\nB", new float2(1, 1), TextStyle.Create());
            var v = Quads();
            Assert.AreEqual(new float2(1, 1), Min(v, 0));
            Assert.AreEqual(new float2(1, -1), Min(v, 1));
        }

        [TestCase(TextAlign.Left, 0f, 0f)]
        [TestCase(TextAlign.Center, -1.5f, -0.5f)]
        [TestCase(TextAlign.Right, -3f, -1f)]
        public void Draw_AlignsEveryLine(TextAlign align, float first, float second)
        {
            font.Draw(stream, "AAA\nB", 0, TextStyle.Create(align: align));
            var v = Quads();
            Assert.AreEqual(first, Min(v, 0).x);
            Assert.AreEqual(second, Min(v, 3).x);
        }

        [Test]
        public void Measure_ReturnsTheWidestLineAndAllLines()
        {
            Assert.AreEqual(new float2(3, 4), font.Measure("AAA\nB", 1));
            Assert.AreEqual(new float2(4, 4), font.Measure("AB", 2));
            Assert.AreEqual(new float2(0, 2), font.Measure("", 1));
        }

        [Test]
        public void MissingCharacters_FallBackToUpperCaseThenQuestionMarkThenSpace()
        {
            font.Draw(stream, "a~", 0, TextStyle.Create());
            var v = Quads();
            Assert.AreEqual(new float2(0.5f, 0.5f), v[0].Uv, "a is drawn as A");
            Assert.AreEqual(new float2(0.875f, 0.5f), v[4].Uv, "~ is drawn as ?");

            using var bare = BitmapFont.Create(new FontAsset("sheet", new[] { "AB01", "2345" }), library, "bare");
            stream.Clear();
            var end = bare.Draw(stream, "~A", 0, TextStyle.Create());
            Assert.AreEqual(1, stream.Count);
            Assert.AreEqual(2, end.x);
        }

        [Test]
        public void AdvanceAndLineHeight_AreFractionsOfACell()
        {
            using var tight = BitmapFont.Create(new FontAsset("sheet", new[] { "AB01", "2345" }, advance: 0.5f, lineHeight: 1.5f), library, "tight");
            Assert.AreEqual(new float2(1, 6), tight.Measure("AB\nA", 1));
        }

        [TestCase(0L, "0")]
        [TestCase(12L, "12")]
        [TestCase(-201L, "?201")]
        [TestCase(long.MinValue, "?9223372036854775808")]
        public void DrawNumber_MatchesDrawingItsText(long value, string expected)
        {
            // The test font has no '-', so the sign shows as its fallback glyph in both.
            var text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var endText = font.Draw(stream, text, 5, TextStyle.Create(align: TextAlign.Right));
            var count = stream.Count;
            var textQuads = new float2[count];
            var v = Quads();
            for (var i = 0; i < count; i++) textQuads[i] = Min(v, i);
            stream.Clear();
            var end = font.DrawNumber(stream, value, 5, TextStyle.Create(align: TextAlign.Right));
            Assert.AreEqual(endText, end);
            Assert.AreEqual(count, stream.Count);
            v = Quads();
            for (var i = 0; i < count; i++) Assert.AreEqual(textQuads[i], Min(v, i));
            Assert.AreEqual(expected.Length, text.Length);
        }

        [Test]
        public void DrawingTextAndNumbers_DoesNotAllocate()
        {
            long score = 0;
            Action frame = () =>
            {
                stream.Clear();
                font.Draw(stream, "AB 12", 0, TextStyle.Create(align: TextAlign.Center));
                font.DrawNumber(stream, score += 17, 0, TextStyle.Create());
                font.Measure("AB", 1);
            };
            AllocAssert.Zero(frame);
            Assert.AreEqual(0, stream.GrowthCount);
        }

        [Test]
        public void Create_FailsWithoutSideEffects()
        {
            var before = library.Table.Count;
            Assert.Throws<FlintAssetException>(() => BitmapFont.Create(new FontAsset("nothing", new[] { "A" }), library, "x"));
            Assert.Throws<FlintAssetException>(() => BitmapFont.Create(new FontAsset("sheet", new[] { "A" }), library, "mono"));
            Assert.Throws<ArgumentException>(() => BitmapFont.Create(new FontAsset("sheet", new[] { "A" }), library, ""));
            Assert.Throws<ArgumentNullException>(() => BitmapFont.Create(null, library, "y"));
            Assert.Throws<ArgumentNullException>(() => BitmapFont.Create(new FontAsset("sheet", new[] { "A" }), null, "y"));
            Assert.AreEqual(before, library.Table.Count);
        }

        [Test]
        public void FontAsset_RejectsInvalidData()
        {
            Assert.Throws<ArgumentException>(() => new FontAsset("", new[] { "A" }));
            Assert.Throws<ArgumentException>(() => new FontAsset("s", null));
            Assert.Throws<ArgumentException>(() => new FontAsset("s", new string[0]));
            Assert.Throws<ArgumentException>(() => new FontAsset("s", new[] { "", "" }));
            Assert.Throws<ArgumentException>(() => new FontAsset("s", new[] { "AB", "A" }), "the same character twice");
            Assert.Throws<ArgumentException>(() => new FontAsset("s", new[] { "A\n" }));
            Assert.Throws<ArgumentException>(() => new FontAsset("s", new[] { "A" }, advance: 0));
            Assert.Throws<ArgumentException>(() => new FontAsset("s", new[] { "A" }, lineHeight: float.NaN));
        }

        [Test]
        public void Disposed_Throws_AndDisposingTwiceIsFine()
        {
            var disposed = BitmapFont.Create(new FontAsset("sheet", new[] { "A" }), library, "gone");
            disposed.Dispose();
            disposed.Dispose();
            Assert.Throws<ObjectDisposedException>(() => disposed.Draw(stream, "A", 0, TextStyle.Create()));
            Assert.Throws<ObjectDisposedException>(() => disposed.Measure("A", 1));
            Assert.Throws<ArgumentNullException>(() => font.Draw(null, "A", 0, TextStyle.Create()));
        }
    }
}

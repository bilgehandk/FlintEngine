using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class SpritePartTests
    {
        private static readonly Rect2D View = new Rect2D(-100, 100);
        private SpriteLibrary library;
        private SpriteStream stream;
        private SpriteRenderQueue queue;
        private World world;
        private SpriteId box;

        [SetUp]
        public void SetUp()
        {
            library = new SpriteLibrary();
            // 4 x 2 world units around its center, on the right half of the texture.
            box = library.Add("box", new SpriteInfo { Uv = new float4(0.5f, 0, 1, 1), Size = new float2(4, 2), Pivot = 0.5f });
            stream = new SpriteStream(64);
            world = new World(1);
            world.Register<Sprite2D>(1);
            world.Register<Position2D>(1);
            queue = new SpriteRenderQueue(128);
        }

        [TearDown]
        public void TearDown()
        {
            queue.Dispose();
            world.Dispose();
            stream.Dispose();
            library.Dispose();
        }

        private Sprite2D Box(float2 scale) => new Sprite2D { Sprite = box, Color = uint.MaxValue, Scale = scale };

        private SpriteVertex* Prepare()
        {
            queue.Prepare(world.Store<Sprite2D>(), world.Store<Position2D>(), library.Table, View, stream);
            return queue.Vertices;
        }

        private void AssertQuad(int quad, float2 min, float2 max, float2 uvMin, float2 uvMax)
        {
            var v = Prepare() + quad * 4;
            Assert.AreEqual(min.x, v[0].Position.x, 1e-5f, "left");
            Assert.AreEqual(min.y, v[0].Position.y, 1e-5f, "bottom");
            Assert.AreEqual(max.x, v[2].Position.x, 1e-5f, "right");
            Assert.AreEqual(max.y, v[2].Position.y, 1e-5f, "top");
            Assert.AreEqual(uvMin.x, v[0].Uv.x, 1e-5f, "u min");
            Assert.AreEqual(uvMin.y, v[0].Uv.y, 1e-5f, "v min");
            Assert.AreEqual(uvMax.x, v[2].Uv.x, 1e-5f, "u max");
            Assert.AreEqual(uvMax.y, v[2].Uv.y, 1e-5f, "v max");
        }

        [Test]
        public void AddPart_DrawsThatPartWhereItWouldLie()
        {
            stream.AddPart(Box(1), new float2(10, 0), new float4(0.25f, 0.5f, 0.75f, 1));
            AssertQuad(0, new float2(9, 0), new float2(11, 1), new float2(0.625f, 0.5f), new float2(0.875f, 1));
        }

        [Test]
        public void AddPart_IgnoresAnEmptyPart()
        {
            stream.AddPart(Box(1), 0, new float4(0.5f, 0, 0.5f, 1));
            stream.AddPart(Box(1), 0, new float4(0, 1, 1, 0));
            Assert.AreEqual(0, stream.Count);
        }

        [Test]
        public void Clip_TrimsWhatSticksOut_DropsWhatIsOutside_AndLeavesEarlierSprites()
        {
            stream.Add(Box(1), new float2(50, 0));
            var from = stream.Count;
            stream.Add(Box(1), 0);
            stream.Add(Box(1), new float2(30, 0));
            stream.Add(Box(1), new float2(1, 0.5f));
            stream.Clip(from, new Rect2D(new float2(-1, -5), new float2(2, 5)), library.Table);
            Assert.AreEqual(3, stream.Count);
            AssertQuad(0, new float2(48, -1), new float2(52, 1), new float2(0.5f, 0), new float2(1, 1));
            AssertQuad(1, new float2(-1, -1), new float2(2, 1), new float2(0.625f, 0), new float2(1, 1));
            AssertQuad(2, new float2(-1, -0.5f), new float2(2, 1.5f), new float2(0.5f, 0), new float2(0.875f, 1));
        }

        [Test]
        public void Clip_Twice_KeepsWhatBothAllow()
        {
            stream.Add(Box(1), 0);
            stream.Clip(0, new Rect2D(new float2(-1, -5), new float2(5, 5)), library.Table);
            stream.Clip(0, new Rect2D(new float2(-5, -5), new float2(1, 0)), library.Table);
            AssertQuad(0, new float2(-1, -1), new float2(1, 0), new float2(0.625f, 0), new float2(0.875f, 0.5f));
        }

        [Test]
        public void Clip_FollowsAMirroredSprite()
        {
            stream.Add(Box(new float2(-1, 1)), 0);
            // The right side of what is seen is the left side of the picture.
            stream.Clip(0, new Rect2D(new float2(1, -5), new float2(5, 5)), library.Table);
            var v = Prepare();
            Assert.AreEqual(2, math.max(v[0].Position.x, v[2].Position.x) - 0, 1e-5f);
            Assert.AreEqual(1, math.min(v[0].Position.x, v[2].Position.x), 1e-5f);
            Assert.AreEqual(0.5f, math.min(v[0].Uv.x, v[2].Uv.x), 1e-5f);
            Assert.AreEqual(0.625f, math.max(v[0].Uv.x, v[2].Uv.x), 1e-5f);
        }

        [Test]
        public void Clip_CannotCutATurnedSprite_ButDropsItWhenItsCenterIsOutside()
        {
            var turned = Box(1);
            turned.Rotation = 0.5f;
            stream.Add(turned, 0);
            stream.Add(turned, new float2(30, 0));
            stream.Clip(0, new Rect2D(-1, 1), library.Table);
            Assert.AreEqual(1, stream.Count);
        }

        [Test]
        public void NineSlice_KeepsTheCornersAndStretchesTheRest()
        {
            var slice = NineSlice.Create(library, "box", 0.5f);
            slice.Draw(stream, new Rect2D(new float2(0, 0), new float2(20, 10)), 2, uint.MaxValue, 0);
            Assert.AreEqual(9, stream.Count);
            // Rows from the bottom, each from the left: the corner is half a unit of the picture, drawn twice as large.
            AssertQuad(0, new float2(0, 0), new float2(1, 1), new float2(0.5f, 0), new float2(0.5625f, 0.25f));
            AssertQuad(4, new float2(1, 1), new float2(19, 9), new float2(0.5625f, 0.25f), new float2(0.9375f, 0.75f));
            AssertQuad(8, new float2(19, 9), new float2(20, 10), new float2(0.9375f, 0.75f), new float2(1, 1));
        }

        [Test]
        public void NineSlice_InASmallRectangle_ShrinksTheCorners()
        {
            var slice = NineSlice.Create(library, "box", 0.5f);
            slice.Draw(stream, new Rect2D(new float2(0, 0), new float2(1, 4)), 2, uint.MaxValue, 0);
            // No middle column is left.
            Assert.AreEqual(6, stream.Count);
            // Each direction shrinks on its own, as in uGUI.
            AssertQuad(0, new float2(0, 0), new float2(0.5f, 1), new float2(0.5f, 0), new float2(0.5625f, 0.25f));
        }

        [Test]
        public void NineSlice_TakesFourBorders()
        {
            var slice = NineSlice.Create(library, "box", new float4(1, 0.5f, 0, 0));
            slice.Draw(stream, new Rect2D(new float2(0, 0), new float2(10, 4)), 1, uint.MaxValue, 0);
            // No right column and no top row.
            Assert.AreEqual(4, stream.Count);
            AssertQuad(0, new float2(0, 0), new float2(1, 0.5f), new float2(0.5f, 0), new float2(0.625f, 0.25f));
            AssertQuad(3, new float2(1, 0.5f), new float2(10, 4), new float2(0.625f, 0.25f), new float2(1, 1));
        }

        [Test]
        public void NineSlice_RefusesBordersThatDoNotFit()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => NineSlice.Create(library, "box", 1.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => NineSlice.Create(library, "box", -0.1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => NineSlice.Create(library, "box", new float4(3, 0, 2, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => NineSlice.Create(library, "box", float.NaN));
            Assert.Throws<FlintAssetException>(() => NineSlice.Create(library, "ghost", 0));
        }

        [Test]
        public void PartsAndNineSlices_AllocateNothing()
        {
            var slice = NineSlice.Create(library, "box", 0.5f);
            var table = library.Table;
            Action step = () =>
            {
                stream.Clear();
                slice.Draw(stream, new Rect2D(0, 30), 1, uint.MaxValue, 0);
                stream.Add(Box(1), 0);
                stream.Clip(0, new Rect2D(-1, 12), table);
                Prepare();
            };
            AllocAssert.Zero(step, 100);
            Assert.AreEqual(0, stream.GrowthCount);
        }
    }
}

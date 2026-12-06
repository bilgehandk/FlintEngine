using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class SpriteStreamTests
    {
        private World world;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private SpriteTable table;
        private SpriteRenderQueue queue;
        private SpriteStream stream;
        private SpriteId square, other;

        [SetUp]
        public void SetUp()
        {
            world = new World(64);
            sprites = world.Register<Sprite2D>(64);
            positions = world.Register<Position2D>(64);
            previous = world.Register<PreviousPosition2D>(64);
            table = new SpriteTable(2);
            square = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            other = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f, Page = 1 });
            queue = new SpriteRenderQueue(4);
            stream = new SpriteStream(16);
        }

        [TearDown]
        public void TearDown()
        {
            stream.Dispose();
            queue.Dispose();
            table.Dispose();
            world.Dispose();
        }

        private static Sprite2D Quad(SpriteId id, uint color, short layer = 0, SpriteFlags flags = SpriteFlags.None) =>
            new Sprite2D { Sprite = id, Color = color, Scale = 1, Layer = layer, Flags = flags };

        private void Component(float2 position, Sprite2D sprite)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position2D { Value = position });
            sprites.Add(e, sprite);
        }

        private uint Color(int quad) => queue.Vertices[quad * 4].Color;
        private float2 Center(int quad) => (queue.Vertices[quad * 4].Position.xy + queue.Vertices[quad * 4 + 2].Position.xy) * 0.5f;
        private void Prepare() => queue.Prepare(sprites, positions, table, new Rect2D(-100, 100), stream);

        [Test]
        public void Streamed_SpritesAreDrawnWithoutEntities()
        {
            stream.Add(Quad(square, 7), new float2(3, 4));
            Assert.AreEqual(1, stream.Count);
            Prepare();
            Assert.AreEqual(1, queue.QuadCount);
            Assert.AreEqual(new float2(3, 4), Center(0));
            Assert.AreEqual(7u, Color(0));
            Assert.AreEqual(0, world.EntityCount);
        }

        [Test]
        public void Streamed_SpritesSortByLayer_AndFollowComponentsOfTheSameLayer()
        {
            stream.Add(Quad(square, 1, layer: -1), 0);
            stream.Add(Quad(square, 2), 0);
            Component(0, Quad(square, 3));
            Component(0, Quad(square, 4, layer: 1));
            stream.Add(Quad(square, 5), 0);
            Prepare();
            CollectionAssert.AreEqual(new uint[] { 1, 3, 2, 5, 4 }, new[] { Color(0), Color(1), Color(2), Color(3), Color(4) });
        }

        [Test]
        public void Streamed_SpritesJoinTheYSort()
        {
            Component(new float2(0, 1), Quad(square, 1, flags: SpriteFlags.YSort));
            stream.Add(Quad(square, 2, flags: SpriteFlags.YSort), new float2(0, 2));
            stream.Add(Quad(square, 3, flags: SpriteFlags.YSort), new float2(0, 0));
            Prepare();
            CollectionAssert.AreEqual(new uint[] { 2, 1, 3 }, new[] { Color(0), Color(1), Color(2) });
        }

        [Test]
        public void Streamed_SpritesAreCulled_AndUnknownOnesSkipped()
        {
            stream.Add(Quad(square, 1), 500);
            stream.Add(Quad(default, 2), 0);
            stream.Add(Quad(square, 3), 0);
            Prepare();
            Assert.AreEqual(1, queue.QuadCount);
            Assert.AreEqual(3u, Color(0));
        }

        [Test]
        public void Streamed_SpritesSplitBatchesByPage()
        {
            Component(0, Quad(square, 1));
            stream.Add(Quad(other, 2), 0);
            Prepare();
            Assert.AreEqual(2, queue.BatchCount);
            Assert.AreEqual(1, queue.Batch(1).Page);
        }

        [Test]
        public void Prepare_WithInterpolationAndStream_DoesBoth()
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position2D { Value = new float2(10, 0) });
            previous.Add(e, new PreviousPosition2D { Value = 0 });
            sprites.Add(e, Quad(square, 1));
            stream.Add(Quad(square, 2), new float2(1, 1));
            queue.Prepare(sprites, positions, table, new Rect2D(-100, 100), previous, 0.5f, stream);
            Assert.AreEqual(new float2(5, 0), Center(0));
            Assert.AreEqual(new float2(1, 1), Center(1), "streamed sprites are not interpolated");
        }

        [Test]
        public void Prepare_RequiresTheStream()
        {
            Assert.Throws<ArgumentNullException>(() => queue.Prepare(sprites, positions, table, new Rect2D(-1, 1), (SpriteStream)null));
            Assert.Throws<ArgumentNullException>(() =>
                queue.Prepare(sprites, positions, table, new Rect2D(-1, 1), previous, 0.5f, null));
        }

        [Test]
        public void Table_GivesTheDefinitionOfAHandle()
        {
            Assert.AreEqual(1, table.Info(other).Page);
            Assert.Throws<ArgumentOutOfRangeException>(() => table.Info(default));
            var gone = new SpriteTable(1);
            gone.Dispose();
            Assert.Throws<ObjectDisposedException>(() => gone.Info(square));
        }

        [Test]
        public void Clear_EmptiesTheStream_AndTheQueueKeepsItsLastResult()
        {
            stream.Add(Quad(square, 1), 0);
            Prepare();
            stream.Clear();
            Assert.AreEqual(0, stream.Count);
            Assert.AreEqual(1, queue.QuadCount);
            Prepare();
            Assert.AreEqual(0, queue.QuadCount);
        }

        [Test]
        public void StreamAndQueue_GrowWhenNeeded_ThenStopAllocating()
        {
            for (var i = 0; i < 100; i++) stream.Add(Quad(square, (uint)i), 0);
            Prepare();
            Assert.AreEqual(100, queue.QuadCount);
            Assert.Greater(stream.GrowthCount, 0);
            Assert.Greater(queue.GrowthCount, 0);
            var grown = (stream.GrowthCount, queue.GrowthCount);
            Action frame = () =>
            {
                stream.Clear();
                for (var i = 0; i < 100; i++) stream.Add(Quad(square, 1), 0);
                Prepare();
            };
            AllocAssert.Zero(frame);
            Assert.AreEqual(grown, (stream.GrowthCount, queue.GrowthCount));
        }

        [Test]
        public void Disposed_Throws_AndDisposingTwiceIsFine()
        {
            var disposed = new SpriteStream(1);
            disposed.Dispose();
            disposed.Dispose();
            Assert.AreEqual(0, disposed.Count);
            Assert.Throws<ObjectDisposedException>(() => disposed.Add(default, 0));
            Assert.Throws<ObjectDisposedException>(() => disposed.Clear());
            Assert.Throws<ObjectDisposedException>(() => queue.Prepare(sprites, positions, table, new Rect2D(-1, 1), disposed));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SpriteStream(-1));
        }
    }
}

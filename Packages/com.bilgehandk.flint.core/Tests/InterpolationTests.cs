using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class InterpolationTests
    {
        private World world;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private SpriteTable table;
        private SpriteRenderQueue queue;
        private SpriteId square;

        [SetUp]
        public void SetUp()
        {
            world = new World(128);
            sprites = world.Register<Sprite2D>(128);
            positions = world.Register<Position2D>(128);
            previous = world.Register<PreviousPosition2D>(128);
            table = new SpriteTable(1);
            queue = new SpriteRenderQueue(128);
            square = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
        }

        [TearDown]
        public void TearDown()
        {
            queue.Dispose();
            table.Dispose();
            world.Dispose();
        }

        private Entity Spawn(float2 current, float2? before = null, SpriteFlags flags = SpriteFlags.None, uint color = 1)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position2D { Value = current });
            if (before.HasValue) previous.Add(e, new PreviousPosition2D { Value = before.Value });
            sprites.Add(e, new Sprite2D { Sprite = square, Color = color, Scale = 1, Flags = flags });
            return e;
        }

        // Center of the quad at draw position `quad`.
        private float2 Center(int quad) => (queue.Vertices[quad * 4].Position.xy + queue.Vertices[quad * 4 + 2].Position.xy) * 0.5f;

        private void Prepare(float alpha) => queue.Prepare(sprites, positions, table, new Rect2D(-100, 100), previous, alpha);

        [Test]
        public void SnapshotPositions_CopiesOnlyEntitiesThatHaveBothComponents()
        {
            var both = Spawn(new float2(3, 4), float2.zero);
            var positionOnly = Spawn(new float2(5, 6));
            var snapshotOnly = world.CreateEntity();
            previous.Add(snapshotOnly, new PreviousPosition2D { Value = 9 });

            new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();

            Assert.AreEqual(new float2(3, 4), previous.Get(both).Value);
            Assert.AreEqual(new float2(9, 9), previous.Get(snapshotOnly).Value);
            Assert.IsFalse(previous.Has(positionOnly));
        }

        [TestCase(0f, 0f)]
        [TestCase(0.25f, 0.25f)]
        [TestCase(1f, 1f)]
        [TestCase(-3f, 0f)]
        [TestCase(7f, 1f)]
        [TestCase(float.NaN, 1f)]
        public void Prepare_Interpolated_DrawsBetweenPreviousAndCurrent(float alpha, float effective)
        {
            Spawn(new float2(8, -4), new float2(0, 4));
            Prepare(alpha);
            Assert.AreEqual(1, queue.QuadCount);
            var expected = math.lerp(new float2(0, 4), new float2(8, -4), effective);
            Assert.AreEqual(expected.x, Center(0).x, 1e-5f);
            Assert.AreEqual(expected.y, Center(0).y, 1e-5f);
        }

        [Test]
        public void Prepare_Interpolated_UsesTheCurrentPositionWithoutASnapshot()
        {
            Spawn(new float2(2, 3));
            Prepare(0.5f);
            Assert.AreEqual(new float2(2, 3), Center(0));
        }

        [Test]
        public void Prepare_Interpolated_CullsByTheDrawnPosition()
        {
            Spawn(new float2(20, 0), new float2(0, 0));
            queue.Prepare(sprites, positions, table, new Rect2D(-5, 5), previous, 0.1f);
            Assert.AreEqual(1, queue.QuadCount, "drawn at x = 2");
            queue.Prepare(sprites, positions, table, new Rect2D(-5, 5), previous, 0.9f);
            Assert.AreEqual(0, queue.QuadCount, "drawn at x = 18");
        }

        [Test]
        public void Prepare_Interpolated_SortsByTheDrawnHeight()
        {
            // Moves from the top to the bottom, past a sprite resting at y = 0.
            Spawn(new float2(0, -10), new float2(0, 10), SpriteFlags.YSort, color: 1);
            Spawn(float2.zero, null, SpriteFlags.YSort, color: 2);
            Prepare(0.25f);
            Assert.AreEqual(1u, queue.Vertices[0].Color, "still higher, so drawn first");
            Prepare(0.75f);
            Assert.AreEqual(2u, queue.Vertices[0].Color, "now lower, so drawn last");
        }

        [Test]
        public void Prepare_Interpolated_MatchesAPlainPrepareOfTheLerpedPositions(
            [Values(1, 2, 3, 4)] int seed, [Values(0f, 0.37f, 0.999f)] float alpha)
        {
            var random = new FlintRandom((ulong)seed);
            using var oracleWorld = new World(128);
            var oracleSprites = oracleWorld.Register<Sprite2D>(128);
            var oraclePositions = oracleWorld.Register<Position2D>(128);
            using var oracleQueue = new SpriteRenderQueue(128);

            for (var i = 0; i < 100; i++)
            {
                var current = new float2(random.NextFloat(-120, 120), random.NextFloat(-120, 120));
                float2? before = random.NextInt(0, 4) == 0 ? (float2?)null : current + new float2(random.NextFloat(-5, 5), random.NextFloat(-5, 5));
                var flags = random.NextInt(0, 2) == 0 ? SpriteFlags.None : SpriteFlags.YSort;
                Spawn(current, before, flags, (uint)i);

                var e = oracleWorld.CreateEntity();
                oraclePositions.Add(e, new Position2D { Value = before.HasValue ? math.lerp(before.Value, current, alpha) : current });
                oracleSprites.Add(e, new Sprite2D { Sprite = square, Color = (uint)i, Scale = 1, Flags = flags });
            }

            var view = new Rect2D(-100, 100);
            queue.Prepare(sprites, positions, table, view, previous, alpha);
            oracleQueue.Prepare(oracleSprites, oraclePositions, table, view);

            Assert.AreEqual(oracleQueue.QuadCount, queue.QuadCount, $"seed {seed}");
            for (var v = 0; v < queue.QuadCount * 4; v++)
            {
                Assert.AreEqual(oracleQueue.Vertices[v].Color, queue.Vertices[v].Color, $"seed {seed} vertex {v}");
                Assert.AreEqual(oracleQueue.Vertices[v].Position.x, queue.Vertices[v].Position.x, 1e-4f, $"seed {seed} vertex {v}");
                Assert.AreEqual(oracleQueue.Vertices[v].Position.y, queue.Vertices[v].Position.y, 1e-4f, $"seed {seed} vertex {v}");
            }
        }

        [Test]
        public void Prepare_WithoutInterpolationArguments_IgnoresSnapshots()
        {
            Spawn(new float2(8, 0), float2.zero);
            queue.Prepare(sprites, positions, table, new Rect2D(-100, 100));
            Assert.AreEqual(new float2(8, 0), Center(0));
        }

        [Test]
        public void Prepare_Interpolated_DoesNotAllocate()
        {
            Spawn(new float2(1, 1), float2.zero);
            Action frame = () =>
            {
                new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();
                Prepare(0.5f);
            };
            AllocAssert.Zero(frame);
        }

        [Test]
        public void Prepare_Interpolated_RejectsAMissingStore()
        {
            Assert.Throws<ArgumentNullException>(() => queue.Prepare(sprites, positions, table, new Rect2D(-1, 1), null, 0));
        }
    }
}

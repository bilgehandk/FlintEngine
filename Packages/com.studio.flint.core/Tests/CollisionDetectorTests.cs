using System;
using System.Collections.Generic;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class CollisionDetectorTests
    {
        private World world;
        private ComponentStore<Position2D> positions;
        private ComponentStore<Collider2D> colliders;
        private CollisionDetector detector;

        [SetUp]
        public void SetUp()
        {
            world = new World(2048);
            positions = world.Register<Position2D>(2048);
            colliders = world.Register<Collider2D>(2048);
            detector = new CollisionDetector(2048, 4096);
        }

        [TearDown]
        public void TearDown()
        {
            detector.Dispose();
            world.Dispose();
        }

        private Entity Spawn(float2 position, Collider2D collider)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position2D { Value = position });
            colliders.Add(e, collider);
            return e;
        }

        private void Detect() => detector.Detect(colliders.View(), positions.View());

        private static Collider2D Box(float half) => Collider2D.Box(half);

        private void Scatter(uint seed, int count, float area, float minHalf, float maxHalf, bool layered = false)
        {
            var random = new FlintRandom(seed);
            for (var i = 0; i < count; i++)
            {
                var half = new float2(random.NextFloat(minHalf, maxHalf), random.NextFloat(minHalf, maxHalf));
                var layers = layered ? 1u << random.NextInt(0, 3) : 1u;
                var mask = layered ? (uint)random.NextInt(0, 8) : uint.MaxValue;
                var collider = random.NextInt(0, 2) == 0
                    ? Collider2D.Box(half, layers, mask)
                    : Collider2D.Circle(half.x, layers, mask);
                Spawn(new float2(random.NextFloat(-area, area), random.NextFloat(-area, area)), collider);
            }
        }

        // Every pair of the collider store, tested one by one.
        private HashSet<(Entity, Entity)> BruteForce()
        {
            var expected = new HashSet<(Entity, Entity)>();
            for (var i = 0; i < colliders.Count; i++)
            for (var j = i + 1; j < colliders.Count; j++)
            {
                var a = colliders.EntityAt(i);
                var b = colliders.EntityAt(j);
                if (!positions.TryGet(a, out var pa) || !positions.TryGet(b, out var pb)) continue;
                var ca = colliders.Get(a);
                var cb = colliders.Get(b);
                if (ca.CanCollide(cb) && Overlap2D.Test(ca, pa.Value, cb, pb.Value, out _, out _)) expected.Add((a, b));
            }

            return expected;
        }

        private void AssertMatchesBruteForce()
        {
            Detect();
            var expected = BruteForce();
            var found = new HashSet<(Entity, Entity)>();
            for (var i = 0; i < detector.Count; i++)
            {
                var c = detector[i];
                Assert.IsTrue(found.Add((c.A, c.B)), $"pair {c.A} {c.B} reported twice");
                Overlap2D.Test(colliders.Get(c.A), positions.Get(c.A).Value, colliders.Get(c.B), positions.Get(c.B).Value,
                    out var normal, out var depth);
                // The detector runs in Burst and this oracle in Mono, whose float rounding differs in the last bits.
                Assert.AreEqual(0, math.distance(normal, c.Normal), 1e-5f);
                Assert.AreEqual(depth, c.Depth, 1e-5f);
            }

            CollectionAssert.AreEquivalent(expected, found);
        }

        [Test]
        public void Detect_TwoOverlappingBodies_ReportsOneContactInStoreOrder()
        {
            var first = Spawn(0, Box(1));
            var second = Spawn(new float2(1.5f, 0), Box(1));
            Spawn(new float2(10, 0), Box(1));
            Detect();
            Assert.AreEqual(1, detector.Count);
            Assert.AreEqual(first, detector[0].A);
            Assert.AreEqual(second, detector[0].B);
            Assert.AreEqual(new float2(1, 0), detector[0].Normal);
            Assert.AreEqual(0.5f, detector[0].Depth, 1e-6f);
        }

        [Test]
        public void Detect_EmptyAndSingle_ReportNothing()
        {
            Detect();
            Assert.AreEqual(0, detector.Count);
            Spawn(0, Box(1));
            Detect();
            Assert.AreEqual(0, detector.Count);
        }

        [Test]
        public void Detect_ReplacesThePreviousContacts()
        {
            var a = Spawn(0, Box(1));
            Spawn(0, Box(1));
            Detect();
            Assert.AreEqual(1, detector.Count);
            positions.Set(a, new Position2D { Value = 50 });
            Detect();
            Assert.AreEqual(0, detector.Count);
        }

        [Test]
        public void Indexer_OutsideTheContacts_Throws()
        {
            Detect();
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = detector[0]);
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = detector[-1]);
        }

        [Test]
        public void Detect_SkipsBodiesWithoutAPositionOrAValidShape()
        {
            Spawn(0, Box(1));
            var positionless = world.CreateEntity();
            colliders.Add(positionless, Box(1));
            Spawn(0, Box(0));
            Spawn(new float2(float.NaN, 0), Box(1));
            Spawn(0, default);
            Spawn(0, Collider2D.Box(1, layers: 0));
            Detect();
            Assert.AreEqual(0, detector.Count);
        }

        [TestCase(1u, 40, 6f, 0.1f, 1f)]
        [TestCase(2u, 400, 12f, 0.2f, 0.6f)]
        [TestCase(3u, 400, 200f, 0.5f, 3f)]
        [TestCase(4u, 200, 5f, 0.01f, 4f)]
        [TestCase(5u, 300, 0.5f, 0.05f, 0.1f)]
        public void Detect_MatchesBruteForce(uint seed, int count, float area, float minHalf, float maxHalf)
        {
            Scatter(seed, count, area, minHalf, maxHalf);
            AssertMatchesBruteForce();
            Assert.Greater(detector.Count, 0);
        }

        [Test]
        public void Detect_MatchesBruteForce_WithLayersAndMasks()
        {
            Scatter(6, 500, 10, 0.2f, 0.8f, layered: true);
            AssertMatchesBruteForce();
            Assert.Greater(detector.Count, 0);
        }

        // Giant bodies take the path that does not use the grid.
        [Test]
        public void Detect_MatchesBruteForce_WithGiantsAmongSmallBodies()
        {
            Scatter(7, 300, 30, 0.1f, 0.4f);
            Spawn(0, Box(500));
            Spawn(new float2(3, 3), Collider2D.Circle(25));
            Scatter(8, 100, 30, 0.1f, 0.4f);
            Spawn(new float2(-5, 0), Collider2D.Box(new float2(60, 0.5f)));
            AssertMatchesBruteForce();
            Assert.Greater(detector.Count, 300);
        }

        [TestCase(0.05f)]
        [TestCase(1f)]
        [TestCase(1000f)]
        public void Detect_ResultDoesNotDependOnTheCellSize(float cellSize)
        {
            detector.Dispose();
            detector = new CollisionDetector(2048, 4096, cellSize);
            Scatter(9, 300, 8, 0.1f, 0.7f);
            AssertMatchesBruteForce();
            Assert.AreEqual(cellSize, detector.CellSize);
        }

        [Test]
        public void CellSize_ByDefault_IsTwiceTheAverageBodyExtent()
        {
            Spawn(0, Box(0.5f));
            Spawn(10, Collider2D.Box(new float2(1.5f, 0.1f)));
            Detect();
            Assert.AreEqual(4, detector.CellSize, 1e-5f);
        }

        [Test]
        public void Detect_FarFromTheOrigin_AndOnNegativeCells_MatchesBruteForce()
        {
            var random = new FlintRandom(10);
            foreach (var center in new[] { new float2(-1000, -1000), new float2(5000, -3), float2.zero, new float2(1e12f, 1e12f) })
                for (var i = 0; i < 60; i++)
                    Spawn(center + new float2(random.NextFloat(-3, 3), random.NextFloat(-3, 3)), Box(0.5f));
            AssertMatchesBruteForce();
        }

        [Test]
        public void Detect_ContactsAreOrderedByTheFirstBody()
        {
            Scatter(12, 300, 8, 0.2f, 0.8f);
            Detect();
            var order = new Dictionary<Entity, int>();
            for (var i = 0; i < colliders.Count; i++) order[colliders.EntityAt(i)] = i;
            for (var i = 0; i < detector.Count; i++)
            {
                Assert.Less(order[detector[i].A], order[detector[i].B]);
                if (i > 0) Assert.LessOrEqual(order[detector[i - 1].A], order[detector[i].A]);
            }
        }

        [Test]
        public void Detect_SameWorld_GivesTheSameContactsInTheSameOrder()
        {
            Scatter(13, 400, 9, 0.2f, 0.8f);
            Detect();
            using var other = new CollisionDetector(16, 16);
            other.Detect(colliders.View(), positions.View());
            Assert.AreEqual(detector.Count, other.Count);
            for (var i = 0; i < detector.Count; i++) Assert.AreEqual(detector[i], other[i]);
        }

        [Test]
        public void Detect_GrowsBeyondItsCapacity_AndCountsIt()
        {
            detector.Dispose();
            detector = new CollisionDetector(1, 1);
            Scatter(14, 100, 1, 0.5f, 1);
            AssertMatchesBruteForce();
            Assert.Greater(detector.GrowthCount, 0);
            var grown = detector.GrowthCount;
            Detect();
            Assert.AreEqual(grown, detector.GrowthCount, "the second step reuses the grown buffers");
        }

        [Test]
        public void Detect_WithEnoughCapacity_NeitherGrowsNorAllocates()
        {
            Scatter(15, 1000, 40, 0.2f, 0.6f);
            Action step = Detect;
            AllocAssert.Zero(step);
            Assert.AreEqual(0, detector.GrowthCount);
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct SumDepthJob : IJob
        {
            public ContactList Contacts;
            public NativeReference<float> Sum;

            public void Execute()
            {
                for (var i = 0; i < Contacts.Length; i++) Sum.Value += Contacts[i].Depth;
            }
        }

        [Test]
        public void Contacts_CanBeReadInAJob()
        {
            Spawn(0, Box(1));
            Spawn(new float2(1.5f, 0), Box(1));
            Detect();
            using var sum = new NativeReference<float>(Allocator.TempJob);
            new SumDepthJob { Contacts = detector.Contacts, Sum = sum }.Run();
            Assert.AreEqual(0.5f, sum.Value, 1e-6f);
        }

        [Test]
        public void Constructor_RejectsInvalidArguments()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CollisionDetector(-1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CollisionDetector(1, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CollisionDetector(1, 1, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CollisionDetector(1, 1, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CollisionDetector(1, 1, float.PositiveInfinity));
        }

        [Test]
        public void Disposed_CannotDetect_AndDisposingTwiceIsFine()
        {
            var disposed = new CollisionDetector(1, 1);
            disposed.Dispose();
            disposed.Dispose();
            Assert.Throws<ObjectDisposedException>(() => disposed.Detect(colliders.View(), positions.View()));
            Assert.AreEqual(0, disposed.Count);
        }
    }
}

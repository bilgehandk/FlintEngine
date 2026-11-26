using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Benchmarks.Tests
{
    public sealed unsafe class BenchmarkTests
    {
        private readonly Rect2D view = new Rect2D(new float2(-20, -10), new float2(20, 10));

        [Test]
        public void BenchWorld_Step_KeepsEverySpriteInsideTheView()
        {
            using var world = new BenchWorld(2000, view, 3);
            for (var i = 0; i < 600; i++) world.Step(1f / 60);
            var positions = world.Positions.View();
            for (var i = 0; i < positions.Count; i++)
            {
                var p = positions.Data[i].Value;
                Assert.IsTrue(math.all(p >= view.Min & p <= view.Max), $"sprite {i} left the view at {p}");
            }
        }

        [Test]
        public void BenchWorld_SameSeed_SameScene()
        {
            using var a = new BenchWorld(500, view, 9);
            using var b = new BenchWorld(500, view, 9);
            a.Step(0.5f);
            b.Step(0.5f);
            Assert.AreEqual(a.World.ComputeHash(), b.World.ComputeHash());
        }

        [Test]
        public void SpriteInstanceWriter_MatchesTheMeshPathOrderAndPlacement()
        {
            using var world = new BenchWorld(3000, view, 4);
            using var queue = new SpriteRenderQueue(world.Count);
            using var writer = new SpriteInstanceWriter(world.Count);
            var smaller = new Rect2D(view.Min * 0.5f, view.Max * 0.5f);
            queue.Prepare(world.Sprites, world.Positions, world.Table, smaller);
            writer.Prepare(world.Sprites, world.Positions, world.Table, smaller);

            Assert.Less(writer.Count, world.Count, "the smaller view must cull something");
            Assert.AreEqual(queue.QuadCount, writer.Count);
            Assert.AreEqual(writer.Count, writer.AsArray().Length);
            for (var i = 0; i < writer.Count; i++)
            {
                // Unit sprite with a centered pivot: the bottom left vertex is half a unit from the position.
                var corner = queue.Vertices[i * 4].Position.xy;
                Assert.AreEqual(queue.Vertices[i * 4].Color, writer[i].Color, $"instance {i}");
                Assert.AreEqual(corner.x + 0.5f, writer[i].Position.x, 1e-4f, $"instance {i}");
                Assert.AreEqual(corner.y + 0.5f, writer[i].Position.y, 1e-4f, $"instance {i}");
                Assert.AreEqual(0u, writer[i].Sprite);
            }

            Assert.Throws<System.ArgumentOutOfRangeException>(() => _ = writer[writer.Count]);
        }

        [Test]
        public void SpriteInstanceWriter_RejectsMoreSpritesThanItsCapacity()
        {
            using var world = new BenchWorld(10, view);
            using var writer = new SpriteInstanceWriter(5);
            Assert.Throws<System.InvalidOperationException>(() => writer.Prepare(world.Sprites, world.Positions, world.Table, view));
        }

        [Test]
        public void SpriteInstance_IsThirtyTwoBytes()
        {
            Assert.AreEqual(32, sizeof(SpriteInstance));
        }

        [Test]
        public void SampleStats_UsesNearestRank()
        {
            var samples = new double[] { 5, 1, 4, 2, 3, 99 };
            var stats = SampleStats.From(samples, 5);
            Assert.AreEqual(3, stats.Median);
            Assert.AreEqual(5, stats.P95);
            Assert.IsNaN(SampleStats.From(samples, 0).Median);
        }
    }
}

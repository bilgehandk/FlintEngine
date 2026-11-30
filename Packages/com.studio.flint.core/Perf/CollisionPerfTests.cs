using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class CollisionPerfTests
    {
        private const int Count = 5000;

        // 5k moving bodies, half boxes and half circles. "spread" has about 0.4 contacts per body, "crowded" about 2.
        [TestCase("collision.detect.5k", 60f), Performance, Category("Performance")]
        [TestCase("collision.detect.5k.crowded", 25f)]
        public void Collision_Detect5kDynamicBodies(string name, float area)
        {
            using var world = new World(Count);
            var positions = world.Register<Position2D>(Count);
            var velocities = world.Register<Velocity2D>(Count);
            var colliders = world.Register<Collider2D>(Count);
            var random = new FlintRandom(5);
            for (var i = 0; i < Count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = new float2(random.NextFloat(-area, area), random.NextFloat(-area, area)) });
                velocities.Add(e, new Velocity2D { Value = new float2(random.NextFloat(-1, 1), random.NextFloat(-1, 1)) });
                var half = random.NextFloat(0.25f, 0.5f);
                colliders.Add(e, i % 2 == 0 ? Collider2D.Box(half) : Collider2D.Circle(half));
            }

            using var detector = new CollisionDetector(Count, Count * 8);
            Action step = () =>
            {
                new IntegrateVelocityJob { Positions = positions.View(), Velocities = velocities.View(), DeltaTime = 1f / 60 }.Run();
                detector.Detect(colliders.View(), positions.View());
            };
            PerfGate.Measure(name, 2.0, step, samples: 100);
            Assert.Greater(detector.Count, Count / 5);
            Assert.AreEqual(0, detector.GrowthCount);
        }

        // 5k tile bodies bouncing around a 128x128 map in which one tile of ten is solid.
        [Test, Performance, Category("Performance")]
        public void Collision_MoveAndSlide5kBodies()
        {
            const int side = 128;
            using var map = new Tilemap(side, side, float2.zero, 1);
            var random = new FlintRandom(6);
            for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
                map.SetSolid(new int2(x, y), x == 0 || y == 0 || x == side - 1 || y == side - 1 || random.NextInt(0, 10) == 0);

            using var world = new World(Count);
            var positions = world.Register<Position2D>(Count);
            var velocities = world.Register<Velocity2D>(Count);
            var bodies = world.Register<TileBody2D>(Count);
            for (var i = 0; i < Count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = new float2(random.NextFloat(2, side - 2), random.NextFloat(2, side - 2)) });
                velocities.Add(e, new Velocity2D { Value = new float2(random.NextFloat(-10, 10), random.NextFloat(-10, 10)) });
                bodies.Add(e, new TileBody2D { HalfSize = 0.4f });
            }

            Action step = () => new MoveAndSlideJob
            {
                Bodies = bodies.View(), Positions = positions.View(), Velocities = velocities.View(), Map = map.View(), DeltaTime = 1f / 60,
            }.Run();
            PerfGate.Measure("collision.tiles.5k", 1.0, step, samples: 100);
        }
    }
}

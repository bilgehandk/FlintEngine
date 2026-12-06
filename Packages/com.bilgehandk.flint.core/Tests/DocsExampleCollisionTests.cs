using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleCollisionTests
    {
        [Test]
        public void Docs_CollisionExample_ReportsThePickup()
        {
            using var world = new World(16);
            var positions = world.Register<Position2D>(16);
            var colliders = world.Register<Collider2D>(16);
            var player = world.CreateEntity();
            positions.Add(player, default);
            var coin = world.CreateEntity();
            positions.Add(coin, new Position2D { Value = new float2(0.8f, 0) });

            // snippet:collision-setup
            const uint Players = 1, Pickups = 2;
            colliders.Add(player, Collider2D.Box(new float2(0.5f, 0.75f), layers: Players, mask: Pickups));
            colliders.Add(coin, Collider2D.Circle(0.4f, layers: Pickups, mask: Players));
            // Preallocate for the largest expected step; keep the detector as long as the world.
            using var collisions = new CollisionDetector(bodyCapacity: 16, contactCapacity: 32);
            // endsnippet

            var collected = Entity.Null;
            // snippet:collision-detect
            // In FixedStep, after everything has moved:
            collisions.Detect(colliders.View(), positions.View());
            for (var i = 0; i < collisions.Count; i++)
            {
                var contact = collisions[i];
                // A is whichever body comes first in the collider store, so look at both.
                collected = contact.A == player ? contact.B : contact.A;
            }
            // endsnippet

            Assert.AreEqual(coin, collected);
        }

        [Test]
        public void Docs_TilemapExample_LandsOnTheFloor()
        {
            using var world = new World(4);
            var positions = world.Register<Position2D>(4);
            var velocities = world.Register<Velocity2D>(4);
            var bodies = world.Register<TileBody2D>(4);
            var hero = world.CreateEntity();
            positions.Add(hero, new Position2D { Value = new float2(2, 3) });
            velocities.Add(hero, new Velocity2D { Value = new float2(1, -8) });
            bodies.Add(hero, new TileBody2D { HalfSize = 0.4f });

            // snippet:tilemap
            // 32 x 18 tiles of one world unit, with tile (0,0) at the world origin. Keep it with the level.
            using var level = new Tilemap(32, 18, origin: float2.zero, tileSize: 1);
            for (var x = 0; x < 32; x++) level.SetSolid(new int2(x, 0), true);

            // In FixedStep, instead of IntegrateVelocityJob for these entities:
            for (var step = 0; step < 60; step++)
            {
                new MoveAndSlideJob
                {
                    Bodies = bodies.View(), Positions = positions.View(), Velocities = velocities.View(),
                    Map = level.View(), DeltaTime = 1f / 60,
                }.Run();

                if ((bodies.Get(hero).Hits & TileHits.Down) != 0) velocities.Get(hero).Value.y = 0;
            }
            // endsnippet

            Assert.AreEqual(1.4f, positions.Get(hero).Value.y, 1e-4f);
            Assert.AreEqual(3, positions.Get(hero).Value.x, 1e-3f);
        }
    }
}

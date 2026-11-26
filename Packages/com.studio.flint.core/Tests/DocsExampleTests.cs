using NUnit.Framework;
using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The documentation site copies the marked regions from this file, so every example compiles and runs.
    public sealed class DocsExampleTests
    {
        // snippet:gravity-component
        public struct Gravity
        {
            public float Scale;
        }
        // endsnippet

        // snippet:gravity-system
        [BurstCompile(CompileSynchronously = true)]
        public unsafe struct GravityJob : IJob
        {
            public ComponentView<Gravity> Bodies;
            public ComponentView<Velocity2D> Velocities;
            public float DeltaTime;

            public void Execute()
            {
                for (var i = 0; i < Bodies.Count; i++)
                {
                    var v = Velocities.IndexOf(Bodies.Entities[i]);
                    if (v >= 0) Velocities.Data[v].Value.y -= 9.81f * Bodies.Data[i].Scale * DeltaTime;
                }
            }
        }
        // endsnippet

        [Test]
        public void Docs_QuickStart_Runs()
        {
            // snippet:quickstart
            using var world = new World(entityCapacity: 1000);
            var positions = world.Register<Position2D>(1000);
            var velocities = world.Register<Velocity2D>(1000);

            var entity = world.CreateEntity();
            positions.Add(entity, new Position2D { Value = new float2(0, 0) });
            velocities.Add(entity, new Velocity2D { Value = new float2(60, 0) });

            var time = new FixedTimestep(stepsPerSecond: 60);
            var steps = time.Advance(1.0 / 60);
            for (var i = 0; i < steps; i++)
            {
                new IntegrateVelocityJob
                {
                    Positions = positions.View(),
                    Velocities = velocities.View(),
                    DeltaTime = (float)time.Step,
                }.Run();
            }
            // endsnippet

            Assert.AreEqual(1f, positions.Get(entity).Value.x, 1e-5f);
        }

        [Test]
        public void Docs_CommandBuffer_Runs()
        {
            using var world = new World(100);
            var positions = world.Register<Position2D>(100);
            var doomed = world.CreateEntity();

            // snippet:commands
            var commands = world.CreateCommandBuffer();
            try
            {
                // Recording changes nothing yet.
                var spawned = commands.CreateEntity(); // placeholder, valid only in this buffer
                commands.Set(spawned, positions.Id, new Position2D { Value = new float2(1, 2) });
                commands.DestroyEntity(doomed);

                // At the end of the frame everything is applied in record order.
                PlaybackResult result = world.Playback(ref commands);
                Assert.AreEqual(3, result.Applied);
            }
            finally
            {
                commands.Dispose();
            }
            // endsnippet

            Assert.AreEqual(1, world.EntityCount);
            Assert.AreEqual(1, positions.Count);
        }

        [Test]
        public unsafe void Docs_Render_Runs()
        {
            using var world = new World(10);
            var sprites = world.Register<Sprite2D>(10);
            var positions = world.Register<Position2D>(10);

            // snippet:render
            using var table = new SpriteTable(16);
            using var queue = new SpriteRenderQueue(1000);
            var coin = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });

            var entity = world.CreateEntity();
            positions.Add(entity, default);
            sprites.Add(entity, new Sprite2D { Sprite = coin, Color = uint.MaxValue, Scale = 1 });

            var view = Rect2D.FromCamera(center: float2.zero, halfHeight: 5, aspect: 16f / 9);
            queue.Prepare(sprites, positions, table, view);
            // queue.Vertices now holds queue.QuadCount * 4 vertices in draw order.
            // endsnippet

            Assert.AreEqual(1, queue.QuadCount);
        }

        [Test]
        public void Docs_NewSystem_Runs()
        {
            using var world = new World(10);
            var gravity = world.Register<Gravity>(10);
            var velocities = world.Register<Velocity2D>(10);
            var e = world.CreateEntity();
            gravity.Add(e, new Gravity { Scale = 1 });
            velocities.Add(e, default);

            // snippet:gravity-run
            new GravityJob
            {
                Bodies = gravity.View(),
                Velocities = velocities.View(),
                DeltaTime = 1f,
            }.Run();
            // endsnippet

            Assert.AreEqual(-9.81f, velocities.Get(e).Value.y, 1e-5f);
        }
    }
}

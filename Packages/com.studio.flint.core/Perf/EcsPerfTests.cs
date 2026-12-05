using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.PerformanceTesting;
using Unity.Profiling;

namespace Flint.Core.Perf
{
    public sealed class EcsPerfTests
    {
        private const int Count = 100000;

        [Test, Performance, Category("Performance")]
        public void Ecs_Integrate100kEntities() => Integrate("ecs.integrate.100k", false);

        [Test, Performance, Category("Performance")]
        public void Ecs_Integrate100kEntitiesOnAllCores() => Integrate("ecs.integrate.100k.cores", true);

        private static void Integrate(string name, bool spread)
        {
            using var world = new World(Count);
            var positions = world.Register<Position2D>(Count);
            var velocities = world.Register<Velocity2D>(Count);
            for (var i = 0; i < Count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, default);
                velocities.Add(e, new Velocity2D { Value = new float2(1, 1) });
            }

            Action step = () =>
            {
                var job = new IntegrateVelocityJob { Positions = positions.View(), Velocities = velocities.View(), DeltaTime = 1f / 60 };
                if (spread) job.RunOnAllCores();
                else job.Run();
            };
            PerfGate.Measure(name, 0.5, step);
        }

        [Test, Performance, Category("Performance")]
        public void Ecs_Hash100kEntities()
        {
            using var world = new World(Count);
            var positions = world.Register<Position2D>(Count);
            for (var i = 0; i < Count; i++) positions.Add(world.CreateEntity(), default);
            Action hash = () => world.ComputeHash();
            PerfGate.Measure("ecs.hash.100k", 2.0, hash);
        }

        [Test, Performance, Category("Performance")]
        public void Ecs_CommandBuffer10kSpawnAndDestroy()
        {
            const int n = 10000;
            using var world = new World(n);
            var positions = world.Register<Position2D>(n);
            var commands = world.CreateCommandBuffer(n * 64);
            var spawned = new Entity[n];
            try
            {
                Action churn = () =>
                {
                    for (var i = 0; i < n; i++) commands.Set(commands.CreateEntity(), positions.Id, default);
                    world.Playback(ref commands);
                    for (var i = 0; i < n; i++) spawned[i] = positions.EntityAt(i);
                    for (var i = 0; i < n; i++) commands.DestroyEntity(spawned[i]);
                    world.Playback(ref commands);
                };
                PerfGate.Measure("ecs.commandbuffer.10k", 4.0, churn, warmup: 5, samples: 100);
            }
            finally
            {
                commands.Dispose();
            }
        }
    }
}

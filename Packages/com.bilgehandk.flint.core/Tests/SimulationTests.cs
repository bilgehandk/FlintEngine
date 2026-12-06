using System;
using System.IO;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class MotionTests
    {
        [BurstCompile(CompileSynchronously = true)]
        private struct BurstProbeJob : IJob
        {
            public NativeReference<int> RanWithBurst;

            public void Execute()
            {
                var burst = 1;
                MarkManaged(ref burst);
                RanWithBurst.Value = burst;
            }

            [BurstDiscard]
            private static void MarkManaged(ref int burst) => burst = 0;
        }

        [Test]
        public void Burst_CompilesJobsWhenEnabled()
        {
            using var result = new NativeReference<int>(Allocator.TempJob);
            new BurstProbeJob { RanWithBurst = result }.Run();
            Assert.AreEqual(BurstCompiler.IsEnabled ? 1 : 0, result.Value);
        }

        [TestCase(1u)]
        [TestCase(99u)]
        public void Motion_Job_MatchesManagedReference(uint seed)
        {
            using var world = new World(1000);
            var positions = world.Register<Position2D>(1000);
            var velocities = world.Register<Velocity2D>(1000);
            var random = new FlintRandom(seed);
            var expected = new float2[1000];
            var entities = new Entity[1000];
            const float dt = 0.25f;

            for (var i = 0; i < 1000; i++)
            {
                entities[i] = world.CreateEntity();
                var p = new float2(random.NextInt(-100, 100), random.NextInt(-100, 100));
                var v = new float2(random.NextInt(-100, 100), random.NextInt(-100, 100));
                var hasPosition = i % 7 != 0;
                var hasVelocity = i % 3 != 0;
                if (hasPosition) positions.Add(entities[i], new Position2D { Value = p });
                if (hasVelocity) velocities.Add(entities[i], new Velocity2D { Value = v });
                expected[i] = hasVelocity ? p + v * dt : p;
            }

            new IntegrateVelocityJob { Positions = positions.View(), Velocities = velocities.View(), DeltaTime = dt }.Run();

            for (var i = 0; i < 1000; i++)
            {
                if (i % 7 == 0) Assert.IsFalse(positions.Has(entities[i]));
                else Assert.AreEqual(expected[i], positions.Get(entities[i]).Value, $"seed {seed} entity {i}");
            }
        }

        // Spread over the cores, every position must come out as from the one job, to the bit.
        [TestCase(500)]
        [TestCase(100003)]
        public void Motion_OnAllCores_MovesToTheSameBits(int count)
        {
            using var one = Movers(count, out var onePositions, out var oneVelocities);
            using var spread = Movers(count, out var positions, out var velocities);
            for (var step = 0; step < 3; step++)
            {
                new IntegrateVelocityJob { Positions = onePositions.View(), Velocities = oneVelocities.View(), DeltaTime = 1f / 60 }.Run();
                new IntegrateVelocityJob { Positions = positions.View(), Velocities = velocities.View(), DeltaTime = 1f / 60 }.RunOnAllCores();
            }

            Assert.AreEqual(one.ComputeHash(), spread.ComputeHash());
        }

        // Some entities have only one of the two, so that the dense slots of the stores do not line up.
        private static World Movers(int count, out ComponentStore<Position2D> positions, out ComponentStore<Velocity2D> velocities)
        {
            var world = new World(count);
            positions = world.Register<Position2D>(count);
            velocities = world.Register<Velocity2D>(count);
            var random = new FlintRandom(9);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                if (i % 7 != 0) positions.Add(e, new Position2D { Value = new float2(random.NextFloat(-9, 9), random.NextFloat(-9, 9)) });
                if (i % 3 != 0) velocities.Add(e, new Velocity2D { Value = new float2(random.NextFloat(-9, 9), random.NextFloat(-9, 9)) });
            }

            return world;
        }

        [Test]
        public void Motion_OnAllCores_DoesNotAllocate()
        {
            using var world = Movers(100000, out var positions, out var velocities);
            Action action = () => new IntegrateVelocityJob { Positions = positions.View(), Velocities = velocities.View(), DeltaTime = 0.1f }.RunOnAllCores();
            action();
            AllocAssert.Zero(action);
        }

        [Test]
        public void Motion_Job_DoesNotAllocate()
        {
            using var world = new World(100);
            var positions = world.Register<Position2D>(100);
            var velocities = world.Register<Velocity2D>(100);
            for (var i = 0; i < 100; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, default);
                velocities.Add(e, default);
            }

            Action action = () => new IntegrateVelocityJob { Positions = positions.View(), Velocities = velocities.View(), DeltaTime = 0.1f }.Run();
            AllocAssert.Zero(action);
        }
    }

    public sealed class DeterminismTests
    {
        // Integer-valued components keep the golden hash identical across CPUs, Mono and Burst.
        private struct Body { public int X; public int Y; public int Vx; public int Vy; public int Life; }

        private static ulong Simulate(ulong seed, int frames)
        {
            using var world = new World(64);
            var bodies = world.Register<Body>(64);
            var commands = world.CreateCommandBuffer();
            try
            {
                var random = new FlintRandom(seed);
                var time = new FixedTimestep(60);
                for (var frame = 0; frame < frames; frame++)
                {
                    // Variable frame times stand in for recorded input.
                    var steps = time.Advance(random.NextInt(1, 4) / 120.0);
                    for (var s = 0; s < steps; s++)
                    {
                        for (var i = 0; i < random.NextInt(0, 3); i++)
                        {
                            commands.Set(commands.CreateEntity(), bodies.Id, new Body
                            {
                                Vx = random.NextInt(-5, 6),
                                Vy = random.NextInt(-5, 6),
                                Life = random.NextInt(1, 90),
                            });
                        }

                        for (var d = 0; d < bodies.Count; d++)
                        {
                            var e = bodies.EntityAt(d);
                            ref var body = ref bodies.Get(e);
                            body.X += body.Vx;
                            body.Y += body.Vy;
                            if (--body.Life == 0) commands.DestroyEntity(e);
                        }

                        world.Playback(ref commands);
                    }
                }

                return world.ComputeHash();
            }
            finally
            {
                commands.Dispose();
            }
        }

        [Test]
        public void Determinism_SameSeed_SameHash([Values(1ul, 42ul)] ulong seed)
        {
            Assert.AreEqual(Simulate(seed, 600), Simulate(seed, 600), $"seed {seed}");
        }

        [Test]
        public void Determinism_DifferentSeed_DifferentHash()
        {
            Assert.AreNotEqual(Simulate(1, 600), Simulate(2, 600));
        }

        [Test]
        public void Determinism_GoldenHash()
        {
            var path = Path.GetFullPath("Packages/com.bilgehandk.flint.core/Tests/Golden/determinism.txt");
            var actual = Simulate(1234, 1000).ToString("x16");
            Assert.IsTrue(File.Exists(path), $"Golden file missing. Current hash: {actual}");
            Assert.AreEqual(File.ReadAllText(path).Trim(), actual,
                "Simulation behaviour changed. Update the golden file only for an intended change.");
        }
    }

    public sealed class StateHasherTests
    {
        [Test]
        public unsafe void StateHasher_DependsOnContentAndOrder()
        {
            ulong Hash(int a, int b)
            {
                var hasher = new StateHasher();
                hasher.Append(a);
                hasher.Append(b);
                return hasher.Value;
            }

            Assert.AreEqual(Hash(1, 2), Hash(1, 2));
            Assert.AreNotEqual(Hash(1, 2), Hash(2, 1));
            var empty = new StateHasher();
            empty.Append(null, 0);
            Assert.AreNotEqual(0ul, empty.Value);
        }
    }
}

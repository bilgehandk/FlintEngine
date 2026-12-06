using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Burst;

namespace Flint.Core.Tests
{
    public sealed class PlaybackTests
    {
        [Test]
        public void Playback_RunsInBurst_WheneverBurstIsOn()
        {
            using var world = new World(4);
            var commands = world.CreateCommandBuffer();
            try
            {
                commands.CreateEntity();
                world.Playback(ref commands);
                Assert.AreEqual(BurstCompiler.IsEnabled, world.PlaybackRanInBurst);
            }
            finally
            {
                commands.Dispose();
            }
        }

        [Test]
        public void Playback_WithAnUnknownComponent_KeepsTheEarlierCommandsAndStops()
        {
            using var world = new World(4);
            var health = world.Register<Health>(4);
            using var other = new World(4);
            other.Register<Health>(4);
            var unknown = other.Register<Wide>(4).Id;
            var commands = world.CreateCommandBuffer();
            try
            {
                var e = world.CreateEntity();
                commands.Set(e, health.Id, new Health { Value = 5 });
                commands.Remove(e, unknown);
                commands.CreateEntity();
                var error = Assert.Throws<InvalidOperationException>(() => world.Playback(ref commands));
                StringAssert.Contains("component id 1", error.Message);
                Assert.AreEqual(5, health.Get(e).Value);
                Assert.AreEqual(1, world.EntityCount, "Nothing after the bad command runs.");
                Assert.AreEqual(0, commands.Count);
            }
            finally
            {
                commands.Dispose();
            }
        }

        [Test]
        public void Playback_RejectsAValueOfTheWrongSize()
        {
            using var world = new World(4);
            var health = world.Register<Health>(4);
            using var other = new World(4);
            var wide = other.Register<Wide>(4).Id;
            var commands = world.CreateCommandBuffer();
            try
            {
                commands.Set(world.CreateEntity(), wide, default);
                Assert.Throws<InvalidOperationException>(() => world.Playback(ref commands));
                Assert.AreEqual(0, health.Count);
            }
            finally
            {
                commands.Dispose();
            }
        }

        [Test]
        public void Component_SetFromItsOwnStorage_SurvivesGrowth()
        {
            using var world = new World(4);
            var health = world.Register<Health>(1);
            var first = world.CreateEntity();
            var second = world.CreateEntity();
            health.Add(first, new Health { Value = 41 });
            health.Add(second, health.Get(first));
            Assert.AreEqual(41, health.Get(second).Value);
        }

        // The same random history, once through a command buffer and once through direct calls, from tiny capacities
        // so that every array grows on the way.
        [Test]
        public void Playback_MatchesTheSameDirectCalls([Values(1, 2, 3, 4, 5, 6)] int seed)
        {
            using var direct = new World(2);
            using var buffered = new World(2);
            var stores = Register(direct);
            var targets = Register(buffered);
            var commands = buffered.CreateCommandBuffer(8);
            var random = new Random(seed);
            // Every entity ever created, dead ones included.
            var known = new List<Entity> { Entity.Null };
            try
            {
                for (var batch = 0; batch < 20; batch++)
                {
                    var placeholders = new Dictionary<Entity, Entity>();
                    int applied = 0, ignored = 0;
                    for (var step = random.Next(1, 60); step > 0; step--)
                    {
                        var kind = random.Next(10);
                        if (kind < 2)
                        {
                            var created = direct.CreateEntity();
                            placeholders[created] = commands.CreateEntity();
                            known.Add(created);
                            applied++;
                            continue;
                        }

                        var entity = known[random.Next(known.Count)];
                        var recorded = placeholders.TryGetValue(entity, out var placeholder) ? placeholder : entity;
                        bool done;
                        if (kind == 2)
                        {
                            commands.DestroyEntity(recorded);
                            done = direct.DestroyEntity(entity);
                        }
                        else
                        {
                            var value = random.Next(1, 100);
                            var type = random.Next(3);
                            var set = kind < 8;
                            done = type == 0 ? Apply(direct, stores.Health, targets.Health, ref commands, entity, recorded, set, new Health { Value = value })
                                : type == 1 ? Apply(direct, stores.Tag, targets.Tag, ref commands, entity, recorded, set, new Tag { Value = (byte)value })
                                : Apply(direct, stores.Wide, targets.Wide, ref commands, entity, recorded, set, new Wide { A = value, C = -value });
                        }

                        if (done) applied++;
                        else ignored++;
                    }

                    var result = buffered.Playback(ref commands);
                    Assert.AreEqual(applied, result.Applied, $"batch {batch}");
                    Assert.AreEqual(ignored, result.Ignored, $"batch {batch}");
                    Assert.AreEqual(direct.ComputeHash(), buffered.ComputeHash(), $"batch {batch}");
                    Assert.AreEqual(direct.GrowthCount, buffered.GrowthCount, $"batch {batch}");
                }

                Assert.Greater(buffered.GrowthCount, 0);
            }
            finally
            {
                commands.Dispose();
            }
        }

        private static (ComponentStore<Health> Health, ComponentStore<Tag> Tag, ComponentStore<Wide> Wide) Register(World world) =>
            (world.Register<Health>(1), world.Register<Tag>(0), world.Register<Wide>(2));

        private static bool Apply<T>(World world, ComponentStore<T> direct, ComponentStore<T> target, ref CommandBuffer commands,
            Entity entity, Entity recorded, bool set, T value) where T : unmanaged
        {
            if (set)
            {
                commands.Set(recorded, target.Id, value);
                if (!world.IsAlive(entity)) return false;
                direct.Set(entity, value);
                return true;
            }

            commands.Remove(recorded, target.Id);
            return direct.Remove(entity);
        }
    }
}

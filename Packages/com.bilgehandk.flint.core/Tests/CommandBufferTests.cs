using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Burst;
using Unity.Jobs;

namespace Flint.Core.Tests
{
    public sealed class CommandBufferTests
    {
        private World world;
        private ComponentStore<Health> health;
        private CommandBuffer commands;

        [SetUp]
        public void SetUp()
        {
            world = new World(16);
            health = world.Register<Health>(16);
            commands = world.CreateCommandBuffer(16);
        }

        [TearDown]
        public void TearDown()
        {
            commands.Dispose();
            world.Dispose();
        }

        [Test]
        public void CommandBuffer_DoesNothingUntilPlayback()
        {
            var e = world.CreateEntity();
            commands.Set(e, health.Id, new Health { Value = 1 });
            commands.CreateEntity();
            commands.DestroyEntity(e);
            Assert.AreEqual(3, commands.Count);
            Assert.AreEqual(1, world.EntityCount);
            Assert.AreEqual(0, health.Count);
        }

        [Test]
        public void CommandBuffer_Playback_AppliesInRecordOrder()
        {
            var e = world.CreateEntity();
            commands.Set(e, health.Id, new Health { Value = 1 });
            commands.Remove(e, health.Id);
            commands.Set(e, health.Id, new Health { Value = 2 });
            commands.Set(e, health.Id, new Health { Value = 3 });
            var result = world.Playback(ref commands);
            Assert.AreEqual(4, result.Applied);
            Assert.AreEqual(0, result.Ignored);
            Assert.AreEqual(3, health.Get(e).Value);
            Assert.AreEqual(0, commands.Count);
        }

        [Test]
        public void CommandBuffer_Playback_ResolvesPlaceholders()
        {
            var a = commands.CreateEntity();
            var b = commands.CreateEntity();
            Assert.Less(a.Index, 0);
            Assert.AreNotEqual(a, b);
            Assert.IsFalse(world.IsAlive(a));
            commands.Set(b, health.Id, new Health { Value = 2 });
            commands.Set(a, health.Id, new Health { Value = 1 });
            world.Playback(ref commands);
            Assert.AreEqual(2, world.EntityCount);
            Assert.AreEqual(2, health.Get(health.EntityAt(0)).Value);
            Assert.AreEqual(1, health.Get(health.EntityAt(1)).Value);
            Assert.Less(health.EntityAt(1).Index, health.EntityAt(0).Index, "Creation order defines slots.");
        }

        [Test]
        public void CommandBuffer_RepeatedAndStaleCommands_AreIgnored()
        {
            var e = world.CreateEntity();
            commands.Remove(e, health.Id);
            commands.DestroyEntity(e);
            commands.DestroyEntity(e);
            commands.Set(e, health.Id, default);
            commands.Remove(e, health.Id);
            commands.DestroyEntity(Entity.Null);
            var result = world.Playback(ref commands);
            Assert.AreEqual(1, result.Applied);
            Assert.AreEqual(5, result.Ignored);
            Assert.AreEqual(0, world.EntityCount);
        }

        [Test]
        public void CommandBuffer_PlaceholderDestroyedBeforePlayback_LeavesNothing()
        {
            var a = commands.CreateEntity();
            commands.DestroyEntity(a);
            commands.Set(a, health.Id, default);
            var result = world.Playback(ref commands);
            Assert.AreEqual(2, result.Applied);
            Assert.AreEqual(1, result.Ignored);
            Assert.AreEqual(0, world.EntityCount);
        }

        [Test]
        public void CommandBuffer_SecondPlayback_IsEmpty()
        {
            commands.CreateEntity();
            world.Playback(ref commands);
            var result = world.Playback(ref commands);
            Assert.AreEqual(0, result.Applied + result.Ignored);
            Assert.AreEqual(1, world.EntityCount);
        }

        [Test]
        public void CommandBuffer_PlaceholderFromEarlierRecording_IsIgnored()
        {
            var stale = commands.CreateEntity();
            world.Playback(ref commands);
            commands.CreateEntity();
            commands.Set(stale, health.Id, default);
            var result = world.Playback(ref commands);
            Assert.AreEqual(1, result.Ignored);
            Assert.AreEqual(0, health.Count);
        }

        [Test]
        public void CommandBuffer_PlaceholderFromAnotherBuffer_IsIgnored()
        {
            var other = world.CreateCommandBuffer();
            try
            {
                var foreign = other.CreateEntity();
                commands.CreateEntity();
                commands.Set(foreign, health.Id, default);
                Assert.AreEqual(1, world.Playback(ref commands).Ignored);
            }
            finally
            {
                other.Dispose();
            }
        }

        [Test]
        public void CommandBuffer_Clear_DiscardsCommands()
        {
            commands.CreateEntity();
            commands.Clear();
            Assert.AreEqual(0, commands.Count);
            world.Playback(ref commands);
            Assert.AreEqual(0, world.EntityCount);
        }

        [Test]
        public void CommandBuffer_CopiesShareStorage_AndLargePayloadsGrow()
        {
            var wide = world.Register<Wide>(4);
            var copy = commands;
            for (var i = 0; i < 100; i++) copy.Set(copy.CreateEntity(), wide.Id, new Wide { C = i });
            Assert.AreEqual(200, commands.Count);
            world.Playback(ref commands);
            for (var i = 0; i < 100; i++) Assert.AreEqual(i, wide.Get(wide.EntityAt(i)).C);
        }

        [Test]
        public void CommandBuffer_WrongWorld_OrUnknownComponent_Throws()
        {
            using var otherWorld = new World(4);
            otherWorld.Register<Health>(4);
            otherWorld.Register<Wide>(4);
            var e = world.CreateEntity();

            Assert.Throws<InvalidOperationException>(() =>
            {
                var buffer = commands;
                otherWorld.Playback(ref buffer);
            });

            commands.Set(e, otherWorld.Store<Wide>().Id, default);
            Assert.Throws<InvalidOperationException>(() => world.Playback(ref commands));
            Assert.AreEqual(0, commands.Count, "A failed playback discards the buffer.");
        }

        [Test]
        public void CommandBuffer_Disposed_Throws()
        {
            var buffer = world.CreateCommandBuffer();
            buffer.Dispose();
            buffer.Dispose();
            Assert.Throws<InvalidOperationException>(() => world.Playback(ref buffer));
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct RecordJob : IJob
        {
            public CommandBuffer Commands;
            public ComponentId<Health> Id;

            public void Execute()
            {
                for (var i = 0; i < 10; i++) Commands.Set(Commands.CreateEntity(), Id, new Health { Value = i });
            }
        }

        [Test]
        public void CommandBuffer_CanBeRecordedInsideAJob()
        {
            new RecordJob { Commands = commands, Id = health.Id }.Run();
            world.Playback(ref commands);
            Assert.AreEqual(10, health.Count);
            Assert.AreEqual(9, health.Get(health.EntityAt(9)).Value);
        }

        [Test]
        public void CommandBuffer_RecordAndPlayback_DoesNotAllocate()
        {
            Action action = () =>
            {
                var e = commands.CreateEntity();
                commands.Set(e, health.Id, new Health { Value = 1 });
                commands.Remove(e, health.Id);
                commands.DestroyEntity(e);
                world.Playback(ref commands);
            };
            AllocAssert.Zero(action);
        }
    }
}

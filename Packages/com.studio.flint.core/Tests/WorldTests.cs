using System;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class WorldTests
    {
        [Test]
        public void World_Register_ReturnsSameStoreFromLookup()
        {
            using var world = new World(4);
            var health = world.Register<Health>(4);
            var tags = world.Register<Tag>(4);
            Assert.AreSame(health, world.Store<Health>());
            Assert.AreSame(tags, world.Store<Tag>());
            Assert.AreEqual(0, health.Id.Value);
            Assert.AreEqual(1, tags.Id.Value);
        }

        [Test]
        public void World_Register_RejectsDuplicatesUnknownTypesAndBadCapacity()
        {
            using var world = new World(4);
            world.Register<Health>(4);
            Assert.Throws<InvalidOperationException>(() => world.Register<Health>(4));
            Assert.Throws<InvalidOperationException>(() => world.Store<Tag>());
            Assert.Throws<ArgumentOutOfRangeException>(() => world.Register<Tag>(-1));
        }

        [Test]
        public void World_Register_RejectsPaddedComponents()
        {
            using var world = new World(4);
            var error = Assert.Throws<InvalidOperationException>(() => world.Register<Padded>(4));
            StringAssert.Contains("padding", error.Message);
        }

        [TestCase(typeof(Health), false)]
        [TestCase(typeof(Wide), false)]
        [TestCase(typeof(Nested), false)]
        [TestCase(typeof(Position2D), false)]
        [TestCase(typeof(FixedBuffer), false)]
        [TestCase(typeof(Padded), true)]
        [TestCase(typeof(NestedPadded), true)]
        public void ComponentLayout_HasPadding(Type type, bool expected)
        {
            Assert.AreEqual(expected, ComponentLayout.HasPadding(type));
        }

        [Test]
        public void World_DestroyEntity_RemovesEveryComponent()
        {
            using var world = new World(4);
            var health = world.Register<Health>(4);
            var tags = world.Register<Tag>(4);
            var e = world.CreateEntity();
            health.Add(e, default);
            tags.Add(e, default);
            Assert.IsTrue(world.DestroyEntity(e));
            Assert.IsFalse(world.DestroyEntity(e));
            Assert.AreEqual(0, health.Count);
            Assert.AreEqual(0, tags.Count);
            Assert.AreEqual(0, world.EntityCount);
        }

        [Test]
        public void World_GrowthCount_SumsRegistryAndStores()
        {
            using var world = new World(1);
            var health = world.Register<Health>(1);
            Assert.AreEqual(0, world.GrowthCount);
            for (var i = 0; i < 100; i++) health.Add(world.CreateEntity(), default);
            Assert.Greater(health.GrowthCount, 0);
            Assert.Greater(world.GrowthCount, health.GrowthCount);
        }

        [Test]
        public void World_Dispose_Twice_IsSafe_AndUseAfterDisposeThrows()
        {
            var world = new World(1);
            world.Register<Health>(1);
            world.Dispose();
            world.Dispose();
            Assert.Throws<ObjectDisposedException>(() => world.CreateEntity());
        }

        private static ulong Build(Action<World, ComponentStore<Health>> edit)
        {
            using var world = new World(4);
            var health = world.Register<Health>(4);
            var a = world.CreateEntity();
            health.Add(a, new Health { Value = 1 });
            health.Add(world.CreateEntity(), new Health { Value = 2 });
            edit(world, health);
            return world.ComputeHash();
        }

        [Test]
        public void World_Hash_IsEqualForEqualHistories()
        {
            Assert.AreEqual(Build((w, h) => { }), Build((w, h) => { }));
        }

        [Test]
        public void World_Hash_SeesEveryKindOfChange()
        {
            var baseline = Build((w, h) => { });
            Assert.AreNotEqual(baseline, Build((w, h) => h.Get(h.EntityAt(0)).Value++), "data");
            Assert.AreNotEqual(baseline, Build((w, h) => h.Remove(h.EntityAt(1))), "component set");
            Assert.AreNotEqual(baseline, Build((w, h) => w.CreateEntity()), "entity set");
            Assert.AreNotEqual(baseline, Build((w, h) => w.DestroyEntity(w.CreateEntity())), "generations");
            Assert.AreNotEqual(baseline, Build((w, h) => w.Register<Tag>(1)), "registered stores");
        }

        [Test]
        public void World_Hash_IgnoresUnusedCapacity()
        {
            ulong Run(int capacity)
            {
                using var world = new World(capacity);
                var health = world.Register<Health>(capacity);
                health.Add(world.CreateEntity(), new Health { Value = 5 });
                return world.ComputeHash();
            }

            Assert.AreEqual(Run(1), Run(500));
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;

namespace Flint.Core.Tests
{
    public sealed class EntityTests
    {
        private EntityRegistry registry;

        [SetUp] public void SetUp() => registry = new EntityRegistry(4, Allocator.Persistent);
        [TearDown] public void TearDown() => registry.Dispose();

        [Test]
        public void Entity_Default_IsNeverAlive()
        {
            Assert.IsFalse(registry.IsAlive(Entity.Null));
            registry.Create();
            Assert.IsFalse(registry.IsAlive(Entity.Null));
        }

        [Test]
        public void Entity_Create_ReturnsDistinctLiveHandles()
        {
            var a = registry.Create();
            var b = registry.Create();
            Assert.AreNotEqual(a, b);
            Assert.IsTrue(registry.IsAlive(a));
            Assert.IsTrue(registry.IsAlive(b));
            Assert.AreEqual(2, registry.AliveCount);
        }

        [Test]
        public void Entity_Destroy_InvalidatesOldHandle()
        {
            var a = registry.Create();
            Assert.IsTrue(registry.Destroy(a));
            Assert.IsFalse(registry.IsAlive(a));
            Assert.IsFalse(registry.Destroy(a), "Destroying twice must be a no-op.");
            Assert.AreEqual(0, registry.AliveCount);
        }

        [Test]
        public void Entity_Reuse_RaisesGeneration()
        {
            var a = registry.Create();
            registry.Destroy(a);
            var b = registry.Create();
            Assert.AreEqual(a.Index, b.Index);
            Assert.Greater(b.Generation, a.Generation);
            Assert.IsFalse(registry.IsAlive(a));
            Assert.AreEqual(1, registry.SlotCount);
        }

        [Test]
        public void Entity_Reuse_IsLastInFirstOut()
        {
            var a = registry.Create();
            var b = registry.Create();
            registry.Destroy(a);
            registry.Destroy(b);
            Assert.AreEqual(b.Index, registry.Create().Index);
            Assert.AreEqual(a.Index, registry.Create().Index);
        }

        [Test]
        public void Entity_IsAlive_RejectsForgedHandles()
        {
            var a = registry.Create();
            Assert.IsFalse(registry.IsAlive(new Entity(-1, 1)));
            Assert.IsFalse(registry.IsAlive(new Entity(99, 1)));
            Assert.IsFalse(registry.IsAlive(new Entity(a.Index, a.Generation + 2)));
            registry.Destroy(a);
            Assert.IsFalse(registry.IsAlive(new Entity(a.Index, a.Generation + 1)), "A free slot is not alive.");
        }

        [TestCase(0, 0)]
        [TestCase(1, 0)]
        [TestCase(4, 0)]
        [TestCase(5, 1)]
        public void Entity_Create_GrowsOnlyBeyondCapacity(int count, int minimumGrowths)
        {
            for (var i = 0; i < count; i++) registry.Create();
            Assert.AreEqual(count, registry.AliveCount);
            if (minimumGrowths == 0) Assert.AreEqual(0, registry.GrowthCount);
            else Assert.GreaterOrEqual(registry.GrowthCount, minimumGrowths);
        }

        [Test]
        public void Entity_Constructor_RejectsNegativeCapacity()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new EntityRegistry(-1, Allocator.Persistent));
        }

        [Test]
        public void Entity_SlotWithExhaustedGeneration_IsRetired()
        {
            var a = registry.Create();
            registry.Generations[a.Index] = int.MaxValue;
            Assert.IsTrue(registry.Destroy(new Entity(a.Index, int.MaxValue)));
            var b = registry.Create();
            Assert.AreNotEqual(a.Index, b.Index);
            Assert.IsFalse(registry.IsAlive(new Entity(a.Index, int.MaxValue)));
            Assert.AreEqual(1, registry.AliveCount);
        }

        [Test]
        public void Entity_Equality_ComparesIndexAndGeneration()
        {
            var a = new Entity(1, 3);
            Assert.IsTrue(a == new Entity(1, 3));
            Assert.IsTrue(a != new Entity(1, 5));
            Assert.IsTrue(a.Equals((object)new Entity(1, 3)));
            Assert.IsFalse(a.Equals((object)"x"));
            Assert.AreEqual(a.GetHashCode(), new Entity(1, 3).GetHashCode());
            Assert.AreEqual("Entity(1:3)", a.ToString());
        }

        [TestCase(1u)]
        [TestCase(2u)]
        [TestCase(12345u)]
        public void Entity_RandomCreateDestroy_KeepsInvariants(uint seed)
        {
            var random = new System.Random((int)seed);
            var alive = new List<Entity>();
            var dead = new List<Entity>();
            var lastGeneration = new Dictionary<int, int>();
            int created = 0, destroyed = 0;

            for (var step = 0; step < 20000; step++)
            {
                if (alive.Count == 0 || random.Next(100) < 55)
                {
                    var e = registry.Create();
                    if (lastGeneration.TryGetValue(e.Index, out var previous))
                        Assert.Greater(e.Generation, previous, $"seed {seed} step {step}");
                    lastGeneration[e.Index] = e.Generation;
                    alive.Add(e);
                    created++;
                }
                else
                {
                    var i = random.Next(alive.Count);
                    Assert.IsTrue(registry.Destroy(alive[i]), $"seed {seed} step {step}");
                    dead.Add(alive[i]);
                    alive.RemoveAt(i);
                    destroyed++;
                }

                Assert.AreEqual(created - destroyed, registry.AliveCount, $"seed {seed} step {step}");
            }

            foreach (var e in alive) Assert.IsTrue(registry.IsAlive(e), $"seed {seed} {e}");
            foreach (var e in dead) Assert.IsFalse(registry.IsAlive(e), $"seed {seed} {e}");
        }
    }
}

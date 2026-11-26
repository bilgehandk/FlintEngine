using System;
using System.Collections.Generic;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class ComponentStoreTests
    {
        private World world;
        private ComponentStore<Health> health;

        [SetUp]
        public void SetUp()
        {
            world = new World(8);
            health = world.Register<Health>(4);
        }

        [TearDown] public void TearDown() => world.Dispose();

        private Entity Spawn(int value)
        {
            var e = world.CreateEntity();
            health.Add(e, new Health { Value = value });
            return e;
        }

        [Test]
        public void Component_Add_ThenHasAndGet()
        {
            var e = Spawn(7);
            Assert.IsTrue(health.Has(e));
            Assert.AreEqual(7, health.Get(e).Value);
            Assert.AreEqual(1, health.Count);
            Assert.AreEqual(e, health.EntityAt(0));
        }

        [Test]
        public void Component_Get_ReturnsWritableReference()
        {
            var e = Spawn(1);
            health.Get(e).Value = 9;
            Assert.IsTrue(health.TryGet(e, out var value));
            Assert.AreEqual(9, value.Value);
        }

        [Test]
        public void Component_Add_Twice_Throws()
        {
            var e = Spawn(1);
            Assert.Throws<InvalidOperationException>(() => health.Add(e, default));
        }

        [Test]
        public void Component_Set_AddsOrOverwrites()
        {
            var e = world.CreateEntity();
            health.Set(e, new Health { Value = 1 });
            health.Set(e, new Health { Value = 2 });
            Assert.AreEqual(1, health.Count);
            Assert.AreEqual(2, health.Get(e).Value);
        }

        [Test]
        public void Component_DeadEntity_IsRejected()
        {
            var e = world.CreateEntity();
            world.DestroyEntity(e);
            Assert.Throws<InvalidOperationException>(() => health.Add(e, default));
            Assert.Throws<InvalidOperationException>(() => health.Set(e, default));
            Assert.Throws<InvalidOperationException>(() => health.Add(Entity.Null, default));
            Assert.IsFalse(health.Has(e));
            Assert.IsFalse(health.Remove(e));
        }

        [Test]
        public void Component_Get_Missing_Throws()
        {
            var e = world.CreateEntity();
            Assert.Throws<InvalidOperationException>(() => health.Get(e));
            Assert.IsFalse(health.TryGet(e, out var value));
            Assert.AreEqual(0, value.Value);
            Assert.IsFalse(health.Has(new Entity(-5, 1)));
            Assert.IsFalse(health.Has(new Entity(5000, 1)));
        }

        [Test]
        public void Component_Remove_SwapsLastIntoGap()
        {
            var a = Spawn(1);
            var b = Spawn(2);
            var c = Spawn(3);
            Assert.IsTrue(health.Remove(a));
            Assert.IsFalse(health.Remove(a));
            Assert.AreEqual(2, health.Count);
            Assert.AreEqual(c, health.EntityAt(0));
            Assert.AreEqual(b, health.EntityAt(1));
            Assert.AreEqual(3, health.Get(c).Value);
            Assert.AreEqual(2, health.Get(b).Value);
        }

        [Test]
        public void Component_Remove_LastAndOnlyElement()
        {
            var a = Spawn(1);
            health.Remove(a);
            Assert.AreEqual(0, health.Count);
            Assert.IsFalse(health.Has(a));
            Assert.Throws<ArgumentOutOfRangeException>(() => health.EntityAt(0));
        }

        [Test]
        public void Component_StaleHandle_DoesNotSeeReusedSlot()
        {
            var a = Spawn(1);
            world.DestroyEntity(a);
            var b = Spawn(2);
            Assert.AreEqual(a.Index, b.Index);
            Assert.IsFalse(health.Has(a));
            Assert.IsFalse(health.Remove(a));
            Assert.IsTrue(health.Has(b));
        }

        [TestCase(4)]
        [TestCase(5)]
        [TestCase(1000)]
        public void Component_GrowBeyondCapacity_KeepsData(int count)
        {
            var entities = new Entity[count];
            for (var i = 0; i < count; i++) entities[i] = Spawn(i);
            for (var i = 0; i < count; i++) Assert.AreEqual(i, health.Get(entities[i]).Value);
            Assert.AreEqual(count > 4, health.GrowthCount > 0);
        }

        [Test]
        public void Component_ZeroCapacity_Works()
        {
            var tags = world.Register<Tag>(0);
            var e = world.CreateEntity();
            tags.Add(e, new Tag { Value = 3 });
            Assert.AreEqual(3, tags.Get(e).Value);
        }

        [Test]
        public unsafe void Component_View_MatchesStore()
        {
            var a = Spawn(10);
            var b = Spawn(20);
            var other = world.CreateEntity();
            var view = health.View();
            Assert.AreEqual(2, view.Count);
            Assert.AreEqual(0, view.IndexOf(a));
            Assert.AreEqual(1, view.IndexOf(b));
            Assert.AreEqual(-1, view.IndexOf(other));
            Assert.AreEqual(-1, view.IndexOf(new Entity(-1, 1)));
            Assert.AreEqual(-1, view.IndexOf(new Entity(9999, 1)));
            Assert.AreEqual(-1, view.IndexOf(new Entity(a.Index, a.Generation + 2)));
            Assert.AreEqual(20, view.Data[1].Value);
            Assert.AreEqual(b, view.Entities[1]);
        }

        [TestCase(1)]
        [TestCase(77)]
        [TestCase(2024)]
        public void Component_RandomOperations_MatchDictionaryOracle(int seed)
        {
            var random = new System.Random(seed);
            var entities = new List<Entity>();
            var oracle = new Dictionary<Entity, int>();

            for (var step = 0; step < 20000; step++)
            {
                var roll = random.Next(100);
                if (entities.Count == 0 || roll < 25)
                {
                    entities.Add(world.CreateEntity());
                }
                else
                {
                    var i = random.Next(entities.Count);
                    var e = entities[i];
                    if (roll < 55) { health.Set(e, new Health { Value = step }); oracle[e] = step; }
                    else if (roll < 75) { Assert.AreEqual(oracle.Remove(e), health.Remove(e), $"seed {seed} step {step}"); }
                    else if (roll < 85) { world.DestroyEntity(e); oracle.Remove(e); entities.RemoveAt(i); }
                    else { Assert.AreEqual(oracle.ContainsKey(e), health.Has(e), $"seed {seed} step {step}"); }
                }

                Assert.AreEqual(oracle.Count, health.Count, $"seed {seed} step {step}");
            }

            for (var d = 0; d < health.Count; d++)
            {
                var e = health.EntityAt(d);
                Assert.IsTrue(world.IsAlive(e), $"seed {seed}");
                Assert.AreEqual(oracle[e], health.Get(e).Value, $"seed {seed} {e}");
                Assert.AreEqual(d, health.View().IndexOf(e), $"seed {seed} sparse/dense mismatch");
            }
        }

        [Test]
        public void Component_AccessAndChurn_DoesNotAllocate()
        {
            var e = Spawn(1);
            Action action = () =>
            {
                health.Get(e).Value++;
                health.TryGet(e, out _);
                health.Remove(e);
                health.Add(e, new Health { Value = 1 });
                health.Set(e, new Health { Value = 2 });
                var view = health.View();
                view.IndexOf(e);
                var temp = world.CreateEntity();
                health.Add(temp, default);
                world.DestroyEntity(temp);
            };
            AllocAssert.Zero(action);
        }
    }
}

using System.Collections.Generic;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class InspectionTests
    {
        private sealed class First : FlintBehaviour { }

        [FlintOrder(-1)]
        private sealed class Early : FlintBehaviour { }

        [Test]
        public void CopyComponents_GivesEveryComponentOfTheEntity_AndWritingOneBackChangesIt()
        {
            using var world = new World(8);
            var positions = world.Register<Position2D>(8);
            var velocities = world.Register<Velocity2D>(8);
            var entity = world.CreateEntity();
            velocities.Add(entity, new Velocity2D { Value = new float2(3, 4) });
            positions.Add(entity, new Position2D { Value = new float2(1, 2) });
            var copies = new List<object> { "left over" };

            world.CopyComponents(entity, copies);

            Assert.AreEqual(2, copies.Count);
            Assert.AreEqual(new float2(1, 2), ((Position2D)copies[0]).Value, "in the order the types were registered");
            Assert.AreEqual(new float2(3, 4), ((Velocity2D)copies[1]).Value);
            Assert.IsTrue(world.WriteComponent(entity, new Velocity2D { Value = new float2(5, 6) }));
            Assert.AreEqual(new float2(5, 6), velocities.Get(entity).Value);
        }

        [Test]
        public void WriteComponent_RefusesWhatTheEntityDoesNotHave()
        {
            using var world = new World(8);
            world.Register<Position2D>(8);
            var entity = world.CreateEntity();

            Assert.IsFalse(world.WriteComponent(entity, new Position2D()), "not on the entity");
            Assert.IsFalse(world.WriteComponent(entity, new Velocity2D()), "not registered");
            world.DestroyEntity(entity);
            Assert.IsFalse(world.WriteComponent(entity, new Position2D()), "dead");
            var copies = new List<object> { 1 };
            world.CopyComponents(entity, copies);
            Assert.IsEmpty(copies);
        }

        [Test]
        public void ScriptsOf_ListsTheBehavioursOfAnEntityInTheOrderTheyRun()
        {
            using var world = new World(8);
            using var scene = new BehaviourScene(world, 8);
            var entity = scene.Create(0);
            var first = scene.Add<First>(entity);
            var early = scene.Add<Early>(entity);
            var found = new List<FlintBehaviour> { first, first };

            scene.ScriptsOf(entity, found);

            CollectionAssert.AreEqual(new FlintBehaviour[] { early, first }, found);
            scene.ScriptsOf(Entity.Null, found);
            Assert.IsEmpty(found);
        }
    }
}

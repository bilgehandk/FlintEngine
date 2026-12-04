using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class DocsExampleHierarchyTests
    {
        [Test]
        public void Docs_HierarchyExample_CarriesTheChild()
        {
            using var world = new World(4);
            var positions = world.Register<Position2D>(4);
            var sprites = world.Register<Sprite2D>(4);

            // snippet:hierarchy
            // Once. Content can do the same with "flint.child": { "Parent": "tank", "Position": [1, 0] }.
            var children = world.Register<Child2D>(4);
            using var hierarchy = new Hierarchy2D(4);

            var tank = world.CreateEntity();
            positions.Add(tank, new Position2D { Value = new float2(5, 0) });
            sprites.Add(tank, new Sprite2D { Rotation = math.PI / 2, Scale = 1, Color = uint.MaxValue });
            var barrel = world.CreateEntity();
            positions.Add(barrel, default);
            children.Add(barrel, Child2D.Of(tank, new float2(1, 0)));

            // In every FixedStep, after whatever moves parents.
            hierarchy.Resolve(children, positions, sprites);

            // The barrel now sits above the tank, which is turned a quarter turn.
            // When parents are destroyed and their children should go with them:
            hierarchy.DestroyOrphans(world, children);
            // endsnippet

            Assert.AreEqual(5, positions.Get(barrel).Value.x, 1e-5f);
            Assert.AreEqual(1, positions.Get(barrel).Value.y, 1e-5f);
        }
    }
}

using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class HierarchyPerfTests
    {
        // 10k children in chains four deep, stored leaf first, each with a sprite.
        [Test, Performance, Category("Performance")]
        public void Hierarchy_Resolve10k()
        {
            const int count = 10000;
            using var world = new World(count + count / 4);
            using var hierarchy = new Hierarchy2D(count);
            var children = world.Register<Child2D>(count);
            var positions = world.Register<Position2D>(count + count / 4);
            var sprites = world.Register<Sprite2D>(count + count / 4);
            var sprite = new Sprite2D { Color = uint.MaxValue, Scale = 1 };
            for (var chain = 0; chain < count / 4; chain++)
            {
                var entities = new Entity[5];
                for (var i = 0; i < 5; i++)
                {
                    entities[i] = world.CreateEntity();
                    positions.Add(entities[i], new Position2D { Value = chain });
                    sprites.Add(entities[i], sprite);
                }

                for (var i = 4; i > 0; i--)
                {
                    var local = Child2D.Of(entities[i - 1], new float2(1, 0));
                    local.Rotation = 0.1f;
                    children.Add(entities[i], local);
                }
            }

            Action step = () => hierarchy.Resolve(children, positions, sprites);
            PerfGate.Measure("hierarchy.resolve.10k", 1.0, step, samples: 100);
        }
    }
}

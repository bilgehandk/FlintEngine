using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class ContentPerfTests
    {
        // A level sized load: 10k entities with a position, a velocity and a sprite.
        [Test, Performance, Category("Performance")]
        public void Content_Instantiate10k()
        {
            const int count = 10000;
            var schema = ComponentSchema.CreateStandard();
            var builder = new SceneBuilder(schema);
            for (var i = 0; i < count; i++)
            {
                var e = builder.AddEntity();
                builder.Set(e, new Position2D { Value = i });
                builder.Set(e, new Velocity2D { Value = 1 });
                builder.Set(e, new Sprite2D { Sprite = builder.Sprite("a"), Scale = 1, Color = uint.MaxValue });
            }

            var asset = SceneAsset.Load(builder.ToBytes());
            using var world = new World(count);
            world.Register<Position2D>(count);
            world.Register<Velocity2D>(count);
            world.Register<Sprite2D>(count);
            using var library = new SpriteLibrary();
            library.Add("a", new SpriteInfo { Size = 1 });
            using var template = asset.Bind(world, schema, library);
            using var created = new NativeArray<Entity>(count, Allocator.Persistent);
            var live = created;

            // Instantiate and destroy again, so every sample starts from the same empty world.
            Action cycle = () =>
            {
                var entities = template.Instantiate();
                for (var i = 0; i < count; i++) live[i] = entities[i];
                for (var i = 0; i < count; i++) world.DestroyEntity(live[i]);
            };
            PerfGate.Measure("content.instantiate.10k", budgetMs: 4.0, cycle, samples: 100);
            Assert.AreEqual(0, world.EntityCount);
        }
    }
}

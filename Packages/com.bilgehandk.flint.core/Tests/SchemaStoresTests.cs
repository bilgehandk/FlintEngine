using System;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class SchemaStoresTests
    {
        private struct Health
        {
            public int Points;
        }

        [Test]
        public void RegisterStores_GivesAWorldEverythingTheSchemaCanLoad()
        {
            var schema = ComponentSchema.CreateStandard().Add<Health>("game.health");
            using var world = new World(4);
            var positions = world.Register<Position2D>(4);
            schema.RegisterStores(world, 4);
            Assert.AreSame(positions, world.Store<Position2D>(), "an existing store is kept");
            Assert.IsNotNull(world.Store<Health>());
            Assert.IsNotNull(world.Store<Collider2D>());
            schema.RegisterStores(world, 4);

            var json = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [ { ""components"": { ""game.health"": { ""Points"": 3 } } } ] }";
            using var template = SceneAsset.Load(SceneJson.Compile(json, schema)).Bind(world, schema);
            Assert.AreEqual(3, world.Store<Health>().Get(template.Instantiate()[0]).Points);
        }

        [Test]
        public void RegisterStores_RejectsInvalidArguments()
        {
            var schema = ComponentSchema.CreateStandard();
            using var world = new World(1);
            Assert.Throws<ArgumentNullException>(() => schema.RegisterStores(null, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => schema.RegisterStores(world, -1));
        }
    }
}

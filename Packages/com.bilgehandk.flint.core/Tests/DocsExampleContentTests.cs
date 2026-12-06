using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleContentTests
    {
        // snippet:content-component
        public struct Chaser
        {
            public Entity Target;   // stored by entity name, resolved when instantiated
            public SpriteId Trail;  // stored by sprite name, resolved when bound
            public float Speed;
        }
        // endsnippet

        public struct HealthOld
        {
            public int Points;
        }

        public struct Health
        {
            public int Points;
            public int Maximum;
        }

        private static ComponentSchema Schema() => ComponentSchema.CreateStandard()
            .Add<Chaser>("game.chaser", defaults: new Chaser { Speed = 3 });

        // snippet:content-json
        private const string Level = @"{
  ""format"": ""flint.scene"",
  ""version"": 1,
  ""entities"": [
    { ""name"": ""hero"", ""components"": {
        ""flint.position"": { ""Value"": [0, 0] },
        ""flint.sprite"": { ""Sprite"": ""hero"", ""Color"": ""#FFD080"" } } },
    { ""components"": {
        ""flint.position"": { ""Value"": [4, 1] },
        ""game.chaser"": { ""Target"": ""hero"" } } }
  ]
}";
        // endsnippet

        [Test]
        public void Docs_Content_LoadsAndSavesAScene()
        {
            using var library = new SpriteLibrary();
            library.Add("hero", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            using var world = new World(64);
            var positions = world.Register<Position2D>(64);
            world.Register<Sprite2D>(64);
            var chasers = world.Register<Chaser>(64);

            // snippet:content-load
            var schema = Schema();
            byte[] bytes = SceneJson.Compile(Level, schema);        // done by the build for releases

            SceneAsset scene = SceneAsset.Load(bytes);              // verifies the whole file
            using SceneTemplate template = scene.Bind(world, schema, library); // resolves everything, changes nothing
            var first = template.Instantiate();                     // creates the entities
            var hero = first[scene.IndexOf("hero")];                // copy what you need: the array is reused
            var second = template.Instantiate(offset: new float2(20, 0)); // the same scene as a prefab
            // endsnippet

            Assert.AreEqual(4, world.EntityCount);
            Assert.IsTrue(world.IsAlive(hero));
            Assert.AreEqual(second[0], chasers.Get(second[1]).Target, "each instance refers to its own hero");
            Assert.AreEqual(new float2(20, 0), positions.Get(second[0]).Value);
            Assert.AreEqual(3f, chasers.Get(second[1]).Speed);

            using var entities = new NativeArray<Entity>(2, Allocator.Temp);
            var save = entities;
            save[0] = second[0];
            save[1] = second[1];
            // snippet:content-save
            byte[] saved = SceneBuilder.Capture(world, schema, save, library).ToBytes();
            // endsnippet
            Assert.AreEqual(2, SceneAsset.Load(saved).EntityCount);
        }

        [Test]
        public void Docs_Content_MigratesOldData()
        {
            var old = new ComponentSchema().Add<HealthOld>("game.health");
            var builder = new SceneBuilder(old);
            builder.Set(builder.AddEntity(), new HealthOld { Points = 40 });
            var oldBytes = builder.ToBytes();

            // snippet:content-migrate
            var schema = new ComponentSchema()
                .Add<Health>("game.health", version: 2)
                .Migrate<HealthOld, Health>("game.health", fromVersion: 1,
                    upgrade: v1 => new Health { Points = v1.Points, Maximum = 100 });
            // endsnippet

            using var world = new World(1);
            var health = world.Register<Health>(1);
            using var template = SceneAsset.Load(oldBytes).Bind(world, schema);
            var entity = template.Instantiate()[0];
            Assert.AreEqual(40, health.Get(entity).Points);
            Assert.AreEqual(100, health.Get(entity).Maximum);
        }
    }
}

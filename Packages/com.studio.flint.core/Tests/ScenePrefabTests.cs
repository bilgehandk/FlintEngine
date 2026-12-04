using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // Scenes that link to prefabs: the file keeps only what differs, compiling puts the two together.
    public sealed class ScenePrefabTests
    {
        private const string Coin = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
          { ""name"": ""coin"", ""components"": {
              ""flint.position"": { ""Value"": [9, 9] },
              ""flint.child"": { ""Parent"": ""coin"", ""Scale"": [2, 2] },
              ""flint.sprite"": { ""Sprite"": ""gold"", ""Layer"": 3 } } } ] }";

        private static Func<string, string> Files(string coin = Coin) => name => name == "coin" ? coin : null;

        private static string Scene(string entity) =>
            @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [ " + entity + " ] }";

        private static void Load(string json, Action<World, Entity> check, Func<string, string> prefabs = null)
        {
            var schema = ComponentSchema.CreateStandard();
            using var world = new World(4);
            schema.RegisterStores(world, 4);
            var scene = SceneAsset.Load(SceneJson.Compile(json, schema, prefabs ?? Files()));
            using var sprites = new SpriteLibrary();
            sprites.Add("gold", new SpriteInfo { Size = 1 });
            using var template = scene.Bind(world, schema, sprites);
            check(world, template.Instantiate()[0]);
        }

        [Test]
        public void ALinkedEntity_HasWhatThePrefabHas() =>
            Load(Scene(@"{ ""name"": ""a"", ""prefab"": ""coin"" }"), (world, entity) =>
            {
                Assert.AreEqual(new float2(9, 9), world.Store<Position2D>().Get(entity).Value);
                Assert.AreEqual(3, world.Store<Sprite2D>().Get(entity).Layer);
            });

        [Test]
        public void WrittenFields_LieOverThePrefabs_OneByOne() =>
            Load(Scene(@"{ ""prefab"": ""coin"", ""components"": {
                ""flint.sprite"": { ""Layer"": 7 }, ""flint.velocity"": { ""Value"": [1, 0] } } }"), (world, entity) =>
            {
                var sprite = world.Store<Sprite2D>().Get(entity);
                Assert.AreEqual(7, sprite.Layer);
                Assert.AreEqual(uint.MaxValue, sprite.Color);
                Assert.AreNotEqual(default(SpriteId), sprite.Sprite);
                Assert.AreEqual(new float2(1, 0), world.Store<Velocity2D>().Get(entity).Value);
            });

        [Test]
        public void RemovedComponents_AreLeftOut() =>
            Load(Scene(@"{ ""prefab"": ""coin"", ""removed"": [ ""flint.sprite"" ] }"), (world, entity) =>
            {
                Assert.IsFalse(world.Store<Sprite2D>().Has(entity));
                Assert.IsTrue(world.Store<Position2D>().Has(entity));
            });

        [Test]
        public void APrefabsReferenceToItself_MeansTheCopy() =>
            Load(Scene(@"{ ""prefab"": ""coin"" }"), (world, entity) =>
                Assert.AreEqual(entity, world.Store<Child2D>().Get(entity).Parent));

        [Test]
        public void APrefabsReferenceToSomethingElse_IsEmpty() =>
            Load(Scene(@"{ ""name"": ""other"", ""prefab"": ""coin"" }"), (world, entity) =>
                Assert.AreEqual(Entity.Null, world.Store<Child2D>().Get(entity).Parent),
                Files(Coin.Replace(@"""Parent"": ""coin""", @"""Parent"": ""other""")));

        [TestCase(@"{ ""prefab"": ""gem"" }", "no prefab 'gem'")]
        [TestCase(@"{ ""prefab"": ""../coin"" }", "not a prefab name")]
        [TestCase(@"{ ""prefab"": 3 }", "not a prefab name")]
        [TestCase(@"{ ""removed"": [ ""flint.sprite"" ] }", "only an entity with a prefab")]
        [TestCase(@"{ ""prefab"": ""coin"", ""removed"": ""flint.sprite"" }", "array of component keys")]
        [TestCase(@"{ ""prefab"": ""coin"", ""removed"": [ ""flint.sprite"" ], ""components"": { ""flint.sprite"": {} } }", "both written and removed")]
        public void Mistakes_AreNamed(string entity, string message)
        {
            var error = Assert.Throws<FlintAssetException>(() => SceneJson.Compile(Scene(entity), ComponentSchema.CreateStandard(), Files()));
            StringAssert.Contains(message, error.Message);
        }

        [Test]
        public void APrefabFile_HoldsOneEntity_AndLinksToNoOther()
        {
            var schema = ComponentSchema.CreateStandard();
            var linked = Scene(@"{ ""prefab"": ""coin"" }");
            var two = Scene("{}, {}");
            var error = Assert.Throws<FlintAssetException>(() => SceneJson.Compile(linked, schema, name => two));
            StringAssert.Contains("holds one entity", error.Message);
            error = Assert.Throws<FlintAssetException>(() => SceneJson.Compile(linked, schema, name => linked));
            StringAssert.Contains("unknown key 'prefab'", error.Message);
            error = Assert.Throws<FlintAssetException>(() => SceneJson.Compile(linked, schema));
            StringAssert.Contains("no prefab 'coin'", error.Message);
        }

        [Test]
        public void PrefabsInAFolder_AreReadByName()
        {
            var folder = System.IO.Path.GetFullPath(System.IO.Path.Combine("Temp", "FlintScenePrefabs", Guid.NewGuid().ToString("N")));
            System.IO.Directory.CreateDirectory(folder);
            try
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "coin.prefab.json"), Coin);
                var prefabs = SceneJson.PrefabsIn(folder);
                Assert.AreEqual(Coin, prefabs("coin"));
                Assert.IsNull(prefabs("gem"));
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }
    }
}

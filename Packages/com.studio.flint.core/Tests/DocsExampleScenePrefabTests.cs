using System.IO;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class DocsExampleScenePrefabTests
    {
        [Test]
        public void Docs_ScenePrefabExample_Compiles()
        {
            var schema = ComponentSchema.CreateStandard();
            var folder = Path.GetFullPath("Temp/FlintDocsPrefab");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "coin.prefab.json"), @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""coin"", ""components"": { ""flint.position"": {}, ""flint.velocity"": { ""Value"": [0, 1] } } } ] }");

            // snippet:scene-prefab
            // A scene entity that links to coin.prefab.json: it has the prefab's components, its own position,
            // and no velocity.
            var scene = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""a"", ""prefab"": ""coin"",
                ""components"": { ""flint.position"": { ""Value"": [4, 1] } },
                ""removed"": [ ""flint.velocity"" ] } ] }";

            // The content compiler does this for every scene, with the folder it compiles.
            var bytes = SceneJson.Compile(scene, schema, SceneJson.PrefabsIn(folder));
            // endsnippet

            using var world = new World(4);
            schema.RegisterStores(world, 4);
            using var template = SceneAsset.Load(bytes).Bind(world, schema);
            template.Instantiate();
            Assert.AreEqual(1, world.Store<Position2D>().Count);
            Assert.AreEqual(0, world.Store<Velocity2D>().Count);
            Directory.Delete(folder, true);
        }
    }
}

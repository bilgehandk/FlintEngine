using System;
using System.IO;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    // Named sorting layers: a project names its layer values once, scenes refer to the names.
    public sealed class SortingLayersTests
    {
        private const string File = @"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [
          { ""name"": ""Background"", ""value"": -100 },
          { ""name"": ""Actors"", ""value"": 0 },
          { ""name"": ""Effects"", ""value"": 32000 } ] }";

        [TestCase("Background", -100)]
        [TestCase("Actors", 0)]
        [TestCase("Actors+2", 2)]
        [TestCase("Background-5", -105)]
        [TestCase("Effects+767", 32767)]
        public void ANameWithAnOrder_IsALayerValue(string text, int expected)
        {
            Assert.IsTrue(SortingLayers.Parse(File).TryResolve(text, out var value));
            Assert.AreEqual(expected, value);
        }

        [TestCase("actors")]
        [TestCase("Actors+")]
        [TestCase("Actors+x")]
        [TestCase("Actors + 1")]
        [TestCase("Effects+768")]
        [TestCase("Background+99999999999")]
        [TestCase("")]
        [TestCase(null)]
        public void OtherTexts_AreNot(string text) => Assert.IsFalse(SortingLayers.Parse(File).TryResolve(text, out _));

        [TestCase(@"{ ""format"": ""flint.scene"", ""version"": 1, ""layers"": [] }")]
        [TestCase(@"{ ""format"": ""flint.layers"", ""version"": 2, ""layers"": [] }")]
        [TestCase(@"{ ""format"": ""flint.layers"", ""version"": 1 }")]
        [TestCase(@"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [], ""more"": 1 }")]
        [TestCase(@"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [ { ""name"": ""a"" } ] }")]
        [TestCase(@"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [ { ""name"": """", ""value"": 1 } ] }")]
        [TestCase(@"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [ { ""name"": ""a+b"", ""value"": 1 } ] }")]
        [TestCase(@"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [ { ""name"": ""a-b"", ""value"": 1 } ] }")]
        [TestCase(@"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [ { ""name"": ""a"", ""value"": 40000 } ] }")]
        [TestCase(@"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [ { ""name"": ""a"", ""value"": 1 }, { ""name"": ""a"", ""value"": 2 } ] }")]
        public void ABrokenFile_IsRefused(string json) => Assert.Throws<FlintAssetException>(() => SortingLayers.Parse(json));

        [Test]
        public void TheList_IsInTheOrderItWasWritten()
        {
            var layers = SortingLayers.Parse(File);

            Assert.AreEqual("Background", layers.Items[0].Name);
            Assert.AreEqual(32000, layers.Items[2].Value);
            Assert.AreEqual(0, SortingLayers.None.Items.Count);
        }

        [Test]
        public void AFolder_WithoutTheFile_HasNoLayers_AndABrokenFileIsNamed()
        {
            var folder = Path.Combine(Path.GetTempPath(), "flint-layers-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                Assert.AreEqual(0, SortingLayers.In(folder).Items.Count);
                System.IO.File.WriteAllText(Path.Combine(folder, SortingLayers.FileName), File);
                Assert.AreEqual(3, SortingLayers.In(folder).Items.Count);
                System.IO.File.WriteAllText(Path.Combine(folder, SortingLayers.FileName), "{");
                var error = Assert.Throws<FlintAssetException>(() => SortingLayers.In(folder));
                StringAssert.Contains(SortingLayers.FileName, error.Message);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static string Scene(string layer) => @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
          { ""components"": { ""flint.sprite"": { ""Layer"": " + layer + @" } } } ] }";

        private static short LayerOf(byte[] bytes)
        {
            var schema = ComponentSchema.CreateStandard();
            using var world = new World(4);
            schema.RegisterStores(world, 4);
            using var template = SceneAsset.Load(bytes).Bind(world, schema);
            return world.Store<Sprite2D>().Get(template.Instantiate()[0]).Layer;
        }

        [Test]
        public void AScene_MayNameItsLayers()
        {
            var schema = ComponentSchema.CreateStandard();
            var layers = SortingLayers.Parse(File);

            var named = SceneJson.Compile(Scene(@"""Background+1"""), schema, layers: layers);

            Assert.AreEqual(-99, LayerOf(named));
            CollectionAssert.AreEqual(SceneJson.Compile(Scene("-99"), schema), named, "the binary has only the number");
        }

        [Test]
        public void APrefab_MayNameItsLayersToo()
        {
            var prefab = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""components"": { ""flint.sprite"": { ""Layer"": ""Effects"" } } } ] }";
            var scene = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [ { ""prefab"": ""spark"" } ] }";

            var bytes = SceneJson.Compile(scene, ComponentSchema.CreateStandard(), _ => prefab, SortingLayers.Parse(File));

            Assert.AreEqual(32000, LayerOf(bytes));
        }

        [Test]
        public void AnUnknownLayer_IsAnError_ThatSaysWhere()
        {
            var schema = ComponentSchema.CreateStandard();

            var error = Assert.Throws<FlintAssetException>(() => SceneJson.Compile(Scene(@"""Sky"""), schema, layers: SortingLayers.Parse(File)));

            StringAssert.Contains("Sky", error.Message);
            StringAssert.Contains("Layer", error.Message);
            Assert.Throws<FlintAssetException>(() => SceneJson.Compile(Scene(@"""Actors"""), schema), "no layers at all");
        }
    }
}

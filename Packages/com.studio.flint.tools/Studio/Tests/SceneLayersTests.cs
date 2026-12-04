using System;
using System.IO;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    // Named sorting layers, slices and masks in a scene being edited.
    public sealed class SceneLayersTests
    {
        private const string Layers = @"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [
          { ""name"": ""Back"", ""value"": -10 }, { ""name"": ""Front"", ""value"": 5 } ] }";

        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.GetFullPath(Path.Combine("Temp", "FlintSceneLayers", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(folder);
            File.WriteAllText(LayersPath, Layers);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        private string LayersPath => Path.Combine(folder, SortingLayers.FileName);

        private StudioSession Session(string entities)
        {
            var path = Path.Combine(folder, "level.scene.json");
            File.WriteAllText(path, @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [" + entities + "] }");
            return StudioSession.Open(path, ComponentSchema.CreateStandard());
        }

        private const string Named =
            @"{ ""name"": ""a"", ""components"": { ""flint.position"": {}, ""flint.sprite"": { ""Sprite"": ""s"", ""Layer"": ""Front+1"" } } }";

        private static void SetLayer(StudioSession s, SceneValue value) =>
            s.Document.Change("Layer", edit => edit.Set(s.Document.Entities[0].Id, "flint.sprite", "Layer", value));

        private static int Drawn(StudioSession s)
        {
            Assert.IsTrue(ScenePicker.TryReadSprite(s.Document, s.Document.Entities[0].Id, out _, out var sprite, out _));
            return sprite.Layer;
        }

        [Test]
        public void ANamedLayer_IsKept_AndDrawnAsItsValue()
        {
            var s = Session(Named);

            Assert.AreEqual(6, Drawn(s));
            StringAssert.Contains(@"""Layer"": ""Front+1""", s.Document.ToJson());
            Assert.AreEqual(2, s.Document.Layers.Items.Count);
            s.Document.Compile();
            SetLayer(s, SceneValue.Text("Back"));
            Assert.AreEqual(-10, Drawn(s));
            SetLayer(s, SceneValue.Number(3));
            Assert.AreEqual(3, Drawn(s));
        }

        [Test]
        public void AnUnknownLayer_IsRefused()
        {
            var s = Session(Named);
            var before = s.Document.ToJson();

            Assert.Throws<FlintAssetException>(() => SetLayer(s, SceneValue.Text("Sky")));

            Assert.AreEqual(before, s.Document.ToJson());
        }

        [Test]
        public void APrefabFile_MayNameALayer()
        {
            var prefab = Path.Combine(folder, "mark.prefab.json");
            File.WriteAllText(prefab, @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""components"": { ""flint.position"": {}, ""flint.sprite"": { ""Sprite"": ""s"", ""Layer"": ""Front"" } } } ] }");
            var s = Session(string.Empty);

            s.AddPrefab(prefab, 0, 0);

            Assert.AreEqual(5, Drawn(s));
        }

        [Test]
        public void ChangedValues_AreFollowed_AndABrokenFileKeepsTheLastOnes()
        {
            var s = Session(Named);
            var changes = 0;
            s.Document.Changed += () => changes++;
            File.WriteAllText(LayersPath, Layers.Replace(@"""value"": 5", @"""value"": 20"));

            s.Document.RefreshPrefabs();

            Assert.AreEqual(21, Drawn(s));
            Assert.AreEqual(1, changes);
            File.WriteAllText(LayersPath, "{");
            s.Document.RefreshPrefabs();
            Assert.AreEqual(21, Drawn(s));
        }

        [Test]
        public void TheEditedList_IsSaved_AndReadBack()
        {
            var layers = LayerDocument.Load(folder);

            layers.Add("Mid \"x\"", 1);
            layers.SetValue(0, -20);
            layers.Rename(1, "Top");
            Assert.IsTrue(layers.IsDirty);
            layers.Save(LayersPath);

            Assert.IsFalse(layers.IsDirty);
            var read = SortingLayers.In(folder);
            Assert.AreEqual(3, read.Items.Count);
            Assert.AreEqual(-20, read.Items[0].Value);
            Assert.AreEqual("Top", read.Items[1].Name);
            Assert.AreEqual("Mid \"x\"", read.Items[2].Name);
            layers.Undo();
            Assert.AreEqual("Front", layers.Items[1].Name);
            layers.Redo();
            layers.Remove(2);
            Assert.AreEqual(2, layers.Items.Count);
        }

        [Test]
        public void AFolderWithoutLayers_StartsEmpty()
        {
            File.Delete(LayersPath);

            var layers = LayerDocument.Load(folder);

            Assert.AreEqual(0, layers.Items.Count);
            Assert.IsFalse(layers.IsDirty);
            layers.Add("Only", 0);
            layers.Save(LayersPath);
            Assert.AreEqual(1, SortingLayers.In(folder).Items.Count);
        }

        [TestCase("")]
        [TestCase("a+1")]
        [TestCase("Front")]
        public void ABadName_IsRefused(string name)
        {
            var layers = LayerDocument.Load(folder);

            Assert.Throws<FlintAssetException>(() => layers.Add(name, 0));
            Assert.Throws<FlintAssetException>(() => layers.Rename(0, name));

            Assert.IsFalse(layers.IsDirty);
        }

        [Test]
        public void ALayerThatFilesName_CannotBeRenamedOrRemoved()
        {
            Session(Named);
            var layers = LayerDocument.Load(folder);

            var error = Assert.Throws<FlintAssetException>(() => layers.Remove(1));
            StringAssert.Contains("level.scene.json", error.Message);
            Assert.Throws<FlintAssetException>(() => layers.Rename(1, "Top"));
            layers.SetValue(1, 9);
            layers.Remove(0);
            Assert.AreEqual(1, layers.Items.Count);
        }

        [Test]
        public void ALayer_IsReadAndWritten_AsANameAndAnOrder()
        {
            var s = Session(Named);

            Assert.AreEqual(("Front", 1), SceneLayer.Read(SceneValue.Text("Front+1")));
            Assert.AreEqual(("Back", -2), SceneLayer.Read(SceneValue.Text("Back-2")));
            Assert.AreEqual(("Back", 0), SceneLayer.Read(SceneValue.Text("Back")));
            Assert.AreEqual(((string)null, 7), SceneLayer.Read(SceneValue.Number(7)));
            Assert.AreEqual(SceneValue.Text("Front+2"), SceneLayer.Write("Front", 2));
            Assert.AreEqual(SceneValue.Text("Front-2"), SceneLayer.Write("Front", -2));
            Assert.AreEqual(SceneValue.Text("Front"), SceneLayer.Write("Front", 0));
            Assert.AreEqual(SceneValue.Number(4), SceneLayer.Write(null, 4));
            Assert.AreEqual(2, s.Document.Layers.Items.Count);
        }

        [Test]
        public void ASlicedSprite_CoversItsSize_InTheSceneView()
        {
            var s = Session(@"{ ""components"": { ""flint.position"": {}, ""flint.sprite"": { ""Sprite"": ""s"" },
                ""flint.sliced"": { ""Size"": [6, 2], ""Border"": 0.25 } } }");
            Func<string, SpriteInfo?> sprites = _ => new SpriteInfo { Size = 1, Pivot = 0.5f };

            Assert.IsTrue(ScenePicker.TryBounds(s.Document, sprites, s.Document.Entities[0].Id, 0.1f, out var bounds));

            Assert.AreEqual(new float2(-3, -1), bounds.Min);
            Assert.AreEqual(s.Document.Entities[0].Id, ScenePicker.Pick(s.Document, sprites, new float2(2.9f, 0), 0.1f));
        }
    }
}

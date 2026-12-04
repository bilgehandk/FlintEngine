using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    // Placed prefabs stay linked: the scene keeps what differs, and follows the prefab in everything else.
    public sealed class PrefabLinkTests
    {
        private const string Coin = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
          { ""name"": ""coin"", ""components"": { ""flint.position"": { ""Value"": [9, 9] }, ""flint.sprite"": { ""Sprite"": ""gold"", ""Layer"": 3 } } } ] }";

        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.GetFullPath(Path.Combine("Temp", "FlintPrefabLinks", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(folder);
            File.WriteAllText(CoinPath, Coin);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        private string CoinPath => Path.Combine(folder, "coin.prefab.json");

        private StudioSession Session(string entities = "")
        {
            var path = Path.Combine(folder, "level.scene.json");
            File.WriteAllText(path, @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [" + entities + "] }");
            return StudioSession.Open(path, ComponentSchema.CreateStandard());
        }

        private StudioSession Placed(out int id, int count = 1)
        {
            var session = Session();
            for (var i = 0; i < count; i++) session.AddPrefab(CoinPath, i, 0);
            id = session.Document.Entities[0].Id;
            return session;
        }

        private static double Layer(StudioSession s, int id) => s.Document.Get(id, "flint.sprite", "Layer").AsNumber();

        private static void SetLayer(StudioSession s, int id, int layer) =>
            s.Document.Change("Layer", edit => edit.Set(id, "flint.sprite", "Layer", SceneValue.Number(layer)));

        private void ChangeThePrefab(string from, string to) => File.WriteAllText(CoinPath, Coin.Replace(from, to));

        [Test]
        public void APlacedPrefab_IsWrittenAsALink_WithItsPlaceOnly()
        {
            var s = Placed(out var id);

            Assert.AreEqual("coin", s.Document.Find(id).Prefab);
            StringAssert.Contains(@"{""name"": ""coin"", ""prefab"": ""coin"", ""components"": {""flint.position"": {""Value"": [0, 0]}}}", s.Document.ToJson());
            Assert.AreEqual(3, Layer(s, id));
            s.Document.Compile();
        }

        [Test]
        public void OnlyWhatDiffers_IsWritten_AndMarked()
        {
            var s = Placed(out var id);

            SetLayer(s, id, 8);

            StringAssert.Contains(@"""flint.sprite"": {""Layer"": 8}", s.Document.ToJson());
            Assert.IsTrue(s.Document.IsOverridden(id, "flint.sprite", "Layer"));
            Assert.IsFalse(s.Document.IsOverridden(id, "flint.sprite", "Sprite"));
            Assert.IsFalse(s.Document.IsOverridden(id, "flint.position", "Value"), "where it stands is its own");

            SetLayer(s, id, 3);

            StringAssert.DoesNotContain("flint.sprite", s.Document.ToJson());
        }

        [Test]
        public void TheCopies_FollowThePrefab_ExceptWhereTheyDiffer()
        {
            var s = Placed(out var first, 2);
            var second = s.Document.Entities[1].Id;
            SetLayer(s, second, 8);

            ChangeThePrefab(@"""Layer"": 3", @"""Layer"": 5");
            s.Document.RefreshPrefabs();

            Assert.AreEqual(5, Layer(s, first));
            Assert.AreEqual(8, Layer(s, second));
        }

        [Test]
        public void ASavedScene_OpensAsItWas()
        {
            var s = Placed(out var id);
            SetLayer(s, id, 8);
            s.Save();

            var again = StudioSession.Open(s.Path, ComponentSchema.CreateStandard());

            Assert.AreEqual(File.ReadAllText(s.Path), again.Document.ToJson());
            Assert.IsFalse(again.Document.IsDirty);
            Assert.AreEqual(8, Layer(again, again.Document.Entities[0].Id));
            Assert.AreEqual("gold", again.Document.Get(again.Document.Entities[0].Id, "flint.sprite", "Sprite").AsText());
        }

        [Test]
        public void ARemovedComponent_StaysRemoved_AndCanComeBack()
        {
            var s = Placed(out var id);

            s.Document.Change("Remove", edit => edit.RemoveComponent(id, "flint.sprite"));

            StringAssert.Contains(@"""removed"": [""flint.sprite""]", s.Document.ToJson());
            CollectionAssert.AreEqual(new[] { "flint.sprite" }, s.Document.RemovedFromPrefab(id));
            s.Document.Change("Restore", edit => edit.AddComponent(id, "flint.sprite"));
            Assert.AreEqual(3, Layer(s, id));
            Assert.IsEmpty(s.Document.RemovedFromPrefab(id));
        }

        [Test]
        public void ResettingAField_TakesThePrefabsValueAgain()
        {
            var s = Placed(out var id);
            SetLayer(s, id, 8);
            s.Select(id);

            Assert.IsTrue(s.IsWritten("flint.sprite", "Layer"));
            s.ResetOnSelection("flint.sprite", "Layer");

            Assert.AreEqual(3, Layer(s, id));
            Assert.IsFalse(s.IsWritten("flint.sprite", "Layer"));
        }

        [Test]
        public void Reverting_DropsEveryDifference_ButThePlace()
        {
            var s = Placed(out var id);
            s.Document.Change("Change", edit =>
            {
                edit.Set(id, "flint.position", "Value", SceneValue.Vector(4, 4));
                edit.Set(id, "flint.sprite", "Layer", SceneValue.Number(8));
                edit.AddComponent(id, "flint.velocity");
            });
            Assert.IsTrue(s.Document.IsAdded(id, "flint.velocity"));
            s.Select(id);

            s.RevertSelectionToPrefab();

            Assert.AreEqual(3, Layer(s, id));
            Assert.IsNull(s.Document.Find(id).Component("flint.velocity"));
            CollectionAssert.AreEqual(new[] { 4f, 4f }, s.Document.Get(id, "flint.position", "Value").AsVector(2));
        }

        [Test]
        public void Applying_WritesThePrefab_AndTheOtherCopiesFollow()
        {
            var s = Placed(out var first, 2);
            var second = s.Document.Entities[1].Id;
            SetLayer(s, first, 8);

            s.ApplyToPrefab(first);

            Assert.AreEqual(8, Layer(s, second));
            Assert.IsFalse(s.Document.IsOverridden(first, "flint.sprite", "Layer"));
            var prefab = SceneDocument.Parse(File.ReadAllText(CoinPath), ComponentSchema.CreateStandard());
            Assert.AreEqual("coin", prefab.Entities.Single().Name);
            CollectionAssert.AreEqual(new[] { 9f, 9f }, prefab.Get(prefab.Entities[0].Id, "flint.position", "Value").AsVector(2),
                "the place of one copy does not become the prefab's");
        }

        [Test]
        public void Unpacking_WritesEverything_AndFollowsNoMore()
        {
            var s = Placed(out var id);
            s.Select(id);

            s.UnpackSelection();
            ChangeThePrefab(@"""Layer"": 3", @"""Layer"": 5");
            s.Document.RefreshPrefabs();

            Assert.IsNull(s.Document.Find(id).Prefab);
            Assert.AreEqual(3, Layer(s, id));
            StringAssert.Contains(@"""Sprite"": ""gold""", s.Document.ToJson());
        }

        [Test]
        public void Duplicating_KeepsTheLink()
        {
            var s = Placed(out var id);
            SetLayer(s, id, 8);
            s.Select(id);

            s.DuplicateSelection();

            var copy = s.Document.Find(s.Selection.Single());
            Assert.AreEqual("coin", copy.Prefab);
            Assert.AreEqual("coin 2", copy.Name);
            Assert.AreEqual(8, Layer(s, copy.Id));
        }

        [Test]
        public void LinkingAnEntity_ToThePrefabJustSavedFromIt_LeavesOnlyItsPlace()
        {
            var s = Session(@"{ ""name"": ""gem"", ""components"": { ""flint.position"": { ""Value"": [1, 1] }, ""flint.sprite"": { ""Sprite"": ""a"" } } }");
            var id = s.Document.Entities[0].Id;

            s.LinkToPrefab(id, s.SavePrefab(id, folder));

            Assert.AreEqual("gem", s.Document.Find(id).Prefab);
            StringAssert.DoesNotContain("flint.sprite", s.Document.ToJson());
            Assert.AreEqual("a", s.Document.Get(id, "flint.sprite", "Sprite").AsText());
        }

        [Test]
        public void AParentFromAPrefab_CarriesItsChildren_WhenThePrefabGrows()
        {
            var s = Session(@"{ ""name"": ""tip"", ""components"": { ""flint.position"": { ""Value"": [1, 0] } } }");
            var tip = s.Document.Entities[0].Id;
            s.AddPrefab(CoinPath, 0, 0);
            s.SetParent(tip, s.Selection.Single());

            ChangeThePrefab(@"""Layer"": 3", @"""Layer"": 3, ""Scale"": [2, 2]");
            s.Document.RefreshPrefabs();

            CollectionAssert.AreEqual(new[] { 2f, 0f }, s.Document.Get(tip, "flint.position", "Value").AsVector(2));
        }

        [Test]
        public void AMissingPrefab_IsNamed_AndOneThatDisappears_KeepsItsLastLook()
        {
            var error = Assert.Throws<FlintAssetException>(() => Session(@"{ ""prefab"": ""gem"" }"));
            StringAssert.Contains("gem", error.Message);
            var s = Placed(out var id);

            File.Delete(CoinPath);
            s.Document.RefreshPrefabs();

            Assert.AreEqual(3, Layer(s, id));
            Assert.Throws<FlintAssetException>(() => s.Document.Compile());
        }

        [Test]
        public void PrefabsOfAnotherFolder_AreRefused()
        {
            var s = Placed(out _);
            var other = Path.Combine(folder, "elsewhere");
            Directory.CreateDirectory(other);
            File.Copy(CoinPath, Path.Combine(other, "coin.prefab.json"));

            Assert.Throws<FlintAssetException>(() => s.AddPrefab(Path.Combine(other, "coin.prefab.json"), 0, 0));
        }
    }
}

using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    // Prefabs: one entity in a file of its own, placed into scenes and spawned by games.
    public sealed class PrefabTests
    {
        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.GetFullPath(Path.Combine("Temp", "FlintPrefabs", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        private static StudioSession Session() => new StudioSession(SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""coin"", ""components"": { ""flint.position"": { ""Value"": [1, 2] }, ""flint.sprite"": { ""Sprite"": ""gold"", ""Layer"": 3 } } },
              { ""components"": { ""flint.position"": { ""Value"": [0, 0] } } } ] }", ComponentSchema.CreateStandard()));

        private static int First(StudioSession s) => s.Document.Entities[0].Id;

        [Test]
        public void SavingAPrefab_WritesTheEntityAsASceneOfItsOwn()
        {
            var session = Session();

            var path = session.SavePrefab(First(session), folder);

            Assert.AreEqual("coin.prefab.json", Path.GetFileName(path));
            var written = SceneDocument.Parse(File.ReadAllText(path), ComponentSchema.CreateStandard());
            Assert.AreEqual("coin", written.Entities.Single().Name);
            Assert.AreEqual("gold", written.Get(written.Entities[0].Id, "flint.sprite", "Sprite").AsText());
            Assert.IsFalse(session.Document.IsDirty, "the scene did not change");
        }

        [Test]
        public void SavingAgain_NeedsToBeAskedFor_AndAnUnnamedEntityGetsAPlainName()
        {
            var session = Session();
            var path = session.SavePrefab(First(session), folder);

            Assert.AreEqual(path, session.PrefabPath(First(session), folder));
            Assert.Throws<FlintAssetException>(() => session.SavePrefab(First(session), folder));
            session.Document.Change("Move", edit => edit.Set(First(session), "flint.position", "Value", SceneValue.Vector(7, 7)));
            session.SavePrefab(First(session), folder, true);
            StringAssert.Contains("[7, 7]", File.ReadAllText(path));
            Assert.AreEqual("prefab.prefab.json", Path.GetFileName(session.SavePrefab(session.Document.Entities[1].Id, folder)));
            Assert.Throws<FlintAssetException>(() => session.SavePrefab(999, folder));
        }

        [Test]
        public void PlacingAPrefab_AddsACopyUnderAFreeName_AsOneStep_AndSelectsIt()
        {
            var session = Session();
            var path = session.SavePrefab(First(session), folder);

            session.AddPrefab(path, 5, -1);
            session.AddPrefab(path, 6, -1);

            CollectionAssert.AreEqual(new[] { "coin", "", "coin 2", "coin 3" }, session.Document.Entities.Select(e => e.Name));
            var placed = session.Selection.Single();
            CollectionAssert.AreEqual(new[] { 6f, -1f }, session.Document.Get(placed, "flint.position", "Value").AsVector(2));
            Assert.AreEqual(3, session.Document.Get(placed, "flint.sprite", "Layer").AsNumber());
            session.Undo();
            Assert.AreEqual(3, session.Document.Entities.Count);
        }

        [Test]
        public void References_ToTheEntityItselfFollowIt_AndToOthersAreLeftEmpty()
        {
            var schema = ComponentSchema.CreateStandard().Add<Leash>("test.leash");
            var session = new StudioSession(SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""dog"", ""components"": { ""test.leash"": { ""Self"": ""dog"", ""Owner"": ""man"" } } },
              { ""name"": ""man"" } ] }", schema));

            var path = session.SavePrefab(First(session), folder);
            session.AddPrefab(path, 0, 0);

            var copy = session.Selection.Single();
            Assert.AreEqual("dog 2", session.Document.Get(copy, "test.leash", "Self").AsText());
            Assert.IsNull(session.Document.Get(copy, "test.leash", "Owner").AsText());
            Assert.IsNotNull(session.Document.Get(copy, "flint.position", "Value"), "it was given the position it was placed at");
        }

        [Test]
        public void APrefabFile_HoldsExactlyOneEntity()
        {
            var session = Session();
            var path = Path.Combine(folder, "two.prefab.json");
            File.WriteAllText(path, session.Document.ToJson());

            Assert.Throws<FlintAssetException>(() => session.AddPrefab(path, 0, 0));
            Assert.AreEqual(2, session.Document.Entities.Count);
        }

        [Test]
        public void Assets_ListPrefabs_WithThePictureTheyWear()
        {
            var session = Session();
            session.SavePrefab(First(session), folder);
            File.WriteAllText(Path.Combine(folder, "broken.prefab.json"), "{");

            var all = AssetCatalog.Scan(folder);

            CollectionAssert.AreEqual(new[] { "Prefab broken", "Prefab coin" }, all.Select(a => $"{a.Kind} {a.Name}"));
            Assert.IsNotNull(all[0].Problem);
            Assert.AreEqual("gold", all[1].Picture);
        }

        [Test]
        public void HiddenEntities_AreRememberedUntilShownAgain_AndNeitherDrawnNorPicked()
        {
            var session = Session();
            var changes = 0;
            session.Changed += () => changes++;
            var coin = First(session);
            Flint.Core.SpriteInfo? Info(string name) => new Flint.Core.SpriteInfo { Size = 1, Pivot = 0.5f };
            Assert.AreEqual(coin, ScenePicker.Pick(session.Document, Info, new float2(1, 2), 0.2f, null, session.IsHidden));

            session.ToggleHidden(coin);

            Assert.IsTrue(session.IsHidden(coin));
            Assert.IsTrue(session.AnyHidden);
            Assert.AreEqual(-1, ScenePicker.Pick(session.Document, Info, new float2(1, 2), 0.2f, null, session.IsHidden));
            Assert.IsEmpty(ScenePicker.PickArea(session.Document, Info, new Rect2D(new float2(0.5f, 1.5f), new float2(1.5f, 2.5f)), 0.2f, null, session.IsHidden));
            Assert.IsFalse(session.Document.IsDirty, "hiding is for the editor only");
            session.ShowAll();
            Assert.IsFalse(session.AnyHidden);
            session.ShowAll();
            session.ToggleHidden(999);
            Assert.AreEqual(2, changes);
        }

        private struct Leash
        {
            public Entity Self;
            public Entity Owner;
        }
    }
}

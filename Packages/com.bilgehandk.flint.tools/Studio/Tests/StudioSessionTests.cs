using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class StudioSessionTests
    {
        private const string Position = "flint.position";
        private const string Sprite = "flint.sprite";

        private static StudioSession Session() => new StudioSession(SceneDocument.Parse(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""a"", ""components"": { ""flint.position"": { ""Value"": [1, 1] }, ""flint.sprite"": { ""Sprite"": ""box"" } } },
              { ""name"": ""b"", ""components"": { ""flint.position"": { ""Value"": [2, 1] } } },
              { ""name"": ""c"" } ] }", ComponentSchema.CreateStandard()));

        private static int Id(StudioSession s, string name) => s.Document.Entities.Single(e => e.Name == name).Id;
        private static string[] Selected(StudioSession s) => s.Selection.Select(i => s.Document.Find(i).Name).ToArray();

        [Test]
        public void CameraCenter_IsThePlayer_ElseTheMiddleOfTheEntities_ElseTheOrigin()
        {
            StudioSession Session(string entities) => new StudioSession(SceneDocument.Parse(
                "{\"format\":\"flint.scene\",\"version\":1,\"entities\":[" + entities + "]}", ComponentSchema.CreateStandard()));
            string Entity(string name, string x, string y) =>
                "{\"name\":\"" + name + "\",\"components\":{\"flint.position\":{\"Value\":[" + x + "," + y + "]}}}";

            Assert.AreEqual(float2.zero, Session("").CameraCenter);
            Assert.AreEqual(float2.zero, Session("{\"name\":\"player\",\"components\":{}}").CameraCenter);
            Assert.AreEqual(new float2(2, 3), Session(Entity("a", "0", "0") + "," + Entity("b", "4", "6")).CameraCenter);
            Assert.AreEqual(new float2(4, 6), Session(Entity("a", "0", "0") + "," + Entity("player", "4", "6")).CameraCenter);
        }

        [Test]
        public void Selection_ReplacesTogglesAndClears_AndAnnouncesIt()
        {
            var session = Session();
            var changes = 0;
            session.Changed += () => changes++;
            session.Select(Id(session, "b"));
            session.Toggle(Id(session, "a"));
            CollectionAssert.AreEqual(new[] { "b", "a" }, Selected(session));
            session.Toggle(Id(session, "b"));
            CollectionAssert.AreEqual(new[] { "a" }, Selected(session));
            session.SelectAll();
            Assert.AreEqual(3, session.Selection.Count);
            session.Select();
            Assert.IsEmpty(session.Selection);
            Assert.AreEqual(5, changes);
            session.Select(999);
            Assert.IsEmpty(session.Selection, "unknown ids are ignored");
            Assert.AreEqual(5, changes, "nothing differs");
        }

        [Test]
        public void AddEntity_PlacesItAndSelectsIt()
        {
            var session = Session();
            session.AddEntity(3, 4, "box");
            var id = session.Selection.Single();
            CollectionAssert.AreEqual(new[] { 3f, 4f }, session.Document.Get(id, Position, "Value").AsVector(2));
            Assert.AreEqual("box", session.Document.Get(id, Sprite, "Sprite").AsText());
            session.AddEntity(0, 0);
            Assert.IsNull(session.Document.Find(session.Selection.Single()).Component(Sprite));
        }

        [Test]
        public void DuplicateAndDelete_ActOnTheSelection_InOneUndoStep()
        {
            var session = Session();
            session.Select(Id(session, "a"), Id(session, "b"));
            session.DuplicateSelection();
            CollectionAssert.AreEqual(new[] { "a 2", "b 2" }, Selected(session));
            session.DeleteSelection();
            Assert.AreEqual(3, session.Document.Entities.Count);
            Assert.IsEmpty(session.Selection);
            session.Document.Undo();
            Assert.AreEqual(5, session.Document.Entities.Count);
            session.Document.Undo();
            Assert.AreEqual(3, session.Document.Entities.Count);
            Assert.IsFalse(session.Document.CanUndo);
        }

        [Test]
        public void Selection_ForgetsEntitiesThatUndoRemoves()
        {
            var session = Session();
            session.AddEntity(0, 0);
            session.Document.Undo();
            Assert.IsEmpty(session.Selection);
        }

        [Test]
        public void Nudge_MovesWhatHasAPosition()
        {
            var session = Session();
            session.SelectAll();
            session.Nudge(0.5f, -1);
            CollectionAssert.AreEqual(new[] { 1.5f, 0f }, session.Document.Get(Id(session, "a"), Position, "Value").AsVector(2));
            CollectionAssert.AreEqual(new[] { 2.5f, 0f }, session.Document.Get(Id(session, "b"), Position, "Value").AsVector(2));
            session.Document.Undo();
            Assert.IsFalse(session.Document.CanUndo);
        }

        [Test]
        public void ManySelected_ShowTheirSharedComponentsAndValues_AndEditTogether()
        {
            var session = Session();
            session.Select(Id(session, "a"), Id(session, "b"));
            CollectionAssert.AreEqual(new[] { Position }, session.SharedComponents().ToArray());
            Assert.IsNull(session.SharedValue(Position, "Value"), "mixed");
            Assert.IsTrue(session.IsWritten(Position, "Value"));
            session.SetOnSelection(Position, "Value", SceneValue.Vector(7, 7));
            CollectionAssert.AreEqual(new[] { 7f, 7f }, session.SharedValue(Position, "Value").AsVector(2));
            session.ResetOnSelection(Position, "Value");
            Assert.IsFalse(session.IsWritten(Position, "Value"));
            session.Document.Undo();
            session.Document.Undo();
            CollectionAssert.AreEqual(new[] { 1f, 1f }, session.Document.Get(Id(session, "a"), Position, "Value").AsVector(2));
            session.Select();
            Assert.IsEmpty(session.SharedComponents());
        }

        [Test]
        public void Components_AreAddedWhereMissingAndRemovedWherePresent()
        {
            var session = Session();
            session.SelectAll();
            session.AddComponentToSelection(Sprite);
            Assert.IsTrue(session.Document.Entities.All(e => e.Component(Sprite) != null));
            session.RemoveComponentFromSelection(Position);
            Assert.IsTrue(session.Document.Entities.All(e => e.Component(Position) == null));
            session.Document.Undo();
            session.Document.Undo();
            Assert.IsFalse(session.Document.CanUndo);
        }

        [Test]
        public void OpenAndSave_WriteTheFileAndClearTheDirtyMark()
        {
            var path = Path.Combine("Temp", "FlintStudio-" + System.Guid.NewGuid().ToString("N") + ".scene.json");
            File.WriteAllText(path, "{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": []\n}\n");
            try
            {
                var session = StudioSession.Open(path, ComponentSchema.CreateStandard());
                session.AddEntity(1, 2);
                Assert.IsTrue(session.Document.IsDirty);
                session.Save();
                Assert.IsFalse(session.Document.IsDirty);
                Assert.AreEqual(session.Document.ToJson(), File.ReadAllText(path));
                Assert.IsFalse(File.Exists(path + ".tmp"));
            }
            finally
            {
                File.Delete(path);
            }

            Assert.Throws<System.InvalidOperationException>(() => Session().Save(), "no file");
        }

        [TestCase("dup", new[] { "Duplicate" })]
        [TestCase("de", new[] { "Delete", "Duplicate" })]
        [TestCase("SEL ALL", new[] { "Select all entities" })]
        [TestCase("zzz", new string[0])]
        public void Palette_FindsCommandsByLettersInOrder_BestFirst(string query, string[] expected)
        {
            var commands = new[] { "Select all entities", "Duplicate", "Delete" }
                .Select(n => new StudioCommand(n, "", () => { })).ToList();
            CollectionAssert.AreEqual(expected, CommandSearch.Find(commands, query).Select(c => c.Name).ToArray());
        }

        [Test]
        public void Palette_WithoutAQuery_ListsEverythingInOrder()
        {
            var commands = new[] { "B", "A" }.Select(n => new StudioCommand(n, "x", () => { })).ToList();
            CollectionAssert.AreEqual(new[] { "B", "A" }, CommandSearch.Find(commands, " ").Select(c => c.Name).ToArray());
        }
    }
}

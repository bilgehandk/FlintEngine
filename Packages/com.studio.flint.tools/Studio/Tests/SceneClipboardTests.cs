using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class SceneClipboardTests
    {
        private static StudioSession Session(string entities) => new StudioSession(SceneDocument.Parse(
            "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [" + entities + "] }", ComponentSchema.CreateStandard()));

        private const string Family = @"
            { ""name"": ""parent"", ""components"": { ""flint.position"": { ""Value"": [2, 3] } } },
            { ""name"": ""child"", ""components"": { ""flint.position"": { ""Value"": [3, 3] }, ""flint.child"": { ""Parent"": ""parent"", ""Position"": [1, 0] } } },
            { ""name"": ""other"" }";

        private static int Id(StudioSession s, string name) => s.Document.Entities.Single(e => e.Name == name).Id;
        private static string[] Names(StudioSession s) => s.Document.Entities.Select(e => e.Name).ToArray();
        private static string[] Selected(StudioSession s) => s.Selection.Select(i => s.Document.Find(i).Name).ToArray();
        private static string ParentOf(StudioSession s, string name) => s.Document.Get(Id(s, name), "flint.child", "Parent")?.AsText();
        private static float[] At(StudioSession s, string name) => s.Document.Get(Id(s, name), "flint.position", "Value").AsVector(2);

        [Test]
        public void CopyingNothing_GivesNothing()
        {
            Assert.IsNull(Session(Family).CopySelection());
        }

        [Test]
        public void ACopy_IsSceneTextWithTheChildren()
        {
            var session = Session(Family);
            session.Select(Id(session, "parent"), Id(session, "child"));

            var text = session.CopySelection();

            var read = SceneDocument.Parse(text, ComponentSchema.CreateStandard());
            CollectionAssert.AreEqual(new[] { "parent", "child" }, read.Entities.Select(e => e.Name).ToArray());
        }

        [Test]
        public void Pasting_AddsCopiesUnderFreeNames_SelectsTheirRoots_AndIsOneStep()
        {
            var session = Session(Family);
            session.Select(Id(session, "parent"));
            var text = session.CopySelection();

            session.Paste(text);

            CollectionAssert.AreEqual(new[] { "parent", "child", "other", "parent 2", "child 2" }, Names(session));
            Assert.AreEqual("parent 2", ParentOf(session, "child 2"));
            CollectionAssert.AreEqual(new[] { "parent 2" }, Selected(session));
            session.Undo();
            Assert.AreEqual(3, session.Document.Entities.Count);
        }

        [Test]
        public void PastingIntoAnotherScene_KeepsTheNames_AndDropsAParentThatIsNotThere()
        {
            var from = Session(Family);
            from.Select(Id(from, "child"));
            var text = from.CopySelection();
            var to = Session(@"{ ""name"": ""lamp"" }");

            to.Paste(text);

            CollectionAssert.AreEqual(new[] { "lamp", "child" }, Names(to));
            Assert.IsNull(to.Document.Find(Id(to, "child")).Component("flint.child"));
            CollectionAssert.AreEqual(new[] { 3f, 3f }, At(to, "child"));
        }

        [Test]
        public void PastingBesideTheParent_KeepsTheLink()
        {
            var session = Session(Family);
            session.Select(Id(session, "child"));

            session.Paste(session.CopySelection());

            Assert.AreEqual("parent", ParentOf(session, "child 2"));
        }

        [Test]
        public void PastingAtAPoint_PutsTheFirstEntityThere_AndTheOthersAsTheyWere()
        {
            var session = Session(Family);
            session.Select(Id(session, "parent"));

            session.PasteAt(session.CopySelection(), new float2(10, 20));

            CollectionAssert.AreEqual(new[] { 10f, 20f }, At(session, "parent 2"));
            CollectionAssert.AreEqual(new[] { 11f, 20f }, At(session, "child 2"));
        }

        [Test]
        public void Cutting_CopiesAndRemoves()
        {
            var session = Session(Family);
            session.Select(Id(session, "parent"));

            var text = session.CutSelection();

            CollectionAssert.AreEqual(new[] { "other" }, Names(session));
            session.Paste(text);
            CollectionAssert.AreEqual(new[] { "other", "parent", "child" }, Names(session));
        }

        [TestCase("")]
        [TestCase("just some words")]
        [TestCase("{ \"format\": \"flint.ui\" }")]
        [TestCase("{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [] }")]
        [TestCase("{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [ { \"components\": { \"flint.nothing\": {} } } ] }")]
        public void PastingSomethingElse_IsRefused_AndChangesNothing(string text)
        {
            var session = Session(Family);

            Assert.Throws<FlintAssetException>(() => session.Paste(text));

            Assert.AreEqual(3, session.Document.Entities.Count);
            Assert.IsFalse(session.CanUndo);
        }
    }
}

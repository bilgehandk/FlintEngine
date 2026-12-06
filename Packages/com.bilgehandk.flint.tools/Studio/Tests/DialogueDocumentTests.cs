using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    public sealed class DialogueDocumentTests
    {
        private const string Json = "{\"format\": \"flint.dialogue\", \"version\": 1, \"dialogues\": {\"elder\": {" +
            "\"start\": [{\"node\": \"again\", \"if\": [{\"flag\": \"met\", \"atLeast\": 1}]}, {\"node\": \"hello\"}], " +
            "\"nodes\": {" +
            "\"hello\": {\"speaker\": \"@elder\", \"text\": \"Hello \\\"you\\\"\", \"set\": [{\"flag\": \"met\", \"add\": 1}], " +
            "\"choices\": [{\"text\": \"@yes\", \"to\": \"again\", \"if\": [{\"flag\": \"quest\", \"is\": 0}], \"set\": [{\"flag\": \"quest\", \"to\": 1}]}, {\"text\": \"Bye\"}]}, " +
            "\"again\": {\"text\": \"Back?\", \"next\": \"hello\"}}}}}";

        private static DialogueAsset Compiled(DialogueDocument document) => DialogueJson.Parse(document.ToJson());

        [Test]
        public void Parse_AndWrite_KeepEverything()
        {
            var document = DialogueDocument.Parse(Json);
            Assert.IsFalse(document.IsDirty);
            CollectionAssert.AreEqual(new[] { "elder" }, document.Names);
            var talk = document.Find("elder");
            Assert.AreEqual(2, talk.Nodes.Count);
            Assert.AreEqual("again if met atLeast 1; hello", document.Starts("elder"));
            Assert.AreEqual("met add 1", DialogueDocument.Format(talk.Nodes[0].Changes));
            Assert.AreEqual("quest is 0", DialogueDocument.Format(talk.Nodes[0].Choices[0].Conditions));
            Assert.AreEqual("quest to 1", DialogueDocument.Format(talk.Nodes[0].Choices[0].Changes));
            Assert.IsNull(document.Find("nobody"));
            CollectionAssert.AreEqual(Compiled(document).ToBytes(), DialogueJson.Compile(Json));
        }

        [Test]
        public void Dialogues_AreAddedRenamedAndRemoved()
        {
            var document = DialogueDocument.Empty();
            Assert.AreEqual(0, document.Names.Count);
            Assert.AreEqual("talk", document.AddDialogue());
            Assert.AreEqual("talk-2", document.AddDialogue());
            document.RenameDialogue("talk-2", "smith");
            Assert.Throws<FlintAssetException>(() => document.RenameDialogue("smith", "talk"));
            Assert.Throws<FlintAssetException>(() => document.RenameDialogue("smith", ""));
            Assert.Throws<FlintAssetException>(() => document.RemoveDialogue("talk-2"));
            document.RemoveDialogue("talk");
            CollectionAssert.AreEqual(new[] { "smith" }, document.Names);
            Assert.IsTrue(Compiled(document).TryGet("smith", out _));
            document.Undo();
            Assert.AreEqual(2, document.Names.Count);
            document.Redo();
            Assert.AreEqual(1, document.Names.Count);
        }

        [Test]
        public void Nodes_AreAddedRenamedAndRemoved_AndLinksFollow()
        {
            var document = DialogueDocument.Parse(Json);
            Assert.AreEqual("node", document.AddNode("elder"));
            Assert.AreEqual("node-2", document.AddNode("elder"));
            document.SetNext("elder", "node", "again");
            document.RenameNode("elder", "again", "back");
            Assert.AreEqual("back if met atLeast 1; hello", document.Starts("elder"));
            Assert.AreEqual(1, document.Find("elder").Nodes[2].Next);
            Assert.Throws<FlintAssetException>(() => document.RenameNode("elder", "back", "hello"));
            Assert.Throws<FlintAssetException>(() => document.RenameNode("elder", "back", ""));

            document.RemoveNode("elder", "back");
            var talk = document.Find("elder");
            Assert.AreEqual("hello", document.Starts("elder"), "its start is gone with it");
            Assert.AreEqual(-1, talk.Nodes.Single(n => n.Id == "node").Next);
            Assert.AreEqual(-1, talk.Nodes[0].Choices[0].To);
            Assert.Throws<FlintAssetException>(() => document.RemoveNode("elder", "hello"), "the last start stays");
            Assert.Throws<FlintAssetException>(() => document.RemoveNode("elder", "ghost"));
        }

        [Test]
        public void Nodes_And_Choices_AreEdited()
        {
            var document = DialogueDocument.Parse(Json);
            document.SetSpeaker("elder", "again", "Smith");
            document.SetText("elder", "again", "Line one\nline two");
            document.SetChanges("elder", "again", "visits add 1, door to 0");
            document.SetNext("elder", "again", null);
            Assert.AreEqual(1, document.AddChoice("elder", "again") + 1);
            document.SetChoiceText("elder", "again", 0, "Open");
            document.SetChoiceTo("elder", "again", 0, "hello");
            document.SetChoiceConditions("elder", "again", 0, "door not 1,  visits below 3 ");
            document.SetChoiceChanges("elder", "again", 0, "door to 1");
            var node = Compiled(document).TryGet("elder", out var talk) ? talk.Nodes[1] : null;
            Assert.AreEqual("Smith", node.Speaker);
            Assert.AreEqual("Line one\nline two", node.Text);
            Assert.AreEqual(-1, node.Next);
            Assert.AreEqual("visits add 1, door to 0", DialogueDocument.Format(node.Changes));
            Assert.AreEqual("door not 1, visits below 3", DialogueDocument.Format(node.Choices[0].Conditions));
            Assert.AreEqual(0, node.Choices[0].To);
            document.SetChoiceTo("elder", "again", 0, null);
            document.SetChoiceConditions("elder", "again", 0, "");
            Assert.AreEqual(0, document.Find("elder").Nodes[1].Choices[0].Conditions.Count);
            document.RemoveChoice("elder", "again", 0);
            Assert.AreEqual(0, document.Find("elder").Nodes[1].Choices.Count);
            Assert.Throws<FlintAssetException>(() => document.RemoveChoice("elder", "again", 0));
            Assert.Throws<FlintAssetException>(() => document.SetNext("elder", "again", "ghost"));
            Assert.Throws<FlintAssetException>(() => document.SetText("ghost", "again", "x"));
            for (var i = 0; i < DialogueAsset.MaxChoices; i++) document.AddChoice("elder", "again");
            Assert.Throws<FlintAssetException>(() => document.AddChoice("elder", "again"));
        }

        [Test]
        public void Starts_AreWrittenAsText()
        {
            var document = DialogueDocument.Parse(Json);
            document.SetStarts("elder", " hello if met is 0, quest is 0 ; again ");
            Assert.AreEqual("hello if met is 0, quest is 0; again", document.Starts("elder"));
            Assert.Throws<FlintAssetException>(() => document.SetStarts("elder", ""));
            Assert.Throws<FlintAssetException>(() => document.SetStarts("elder", "ghost"));
            Assert.Throws<FlintAssetException>(() => document.SetStarts("elder", "hello when met is 0"));
        }

        [TestCase("met")]
        [TestCase("met is")]
        [TestCase("met equals 1")]
        [TestCase("met is one")]
        [TestCase("met is 1,")]
        public void Conditions_ThatAreMisspelled_AreRefused(string written)
        {
            var document = DialogueDocument.Parse(Json);
            Assert.Throws<FlintAssetException>(() => document.SetChoiceConditions("elder", "hello", 0, written));
        }

        [Test]
        public void Problems_NameUnreachableNodes_AndMissingKeys()
        {
            var document = DialogueDocument.Parse(Json);
            CollectionAssert.IsEmpty(document.Problems(null));
            document.AddNode("elder");
            var problems = document.Problems(key => key == "elder");
            Assert.AreEqual(2, problems.Count);
            StringAssert.Contains("'node'", problems[0] + problems[1]);
            StringAssert.Contains("@yes", problems[0] + problems[1]);
        }

        [Test]
        public void Files_AreSavedOpenedAndRestored()
        {
            var path = Path.GetFullPath(Path.Combine("Temp", Guid.NewGuid().ToString("N") + ".dialogue.json"));
            try
            {
                var document = DialogueDocument.Parse(Json);
                document.AddDialogue();
                document.Save(path);
                Assert.IsFalse(document.IsDirty);
                Assert.AreEqual(2, DialogueDocument.Open(path).Names.Count);
                var restored = DialogueDocument.Restore(Json, File.ReadAllText(path));
                Assert.IsTrue(restored.IsDirty);
                Assert.AreEqual(1, restored.Names.Count);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}

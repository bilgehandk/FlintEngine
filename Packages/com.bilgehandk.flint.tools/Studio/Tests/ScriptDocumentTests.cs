using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    public sealed class ScriptDocumentTests
    {
        private const string File_ = "Temp/FlintScript.cs";

        [TearDown]
        public void TearDown() => File.Delete(File_);

        private static ScriptDocument Open(string text)
        {
            File.WriteAllText(File_, text);
            return ScriptDocument.Open(File_);
        }

        [Test]
        public void AScript_IsChangedUndoneAndSaved()
        {
            var script = Open("a\n");
            Assert.IsFalse(script.IsDirty);

            script.Change("a\nb = 1;\n");

            Assert.IsTrue(script.IsDirty && script.CanUndo);
            script.Undo();
            Assert.AreEqual("a\n", script.Text);
            Assert.IsFalse(script.IsDirty);
            script.Redo();
            script.Save(File_);
            Assert.AreEqual("a\nb = 1;\n", File.ReadAllText(File_));
            Assert.IsFalse(script.IsDirty);
        }

        [Test]
        public void LettersTypedOneAfterTheOther_AreOneStep_AWordAtATime()
        {
            var script = Open(string.Empty);

            foreach (var length in Enumerable.Range(1, 7)) script.Change("int abc".Substring(0, length));

            script.Undo();
            Assert.AreEqual("int ", script.Text);
            script.Undo();
            Assert.AreEqual("int", script.Text);
            script.Undo();
            Assert.AreEqual(string.Empty, script.Text);
        }

        [Test]
        public void TheEndsOfLines_StayAsTheFileHasThem()
        {
            var script = Open("a\r\nb\r\n");
            Assert.AreEqual("a\nb\n", script.Text);

            script.Change("a\nc\n");
            script.Save(File_);

            Assert.AreEqual("a\r\nc\r\n", File.ReadAllText(File_));
        }

        [Test]
        public void UnsavedWork_ComesBackOverWhatTheFileHolds()
        {
            File.WriteAllText(File_, "saved");

            var script = ScriptDocument.Restore("typed", File.ReadAllText(File_));

            Assert.AreEqual("typed", script.Text);
            Assert.IsTrue(script.IsDirty);
        }

        [Test]
        public void ANewBehaviour_IsTheOneTheEditorsMenuMakes()
        {
            var template = File.ReadAllText("Packages/com.bilgehandk.flint.tools/Editor/Templates/Behaviour.cs.txt");

            Assert.AreEqual(template.Replace("\r\n", "\n").Replace("#SCRIPTNAME#", "Chaser"), ScriptDocument.Behaviour("Chaser").Text);
        }

        [TestCase("")]
        [TestCase("2fast")]
        [TestCase("a b")]
        [TestCase("class")]
        public void ANameThatNoClassCanHave_IsRefused(string name)
        {
            Assert.Throws<FlintAssetException>(() => ScriptDocument.Behaviour(name));
        }

        private static string Coloured(string code) =>
            string.Join(" ", CSharpText.Spans(code).Select(s => s.Kind + ":" + code.Substring(s.Start, s.Length)));

        [Test]
        public void TheWordsOfTheLanguage_NumbersStringsAndComments_AreFound()
        {
            Assert.AreEqual("Keyword:public Keyword:float Number:4.5f", Coloured("public float speed = 4.5f;"));
            Assert.AreEqual("Keyword:var Text:\"a \\\" // no\" Comment:// yes", Coloured("var s = \"a \\\" // no\"; // yes"));
            Assert.AreEqual("Comment:/* int\n 2 */ Keyword:int", Coloured("/* int\n 2 */ int x1;"));
            Assert.AreEqual("Text:@\"c:\\\" Text:'\\'' Text:$\"{x}\"", Coloured("@\"c:\\\" '\\'' $\"{x}\""));
            Assert.AreEqual("Comment:/* open", Coloured("a /* open"));
            Assert.AreEqual("Text:\"open", Coloured("\"open\nb"));
        }

        [Test]
        public void ANewLine_KeepsTheIndent_AndStepsInAfterAnOpeningBrace()
        {
            var (text, cursor) = CSharpText.NewLine("    a;", 6);
            Assert.AreEqual("    a;\n    ", text);
            Assert.AreEqual(11, cursor);

            (text, cursor) = CSharpText.NewLine("  if (a) {", 10);
            Assert.AreEqual("  if (a) {\n      ", text);
            Assert.AreEqual(17, cursor);

            (text, cursor) = CSharpText.Indent("ab", 1);
            Assert.AreEqual("a   b", text);
            Assert.AreEqual(4, cursor);
        }
    }
}

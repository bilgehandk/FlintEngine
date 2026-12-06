using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class TextTableTests
    {
        private const string Json = "{ \"format\": \"flint.strings\", \"version\": 1, \"languages\": [\"en\", \"tr\"], "
            + "\"strings\": { \"play\": [\"PLAY\", \"OYNA\"], \"quit\": [\"QUIT\", \"\"] } }";

        private static TextTable Load() => TextTable.Load(TextJson.Compile(Json));

        [Test]
        public void Get_ReadsTheChosenLanguage()
        {
            var texts = Load();
            CollectionAssert.AreEqual(new[] { "en", "tr" }, texts.Languages);
            Assert.AreEqual("en", texts.Language, "the first language is chosen");
            Assert.AreEqual("PLAY", texts["play"]);
            var before = texts.Version;
            texts.Language = "tr";
            Assert.AreNotEqual(before, texts.Version);
            Assert.AreEqual("OYNA", texts.Get("play"));
        }

        [Test]
        public void Get_FallsBackToTheFirstLanguage_AndThenToTheKey()
        {
            var texts = Load();
            texts.Language = "tr";
            Assert.AreEqual("QUIT", texts["quit"], "not translated yet");
            Assert.AreEqual("missing.key", texts["missing.key"], "what is missing shows itself");
            Assert.IsTrue(texts.Has("quit"));
            Assert.IsFalse(texts.Has("missing.key"));
            Assert.Throws<ArgumentNullException>(() => texts.Get(null));
        }

        [Test]
        public void Resolve_ReadsTextsThatNameAKey_WithoutAllocating()
        {
            var texts = new TextTable(new[] { "en", "tr" }, new[] { "hi" }, new[] { new[] { "Hello", "Merhaba" } });
            Assert.AreEqual("Hello", texts.Resolve("@hi"));
            Assert.AreEqual("hi", texts.Resolve("hi"), "plain text stays");
            Assert.AreEqual("@no", texts.Resolve("@no"), "an unknown key is noticed");
            Assert.AreEqual(string.Empty, texts.Resolve(string.Empty));
            Assert.Throws<ArgumentNullException>(() => texts.Resolve(null));
            texts.Language = "tr";
            Assert.AreEqual("Merhaba", texts.Resolve("@hi"));
            var key = "@hi";
            Flint.TestSupport.AllocAssert.Zero(() => texts.Resolve(key));
        }

        [Test]
        public void Language_MustBeOneOfTheTable()
        {
            var texts = Load();
            Assert.IsFalse(texts.TrySetLanguage("de"));
            Assert.AreEqual("en", texts.Language);
            Assert.Throws<ArgumentException>(() => texts.Language = "de");
            var version = texts.Version;
            Assert.IsTrue(texts.TrySetLanguage("en"));
            Assert.AreEqual(version, texts.Version, "nothing changed");
        }

        [TestCase("\"languages\": [], \"strings\": {}", "at least one language")]
        [TestCase("\"languages\": [\"en\", \"en\"], \"strings\": {}", "twice")]
        [TestCase("\"languages\": [\"\"], \"strings\": {}", "empty")]
        [TestCase("\"languages\": [\"en\", \"tr\"], \"strings\": { \"a\": [\"A\"] }", "needs 2")]
        [TestCase("\"languages\": [\"en\"], \"strings\": { \"a\": [1] }", "string")]
        [TestCase("\"languages\": [\"en\"], \"strings\": { \"a\": \"A\" }", "array")]
        [TestCase("\"languages\": [1], \"strings\": {}", "string")]
        [TestCase("\"languages\": [\"en\"]", "strings")]
        public void Compile_RefusesWhatCannotBeRead(string body, string says)
        {
            var error = Assert.Throws<FlintAssetException>(
                () => TextJson.Compile("{ \"format\": \"flint.strings\", \"version\": 1, " + body + " }"));
            StringAssert.Contains(says, error.Message);
        }

        [Test]
        public void Load_RefusesDamagedFiles()
        {
            var bytes = TextJson.Compile(Json);
            bytes[bytes.Length - 1] ^= 1;
            Assert.Throws<FlintAssetException>(() => TextTable.Load(bytes));
        }

        private static UiScreen Screen()
        {
            var title = UiNode.Create("Title", UiNodeKind.Text);
            title.Text = "@play";
            title.TextHeight = 10;
            title.Rect = new UiRect { Size = new float2(100, 20) };
            var mail = UiNode.Create("Plain", UiNodeKind.Text);
            mail.Text = "A@B";
            return new UiScreen(new[] { title, mail }, new UiScaler { Mode = UiScaleMode.ConstantPixelSize, ConstantFactor = 1 });
        }

        [Test]
        public void Translate_FillsTextsThatNameAKey_AndFollowsTheLanguage()
        {
            using var library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Size = 1 });
            library.Add("sheet", new SpriteInfo { Size = new float2(10, 1) });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "PLAYOUN" }), library, "font");
            using var ui = new Ui(font, library, "white");
            var texts = Load();
            var screen = Screen();
            var title = screen.Element("Title");
            screen.Translate(texts);
            Assert.AreEqual("PLAY", title.Text);
            Assert.AreEqual("A@B", screen.Element("Plain").Text);

            void Frame()
            {
                ui.Begin(new Rect2D(0, 100), new Rect2D(0, 100), default);
                screen.Draw(ui, new float2(100, 100), 0.1f);
                ui.End();
            }

            texts.Language = "tr";
            Frame();
            Assert.AreEqual("OYNA", title.Text);
            screen.Reset();
            Assert.AreEqual("OYNA", title.Text, "a screen started over stays translated");
            texts.Language = "en";
            AllocAssert.Zero(() =>
            {
                texts.Language = "tr";
                Frame();
                texts.Language = "en";
                Frame();
            }, 50);

            title.Text = "MINE";
            texts.Language = "tr";
            Frame();
            Assert.AreEqual("MINE", title.Text, "what the game wrote stays");
            screen.Reset();
            Assert.AreEqual("OYNA", title.Text);
            screen.Translate(null);
            screen.Reset();
            Assert.AreEqual("@play", title.Text);
        }
    }
}

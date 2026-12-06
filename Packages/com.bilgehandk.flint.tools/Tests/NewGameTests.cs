using System;
using System.IO;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Tools.Tests
{
    public sealed class NewGameTests
    {
        private string project;

        [SetUp]
        public void SetUp()
        {
            project = Path.Combine(Path.GetTempPath(), "flint-new-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(project);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(project, true);

        private string In(string path) => Path.Combine(project, path);

        [Test]
        public void Write_MakesScriptsAndContentThatCompiles()
        {
            var written = NewGame.Write(project);
            CollectionAssert.Contains(written, "Assets/Game/Scripts/Hero.cs");
            CollectionAssert.Contains(written, "Assets/Game/Scripts/Keeper.cs");
            foreach (var path in written) Assert.IsTrue(File.Exists(In(path)), path);

            ContentCompiler.CompileFolder(In("Assets/Game/Source"), In("Assets/Game/Generated"), In("Assets/StreamingAssets/Flint"));
            using var library = new SpriteLibrary();
            library.AddAtlas(SpriteAtlas.Load(File.ReadAllBytes(In("Assets/StreamingAssets/Flint/game.atlas.bytes"))));
            foreach (var sprite in new[] { "hero", "coin", "pixel" }) Assert.IsTrue(library.TryFind(sprite, out _), sprite);
            using var font = BitmapFont.Load(File.ReadAllBytes(In("Assets/StreamingAssets/Flint/ui.font.bytes")), library, "ui");
        }

        [Test]
        public void Write_TouchesNothingWhenOneOfItsFilesIsThere()
        {
            Directory.CreateDirectory(In("Assets/Game/Scripts"));
            File.WriteAllText(In("Assets/Game/Scripts/Keeper.cs"), "mine");
            var refusal = Assert.Throws<InvalidOperationException>(() => NewGame.Write(project));
            StringAssert.Contains("Assets/Game/Scripts/Keeper.cs", refusal.Message);
            Assert.AreEqual("mine", File.ReadAllText(In("Assets/Game/Scripts/Keeper.cs")));
            Assert.AreEqual(1, Directory.GetFiles(project, "*", SearchOption.AllDirectories).Length);
        }

        [TestCase("Assets/Game/Source/game.anim.json", ExpectedResult = true)]
        [TestCase("Assets/Game/Source/game.atlas/hero.png", ExpectedResult = true)]
        [TestCase("Assets/Game/Source/game.atlas/atlas.json", ExpectedResult = true)]
        [TestCase("Assets/Game/Generated/game.png", ExpectedResult = false)]
        [TestCase("Assets/Game/Scripts/Hero.cs", ExpectedResult = false)]
        [TestCase("Assets/Game/SourceNotes/readme.json", ExpectedResult = false)]
        public bool SavingASource_AsksForACompile(string path) => ContentAutoCompile.Wants(new[] { "Assets/other.txt", path });

        [Test]
        public void EveryScriptTemplate_NamesItsClassAfterTheFile() =>
            StringAssert.Contains("class #SCRIPTNAME# : FlintBehaviour", File.ReadAllText(NewGame.TemplatePath("Behaviour.cs.txt")));
    }
}

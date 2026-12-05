using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Core3D;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    public sealed class AssetOperationsTests
    {
        private const string Root = "Temp/FlintAssetOperations";
        private const string Source = Root + "/Source";
        private const string Code = Root + "/Code";
        private const string Trash = Root + "/Trash";

        private const string Level = @"{
  ""format"": ""flint.scene"",
  ""version"": 1,
  ""entities"": [
    {""name"": ""hero"", ""components"": {""flint.sprite"": {""Sprite"": ""hero""}}},
    {""name"": ""coin 1"", ""prefab"": ""coin""},
    {""name"": ""gem"", ""components"": {""flint3d.mesh"": {""Mesh"": ""gem"", ""Material"": ""gem""}}}
  ]
}
";

        private const string Coin = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
  {""name"": ""coin"", ""components"": {""flint.sprite"": {""Sprite"": ""coin""}}} ] }";

        private const string Clips = @"{""format"": ""flint.animations"", ""version"": 1, ""clips"": [
  {""name"": ""hero"", ""fps"": 6, ""frames"": [""hero"", {""sprite"": ""hero"", ""duration"": 0.5}, ""coin""]}
]}";

        private const string Atlas = @"{ ""pixelsPerUnit"": 16,
  ""sprites"": [ { ""name"": ""coin"", ""pivot"": [0.5, 0] }, { ""name"": ""hero"", ""pivot"": [0.5, 0] } ],
  ""fonts"": [ { ""name"": ""menu"", ""file"": ""menu.ttf"" } ] }";

        private static readonly ComponentSchema Schema = ComponentSchema.CreateStandard().Add3D();

        [SetUp]
        public void SetUp()
        {
            Remove();
            Write("art.atlas/hero.png", "picture of the hero");
            Write("art.atlas/hero.png.meta", "guid of the hero");
            Write("art.atlas/coin.png", "picture of the coin");
            Write("art.atlas/atlas.json", Atlas);
            Write("level.scene.json", Level);
            Write("level.scene.json.meta", "guid of the level");
            Write("level.tilemap.json", @"{""format"": ""flint.tilemap"", ""version"": 1, ""cellSize"": 1, ""tiles"": [ {""sprite"": ""hero""} ], ""rows"": [""0""]}");
            Write("level.timeline.json", "{}");
            Write("coin.prefab.json", Coin);
            Write("hero.anim.json", Clips);
            Write("dust.fx.json", @"{""format"": ""flint.effects"", ""version"": 1, ""effects"": [ {""name"": ""hero"", ""sprite"": ""coin""} ]}");
            Write("digits.font.json", @"{""format"": ""flint.font"", ""version"": 1, ""sheet"": ""hero"", ""characters"": [""0""]}");
            Write("gem.glb", "model");
            Directory.CreateDirectory(Code);
            File.WriteAllText(Code + "/Game.cs", "const string Hero = \"hero\"; const string Scene = \"level.scene.bytes\";");
            File.WriteAllText(Code + "/Other.cs", "// a heroic comment");
        }

        [TearDown]
        public void Remove()
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }

        private static void Write(string name, string text)
        {
            var path = Source + "/" + name;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        private static string Read(string name) => File.ReadAllText(Source + "/" + name);
        private static bool Exists(string name) => File.Exists(Source + "/" + name);

        private static AssetEntry Entry(AssetKind kind, string name) =>
            AssetCatalog.Scan(Source).Single(e => e.Kind == kind && e.Name == name);

        private static string[] Uses(AssetKind kind, string name) =>
            AssetOperations.Uses(Source, Entry(kind, name), Schema).Select(Path.GetFileName).OrderBy(n => n, System.StringComparer.Ordinal).ToArray();

        [Test]
        public void TheUsesOfASprite_AreTheFilesThatReferToIt_NotThoseThatSayTheWord()
        {
            CollectionAssert.AreEqual(new[] { "digits.font.json", "hero.anim.json", "level.scene.json", "level.tilemap.json" },
                Uses(AssetKind.Sprite, "hero"));
            CollectionAssert.AreEqual(new[] { "coin.prefab.json", "dust.fx.json", "hero.anim.json" }, Uses(AssetKind.Sprite, "coin"));
        }

        [Test]
        public void TheUsesOfAPrefabAndAModel_AreTheScenesWithThem()
        {
            CollectionAssert.AreEqual(new[] { "level.scene.json" }, Uses(AssetKind.Prefab, "coin"));
            CollectionAssert.AreEqual(new[] { "level.scene.json" }, Uses(AssetKind.Model, "gem"));
        }

        [Test]
        public void RenamingASprite_MovesTheFileWithItsMeta_AndChangesOnlyTheReferences()
        {
            var path = AssetOperations.Rename(Source, Entry(AssetKind.Sprite, "hero"), "knight", Schema);

            Assert.AreEqual(Source + "/art.atlas/knight.png", path.Replace('\\', '/'));
            Assert.AreEqual("picture of the hero", Read("art.atlas/knight.png"));
            Assert.AreEqual("guid of the hero", Read("art.atlas/knight.png.meta"));
            Assert.IsFalse(Exists("art.atlas/hero.png"));
            Assert.IsFalse(Exists("art.atlas/hero.png.meta"));
            // The entity and the clip called hero keep their names.
            Assert.AreEqual(Level.Replace("\"Sprite\": \"hero\"", "\"Sprite\": \"knight\""), Read("level.scene.json"));
            Assert.AreEqual(Clips.Replace("[\"hero\"", "[\"knight\"").Replace("\"sprite\": \"hero\"", "\"sprite\": \"knight\""),
                Read("hero.anim.json"));
            Assert.AreEqual(Atlas.Replace("\"name\": \"hero\"", "\"name\": \"knight\""), Read("art.atlas/atlas.json"));
            StringAssert.Contains("\"sprite\": \"knight\"", Read("level.tilemap.json"));
            StringAssert.Contains("\"sheet\": \"knight\"", Read("digits.font.json"));
            StringAssert.Contains("\"name\": \"hero\", \"sprite\": \"coin\"", Read("dust.fx.json"));
        }

        [Test]
        public void RenamingAScene_TakesItsTilesAndTimelineAlong()
        {
            AssetOperations.Rename(Source, Entry(AssetKind.Scene, "level"), "castle", Schema);

            Assert.IsTrue(Exists("castle.scene.json") && Exists("castle.scene.json.meta"));
            Assert.IsTrue(Exists("castle.tilemap.json") && Exists("castle.timeline.json"));
            Assert.IsFalse(Exists("level.scene.json") || Exists("level.tilemap.json") || Exists("level.timeline.json"));
        }

        [Test]
        public void RenamingAPrefabOrAModel_ChangesTheScenes()
        {
            AssetOperations.Rename(Source, Entry(AssetKind.Prefab, "coin"), "penny", Schema);
            AssetOperations.Rename(Source, Entry(AssetKind.Model, "gem"), "ruby", Schema);

            Assert.IsTrue(Exists("penny.prefab.json") && Exists("ruby.glb"));
            Assert.AreEqual(Level.Replace("\"prefab\": \"coin\"", "\"prefab\": \"penny\"")
                .Replace("\"Mesh\": \"gem\", \"Material\": \"gem\"", "\"Mesh\": \"ruby\", \"Material\": \"ruby\""), Read("level.scene.json"));
        }

        [Test]
        public void ANameThatIsTheSameButForItsCase_IsAllowed()
        {
            AssetOperations.Rename(Source, Entry(AssetKind.Sprite, "hero"), "Hero", Schema);

            CollectionAssert.Contains(Directory.GetFiles(Source + "/art.atlas").Select(Path.GetFileName).ToArray(), "Hero.png");
            StringAssert.Contains("\"Sprite\": \"Hero\"", Read("level.scene.json"));
        }

        [TestCase("", "needs a name")]
        [TestCase("a knight", "letters")]
        [TestCase("../knight", "letters")]
        [TestCase("COIN", "already")]
        [TestCase("menu", "already")]
        public void ABadOrTakenName_IsRefused_AndNothingChanges(string name, string why)
        {
            var refused = Assert.Throws<FlintAssetException>(() => AssetOperations.Rename(Source, Entry(AssetKind.Sprite, "hero"), name, Schema));

            StringAssert.Contains(why, refused.Message);
            Assert.IsTrue(Exists("art.atlas/hero.png"));
            Assert.AreEqual(Level, Read("level.scene.json"));
        }

        [Test]
        public void AUserThatCannotBeRead_RefusesTheRename()
        {
            Write("broken.scene.json", "{ \"entities\": [ {\"components\": {\"flint.sprite\": {\"Sprite\": \"hero\"");

            var refused = Assert.Throws<FlintAssetException>(() => AssetOperations.Rename(Source, Entry(AssetKind.Sprite, "hero"), "knight", Schema));

            StringAssert.Contains("broken.scene.json", refused.Message);
            Assert.IsTrue(Exists("art.atlas/hero.png"));
            Assert.AreEqual(Level, Read("level.scene.json"));
        }

        [Test]
        public void ClipsAndEffects_AreNotRenamedOrDeletedHere()
        {
            Assert.IsFalse(AssetOperations.HasOwnFile(AssetKind.Animation));
            Assert.IsFalse(AssetOperations.HasOwnFile(AssetKind.Effect));
            Assert.IsFalse(AssetOperations.HasOwnFile(AssetKind.Tilemap));
            Assert.Throws<FlintAssetException>(() => AssetOperations.Rename(Source, Entry(AssetKind.Animation, "hero"), "knight", Schema));
            Assert.Throws<FlintAssetException>(() => AssetOperations.Delete(Source, Entry(AssetKind.Animation, "hero"), Trash));
            Assert.IsTrue(Exists("hero.anim.json"));
        }

        [Test]
        public void TheCodeThatNamesAnAsset_IsListed()
        {
            CollectionAssert.AreEqual(new[] { "Game.cs" },
                AssetOperations.CodeMentions(Code, Entry(AssetKind.Sprite, "hero")).Select(Path.GetFileName).ToArray());
            CollectionAssert.AreEqual(new[] { "Game.cs" },
                AssetOperations.CodeMentions(Code, Entry(AssetKind.Scene, "level")).Select(Path.GetFileName).ToArray());
            CollectionAssert.IsEmpty(AssetOperations.CodeMentions(Code, Entry(AssetKind.Sprite, "coin")));
        }

        [Test]
        public void ADeletedSprite_GoesToTheTrashWithItsPivot_AndComesBack()
        {
            Assert.IsNull(AssetOperations.LatestDeleted(Trash));

            AssetOperations.Delete(Source, Entry(AssetKind.Sprite, "hero"), Trash);

            Assert.IsFalse(Exists("art.atlas/hero.png") || Exists("art.atlas/hero.png.meta"));
            // The compiler refuses an atlas that names a missing picture.
            Assert.AreEqual(Atlas.Replace(", { \"name\": \"hero\", \"pivot\": [0.5, 0] }", ""), Read("art.atlas/atlas.json"));
            Assert.AreEqual(Level, Read("level.scene.json"), "what used it says so until it is back");
            Assert.AreEqual("hero", AssetOperations.LatestDeleted(Trash));

            AssetOperations.Restore(Source, Trash);

            Assert.AreEqual("picture of the hero", Read("art.atlas/hero.png"));
            Assert.AreEqual("guid of the hero", Read("art.atlas/hero.png.meta"));
            Assert.AreEqual(Atlas, Read("art.atlas/atlas.json"));
            Assert.IsNull(AssetOperations.LatestDeleted(Trash));
        }

        [Test]
        public void DeletedAssets_ComeBackNewestFirst()
        {
            AssetOperations.Delete(Source, Entry(AssetKind.Sprite, "coin"), Trash);
            AssetOperations.Delete(Source, Entry(AssetKind.Scene, "level"), Trash);
            Assert.IsFalse(Exists("level.scene.json") || Exists("level.tilemap.json") || Exists("level.timeline.json"));
            // The pivot of the first deletion leaves a list that still reads.
            StringAssert.DoesNotContain("\"coin\"", Read("art.atlas/atlas.json"));
            StringAssert.Contains("\"sprites\": [ { \"name\": \"hero\"", Read("art.atlas/atlas.json"));

            Assert.AreEqual("level", AssetOperations.Restore(Source, Trash));
            Assert.IsTrue(Exists("level.scene.json") && Exists("level.tilemap.json") && Exists("level.timeline.json"));
            Assert.IsFalse(Exists("art.atlas/coin.png"));
            Assert.AreEqual("coin", AssetOperations.Restore(Source, Trash));
            Assert.AreEqual(Atlas, Read("art.atlas/atlas.json"));
        }

        [Test]
        public void ARestoreOntoANewerAsset_IsRefused()
        {
            AssetOperations.Delete(Source, Entry(AssetKind.Prefab, "coin"), Trash);
            Write("coin.prefab.json", "newer");

            Assert.Throws<FlintAssetException>(() => AssetOperations.Restore(Source, Trash));

            Assert.AreEqual("newer", Read("coin.prefab.json"));
            Assert.AreEqual("coin", AssetOperations.LatestDeleted(Trash));
        }

        [Test]
        public void ARestoreKeepsAnAtlasFileThatChangedSince()
        {
            AssetOperations.Delete(Source, Entry(AssetKind.Sprite, "hero"), Trash);
            Write("art.atlas/atlas.json", "{ \"pixelsPerUnit\": 32 }");

            AssetOperations.Restore(Source, Trash);

            Assert.IsTrue(Exists("art.atlas/hero.png"));
            Assert.AreEqual("{ \"pixelsPerUnit\": 32 }", Read("art.atlas/atlas.json"));
        }

        [Test]
        public void ThereIsNothingToRestore_SaysSo()
        {
            Assert.Throws<FlintAssetException>(() => AssetOperations.Restore(Source, Trash));
        }
    }
}

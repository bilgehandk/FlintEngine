using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    public sealed class AssetCatalogTests
    {
        private static readonly byte[] PngStart = { 137, 80, 78, 71, 13, 10, 26, 10, 0 };
        private string root, source;

        [SetUp]
        public void SetUp()
        {
            root = Path.GetFullPath(Path.Combine("Temp", "FlintCatalog", Guid.NewGuid().ToString("N")));
            source = Path.Combine(root, "Source");
            Directory.CreateDirectory(source);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        private string Put(string relative, string text = null)
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (text == null) File.WriteAllBytes(path, PngStart);
            else File.WriteAllText(path, text);
            return path;
        }

        [Test]
        public void Scan_ListsSpritesScenesClipsAndFonts_ByKindThenName()
        {
            Put("Source/b.atlas/zed.png");
            Put("Source/a.atlas/ant.png");
            Put("Source/a.atlas/atlas.json", "{}");
            Put("Source/level.scene.json", "{}");
            Put("Source/hero.anim.json", "{ \"format\": \"flint.animations\", \"version\": 1, \"clips\": [ { \"name\": \"run\", \"fps\": 8, \"frames\": [\"ant\"] }, { \"name\": \"idle\", \"fps\": 1, \"frames\": [\"ant\"] } ] }");
            Put("Source/broken.anim.json", "{");
            Put("Source/ui.font.json", "{}");
            Put("Source/notes.txt", "x");
            Put("Source/level.tilemap.json", "{}");

            var all = AssetCatalog.Scan(source);
            CollectionAssert.AreEqual(new[]
            {
                "Sprite ant", "Sprite zed", "Scene level", "Animation broken", "Animation idle", "Animation run", "Font ui", "Tilemap level",
            }, all.Select(a => $"{a.Kind} {a.Name}").ToArray());
            Assert.AreEqual("a", all[0].Atlas);
            StringAssert.EndsWith("ant.png", all[0].Path);
            Assert.IsNotNull(all.Single(a => a.Name == "broken").Problem);
            Assert.IsNull(all.Single(a => a.Name == "run").Problem);
            Assert.IsEmpty(AssetCatalog.Scan(Path.Combine(root, "nothing")));
        }

        [Test]
        public void Scan_ListsTables_AndSaysWhyOneCannotBeUsed()
        {
            Put("Source/cards.table.json", "{ \"format\": \"flint.table\", \"version\": 1, \"columns\": [ { \"name\": \"id\", \"type\": \"text\" } ], \"rows\": [] }");
            Put("Source/broken.table.json", "{");

            var all = AssetCatalog.Scan(source);

            CollectionAssert.AreEqual(new[] { "Table broken", "Table cards" }, all.Select(a => $"{a.Kind} {a.Name}").ToArray());
            Assert.IsNotNull(all[0].Problem);
            Assert.IsNull(all[1].Problem);
        }

        [Test]
        public void Scan_ListsInterfacesAndEffects_AndBrokenEffectFiles()
        {
            Put("Source/hud.ui.json", "{}");
            Put("Source/hits.fx.json", "{ \"format\": \"flint.effects\", \"version\": 1, \"effects\": [ { \"name\": \"spark\", \"sprite\": \"a\" } ] }");
            Put("Source/bad.fx.json", "{");
            var all = AssetCatalog.Scan(source);
            CollectionAssert.AreEqual(new[] { "Interface hud", "Effect bad", "Effect spark" },
                all.Select(a => $"{a.Kind} {a.Name}").ToArray());
            Assert.IsNotNull(all[1].Problem);
        }

        [Test]
        public void Filter_MatchesNameAndKind()
        {
            Put("Source/a.atlas/hero_walk.png");
            Put("Source/hero.scene.json", "{}");
            var all = AssetCatalog.Scan(source);
            Assert.AreEqual(2, AssetCatalog.Filter(all, "HERO", null).Count);
            Assert.AreEqual("hero_walk", AssetCatalog.Filter(all, "hero", AssetKind.Sprite).Single().Name);
            Assert.AreEqual(2, AssetCatalog.Filter(all, "", null).Count);
            Assert.IsEmpty(AssetCatalog.Filter(all, "x", null));
        }

        [Test]
        public void Import_CopiesAPictureIntoAnAtlas_UnderACleanName()
        {
            var picture = Put("outside/My Hero (1).PNG");
            var imported = AssetCatalog.Import(source, "sprites", picture);
            Assert.AreEqual(Path.Combine(source, "sprites.atlas", "My-Hero-1.png"), imported);
            CollectionAssert.AreEqual(PngStart, File.ReadAllBytes(imported));
            Assert.IsTrue(File.Exists(picture), "the original stays");
            Assert.AreEqual("My-Hero-1", AssetCatalog.Scan(source).Single().Name);
        }

        [Test]
        public void Import_Refuses_WhatWouldBreakTheContent()
        {
            Put("Source/a.atlas/coin.png");
            var duplicate = Put("outside/coin.png");
            StringAssert.Contains("coin", Assert.Throws<FlintAssetException>(() => AssetCatalog.Import(source, "b", duplicate)).Message);
            var text = Put("outside/fake.png", "not a picture");
            StringAssert.Contains("PNG", Assert.Throws<FlintAssetException>(() => AssetCatalog.Import(source, "a", text)).Message);
            var jpeg = Put("outside/photo.jpg");
            Assert.Throws<FlintAssetException>(() => AssetCatalog.Import(source, "a", jpeg));
            Assert.Throws<FlintAssetException>(() => AssetCatalog.Import(source, "a", Path.Combine(root, "missing.png")));
            var fine = Put("outside/gem.png");
            foreach (var atlas in new[] { "", "../up", "a/b", ".." })
                Assert.Throws<FlintAssetException>(() => AssetCatalog.Import(source, atlas, fine), atlas);
            var unnamed = Put("outside/().png");
            Assert.Throws<FlintAssetException>(() => AssetCatalog.Import(source, "a", unnamed));
            Assert.AreEqual(1, AssetCatalog.Scan(source).Count);
        }
    }
}

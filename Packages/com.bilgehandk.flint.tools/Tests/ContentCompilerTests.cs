using System;
using System.IO;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Tools.Tests
{
    public sealed class ContentCompilerTests
    {
        private string root, source, textures, binaries;

        [SetUp]
        public void SetUp()
        {
            // Outside Assets, so nothing is imported.
            root = Path.GetFullPath(Path.Combine("Temp", "FlintContent", Guid.NewGuid().ToString("N")));
            source = Path.Combine(root, "source");
            textures = Path.Combine(root, "textures");
            binaries = Path.Combine(root, "binaries");
            Directory.CreateDirectory(source);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        // A w x h image whose pixel (x, y) is (base + x, base + y, 0, 255), so positions can be checked.
        private void Png(string relative, int width, int height, byte shade)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * height];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    pixels[y * width + x] = new Color32((byte)(shade + x), (byte)(shade + y), shade, 255);
            texture.SetPixels32(pixels);
            var path = Path.Combine(source, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
        }

        private void Compile() => ContentCompiler.CompileFolder(source, textures, binaries);

        private (SpriteAtlas atlas, Color32[] pixels, int width) Load(string name)
        {
            var atlas = SpriteAtlas.Load(File.ReadAllBytes(Path.Combine(binaries, name + ".atlas.bytes")));
            var texture = new Texture2D(2, 2);
            texture.LoadImage(File.ReadAllBytes(Path.Combine(textures, name + ".png")));
            var pixels = texture.GetPixels32();
            var width = texture.width;
            Assert.AreEqual(atlas.Width, texture.width);
            Assert.AreEqual(atlas.Height, texture.height);
            UnityEngine.Object.DestroyImmediate(texture);
            return (atlas, pixels, width);
        }

        [Test]
        public void Compiler_CompilesTheMixerAndTheInputMap()
        {
            File.WriteAllText(Path.Combine(source, "mixer.json"),
                "{ \"format\": \"flint.mixer\", \"version\": 1, \"buses\": [ { \"name\": \"effects\" } ] }");
            File.WriteAllText(Path.Combine(source, "input.json"),
                "{ \"format\": \"flint.input\", \"version\": 1, \"actions\": [ { \"name\": \"jump\", \"keys\": [ \"Space\" ] } ] }");

            Compile();

            Assert.DoesNotThrow(() => MixerAsset.Load(File.ReadAllBytes(Path.Combine(binaries, "mixer.bytes"))));
            Assert.AreEqual("jump", InputMap.Load(File.ReadAllBytes(Path.Combine(binaries, "input.bytes")))[0].Name);
            Assert.AreEqual("input.bytes", ContentCompiler.ProjectFile(source, "input"));
            Assert.IsNull(ContentCompiler.ProjectFile(source, "layers.missing"));
        }

        [TestCase("Spcae")]
        [TestCase("32")]
        public void Compiler_RefusesAKeyThatDoesNotExist(string key)
        {
            File.WriteAllText(Path.Combine(source, "input.json"),
                "{ \"format\": \"flint.input\", \"version\": 1, \"actions\": [ { \"name\": \"jump\", \"keys\": [ \"" + key + "\" ] } ] }");

            var error = Assert.Throws<FlintAssetException>(Compile);

            StringAssert.Contains("input.json", error.Message);
            StringAssert.Contains(key, error.Message);
        }

        [Test]
        public void Compiler_Scene_TakesLinkedPrefabsFromTheSameFolder()
        {
            File.WriteAllText(Path.Combine(source, "mover.prefab.json"),
                "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [ { \"components\": { \"flint.velocity\": { \"Value\": [1, 0] } } } ] }");
            File.WriteAllText(Path.Combine(source, "level.scene.json"),
                "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [ { \"prefab\": \"mover\" } ] }");

            Compile();

            using var world = new World(4);
            var schema = ComponentSchema.CreateStandard();
            schema.RegisterStores(world, 4);
            using var template = SceneAsset.Load(File.ReadAllBytes(Path.Combine(binaries, "level.scene.bytes"))).Bind(world, schema);
            template.Instantiate();
            Assert.AreEqual(1, world.Store<Velocity2D>().Count);
        }

        [Test]
        public void Compiler_ScenesAndPrefabs_UseTheNamedLayers()
        {
            File.WriteAllText(Path.Combine(source, "layers.json"),
                "{ \"format\": \"flint.layers\", \"version\": 1, \"layers\": [ { \"name\": \"Front\", \"value\": 5 } ] }");
            File.WriteAllText(Path.Combine(source, "mark.prefab.json"),
                "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [ { \"components\": { \"flint.sprite\": { \"Layer\": \"Front\" } } } ] }");
            File.WriteAllText(Path.Combine(source, "level.scene.json"),
                "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [ { \"prefab\": \"mark\" } ] }");

            Compile();

            using var world = new World(4);
            var schema = ComponentSchema.CreateStandard();
            schema.RegisterStores(world, 4);
            foreach (var file in new[] { "level.scene.bytes", "mark.prefab.bytes" })
            {
                using var template = SceneAsset.Load(File.ReadAllBytes(Path.Combine(binaries, file))).Bind(world, schema);
                Assert.AreEqual(5, world.Store<Sprite2D>().Get(template.Instantiate()[0]).Layer, file);
            }

            Assert.IsFalse(File.Exists(Path.Combine(binaries, "layers.bytes")));
        }

        [Test]
        public void Compiler_Atlas_CopiesEveryPixelAndDescribesTheSprites()
        {
            Png("ui.atlas/beta.png", 8, 4, 100);
            Png("ui.atlas/alpha.png", 5, 7, 10);
            File.WriteAllText(Path.Combine(source, "ui.atlas", "atlas.json"),
                "{ \"pixelsPerUnit\": 4, \"padding\": 2, \"sprites\": [ { \"name\": \"beta\", \"pivot\": [0.5, 0] } ] }");
            Compile();

            var (atlas, pixels, width) = Load("ui");
            Assert.AreEqual(2, atlas.Sprites.Count);
            Assert.AreEqual("alpha", atlas.Sprites[0].Name, "sprites are ordered by name");
            Assert.AreEqual(new float2(0.5f, 0.5f), atlas.Sprites[0].Info.Pivot);
            Assert.AreEqual(new float2(0.5f, 0), atlas.Sprites[1].Info.Pivot);
            Assert.AreEqual(new float2(2, 1), atlas.Sprites[1].Info.Size, "8 x 4 px at 4 px per unit");

            var shades = new[] { (byte)10, (byte)100 };
            var sizes = new[] { new int2(5, 7), new int2(8, 4) };
            for (var s = 0; s < 2; s++)
            {
                var uv = atlas.Sprites[s].Info.Uv * new float4(atlas.Width, atlas.Height, atlas.Width, atlas.Height);
                var min = (int2)math.round(uv.xy);
                Assert.AreEqual(sizes[s], (int2)math.round(uv.zw) - min);
                // Inside the rectangle the source, in the padding ring the nearest edge pixel.
                for (var y = -2; y < sizes[s].y + 2; y++)
                    for (var x = -2; x < sizes[s].x + 2; x++)
                    {
                        var nearest = math.clamp(new int2(x, y), 0, sizes[s] - 1);
                        var actual = pixels[(min.y + y) * width + min.x + x];
                        var expected = new Color32((byte)(shades[s] + nearest.x), (byte)(shades[s] + nearest.y), shades[s], 255);
                        Assert.AreEqual(expected, actual, $"sprite {s} pixel {x},{y}");
                    }
            }
        }

        [Test]
        public void Compiler_Scene_IsCompiledWithTheGivenSchema()
        {
            File.WriteAllText(Path.Combine(source, "level.scene.json"),
                "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [ { \"name\": \"p\", \"components\": { \"flint.position\": { \"Value\": [1, 2] } } } ] }");
            Compile();
            var scene = SceneAsset.Load(File.ReadAllBytes(Path.Combine(binaries, "level.scene.bytes")));
            Assert.AreEqual(1, scene.EntityCount);
            Assert.AreEqual(0, scene.IndexOf("p"));
        }

        [Test]
        public void Compiler_Unchanged_FilesAreNotRewritten()
        {
            Png("a.atlas/x.png", 4, 4, 1);
            Compile();
            var files = new[] { Path.Combine(textures, "a.png"), Path.Combine(binaries, "a.atlas.bytes") };
            var old = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            foreach (var file in files) File.SetLastWriteTimeUtc(file, old);
            Compile();
            foreach (var file in files) Assert.AreEqual(old, File.GetLastWriteTimeUtc(file), file);

            Png("a.atlas/x.png", 4, 4, 2);
            Compile();
            foreach (var file in new[] { files[0] }) Assert.AreNotEqual(old, File.GetLastWriteTimeUtc(file), file);
        }

        [Test]
        public void Compiler_Errors_NameTheFile()
        {
            File.WriteAllText(Path.Combine(source, "broken.scene.json"), "{");
            StringAssert.Contains("broken.scene.json", Assert.Throws<FlintAssetException>(Compile).Message);
            File.Delete(Path.Combine(source, "broken.scene.json"));

            Directory.CreateDirectory(Path.Combine(source, "bad.atlas"));
            File.WriteAllText(Path.Combine(source, "bad.atlas", "x.png"), "not a png");
            StringAssert.Contains("x.png", Assert.Throws<FlintAssetException>(Compile).Message);

            Png("bad.atlas/x.png", 40, 40, 1);
            File.WriteAllText(Path.Combine(source, "bad.atlas", "atlas.json"), "{ \"maxSize\": 32 }");
            StringAssert.Contains("bad.atlas", Assert.Throws<FlintAssetException>(Compile).Message);

            File.WriteAllText(Path.Combine(source, "bad.atlas", "atlas.json"), "{ \"sprites\": [ { \"name\": \"ghost\" } ] }");
            StringAssert.Contains("ghost", Assert.Throws<FlintAssetException>(Compile).Message);

            File.WriteAllText(Path.Combine(source, "bad.atlas", "atlas.json"), "{ \"pixelsPerUnit\": 0 }");
            StringAssert.Contains("pixelsPerUnit", Assert.Throws<FlintAssetException>(Compile).Message);

            File.WriteAllText(Path.Combine(source, "bad.atlas", "atlas.json"), "{ nonsense");
            StringAssert.Contains("atlas.json", Assert.Throws<FlintAssetException>(Compile).Message);

            Assert.Throws<DirectoryNotFoundException>(() => ContentCompiler.CompileFolder(Path.Combine(root, "nope"), textures, binaries));
        }

        [Test]
        public void Compiler_AnimationsAndFonts_BecomeBinaries()
        {
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "hero.anim.json"),
                "{ \"format\": \"flint.animations\", \"version\": 1, \"clips\": [ { \"name\": \"run\", \"fps\": 8, \"frames\": [\"a\"] } ] }");
            File.WriteAllText(Path.Combine(source, "mono.font.json"),
                "{ \"format\": \"flint.font\", \"version\": 1, \"sheet\": \"sheet\", \"characters\": [\"0123\"] }");
            Compile();

            var clips = AnimationAsset.Load(File.ReadAllBytes(Path.Combine(binaries, "hero.anim.bytes")));
            Assert.AreEqual("run", clips.Clips[0].Name);
            Assert.AreEqual("sheet", FontAsset.Load(File.ReadAllBytes(Path.Combine(binaries, "mono.font.bytes"))).Sheet);
        }

        [Test]
        public void CompileFolder_CompilesTexts()
        {
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "game.strings.json"),
                "{ \"format\": \"flint.strings\", \"version\": 1, \"languages\": [\"tr\"], \"strings\": { \"a\": [\"ş\"] } }");
            Compile();
            Assert.AreEqual("ş", TextTable.Load(File.ReadAllBytes(Path.Combine(binaries, "game.strings.bytes")))["a"]);
        }

        [Test]
        public void CompileFolder_CompilesDialoguesAndTables()
        {
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "village.dialogue.json"),
                "{ \"format\": \"flint.dialogue\", \"version\": 1, \"dialogues\": { \"hi\": { \"start\": \"a\", \"nodes\": { \"a\": { \"text\": \"Hello\" } } } } }");
            File.WriteAllText(Path.Combine(source, "items.table.json"),
                "{ \"format\": \"flint.table\", \"version\": 1, \"columns\": [ { \"name\": \"id\", \"type\": \"text\" } ], \"rows\": [ [ \"key\" ] ] }");
            Compile();
            Assert.IsTrue(DialogueAsset.Load(File.ReadAllBytes(Path.Combine(binaries, "village.dialogue.bytes"))).TryGet("hi", out _));
            Assert.AreEqual(1, DataTable.Load(File.ReadAllBytes(Path.Combine(binaries, "items.table.bytes"))).RowCount);
        }

        [TestCase("bad.dialogue.json")]
        [TestCase("bad.table.json")]
        public void CompileFolder_NamesTheBrokenStoryFile(string name)
        {
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, name), "{}");
            var error = Assert.Throws<FlintAssetException>(Compile);
            StringAssert.Contains(name, error.Message);
        }

        [Test]
        public void CompileFolder_CompilesEffects()
        {
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "hits.fx.json"),
                "{ \"format\": \"flint.effects\", \"version\": 1, \"effects\": [ { \"name\": \"a\", \"sprite\": \"b\" } ] }");
            Compile();
            Assert.AreEqual(1, EffectAsset.Load(File.ReadAllBytes(Path.Combine(binaries, "hits.fx.bytes"))).Effects.Count);
        }

        [Test]
        public void CompileFolder_CompilesInterfaceLayouts()
        {
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "hud.ui.json"),
                "{ \"format\": \"flint.ui\", \"version\": 1, \"elements\": [ { \"name\": \"a\", \"kind\": \"panel\", \"size\": [1, 1] } ] }");
            Compile();
            Assert.AreEqual(1, UiLayout.Load(File.ReadAllBytes(Path.Combine(binaries, "hud.ui.bytes"))).Count);
        }

        [Test]
        public void Compiler_Tilemaps_BecomeBinaries()
        {
            File.WriteAllText(Path.Combine(source, "level.tilemap.json"),
                "{ \"format\": \"flint.tilemap\", \"version\": 1, \"tiles\": [ { \"sprite\": \"a\" } ], \"rows\": [ \"0\" ] }");
            Compile();
            var map = TileMapAsset.Load(File.ReadAllBytes(Path.Combine(binaries, "level.tilemap.bytes")));
            Assert.AreEqual(0, map.KindAt(0));
        }

        [TestCase("broken.tilemap.json")]
        [TestCase("broken.anim.json")]
        [TestCase("broken.font.json")]
        public void Compiler_BrokenAnimationOrFont_NamesTheFile(string file)
        {
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, file), "{ }");
            StringAssert.Contains(file, Assert.Throws<FlintAssetException>(Compile).Message);
        }

        private const string ImportFolder = "Assets/FlintImportTest";

        private UnityEditor.TextureImporter Import(string options = null)
        {
            if (options != null) File.WriteAllText(Path.Combine(source, "wide.atlas", "atlas.json"), options);
            ContentCompiler.CompileFolder(source, ImportFolder, binaries);
            ContentCompiler.ImportAtlasTextures(source, ImportFolder);
            return (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(ImportFolder + "/wide.png");
        }

        [Test]
        public void Compiler_Import_KeepsPixelArtSettings_AndTheFullSizeOfLargeAtlases()
        {
            Png("wide.atlas/strip.png", 2100, 4, 1);
            try
            {
                var importer = Import();
                var texture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(ImportFolder + "/wide.png");
                Assert.AreEqual(4096, texture.width, "an atlas above 2048 pixels must not be scaled down");
                Assert.AreEqual(FilterMode.Point, importer.filterMode);
                Assert.IsFalse(importer.mipmapEnabled);
                Assert.AreEqual(UnityEditor.TextureImporterCompression.Uncompressed, importer.textureCompression);
                Assert.IsFalse(importer.GetPlatformTextureSettings("Android").overridden);
                Assert.IsFalse(importer.GetPlatformTextureSettings("iPhone").overridden);
            }
            finally
            {
                UnityEditor.AssetDatabase.DeleteAsset(ImportFolder);
            }
        }

        [TestCase("astc4x4", UnityEditor.TextureImporterFormat.ASTC_4x4)]
        [TestCase("astc6x6", UnityEditor.TextureImporterFormat.ASTC_6x6)]
        [TestCase("astc8x8", UnityEditor.TextureImporterFormat.ASTC_8x8)]
        public void Compiler_Import_CompressesForPhonesOnlyWhenAsked(string value, UnityEditor.TextureImporterFormat format)
        {
            Png("wide.atlas/a.png", 16, 16, 1);
            try
            {
                var importer = Import("{ \"mobileCompression\": \"" + value + "\" }");
                foreach (var platform in new[] { "Android", "iPhone" })
                {
                    var settings = importer.GetPlatformTextureSettings(platform);
                    Assert.IsTrue(settings.overridden, platform);
                    Assert.AreEqual(format, settings.format, platform);
                }

                Assert.AreEqual(UnityEditor.TextureImporterCompression.Uncompressed, importer.textureCompression, "desktop stays exact");
                importer = Import("{ \"mobileCompression\": \"none\" }");
                Assert.IsFalse(importer.GetPlatformTextureSettings("Android").overridden, "switching back removes the override");
                Assert.IsFalse(importer.GetPlatformTextureSettings("iPhone").overridden);
            }
            finally
            {
                UnityEditor.AssetDatabase.DeleteAsset(ImportFolder);
            }
        }

        [Test]
        public void Compiler_UnknownCompression_IsAnError()
        {
            Png("wide.atlas/a.png", 4, 4, 1);
            File.WriteAllText(Path.Combine(source, "wide.atlas", "atlas.json"), "{ \"mobileCompression\": \"zip\" }");
            StringAssert.Contains("mobileCompression", Assert.Throws<FlintAssetException>(Compile).Message);
        }
    }
}

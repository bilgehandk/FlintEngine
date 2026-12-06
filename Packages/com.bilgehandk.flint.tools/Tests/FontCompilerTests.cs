using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Flint.Tools.Tests
{
    public sealed class FontCompilerTests
    {
        private const string Noto = "Packages/com.bilgehandk.flint.tools/Fonts/NotoSans-Regular.ttf";
        private const string Turkish = "çğıöşüÇĞİÖŞÜ";
        private string root, source, textures, binaries;

        [SetUp]
        public void SetUp()
        {
            root = Path.GetFullPath(Path.Combine("Temp", "FlintFonts", Guid.NewGuid().ToString("N")));
            source = Path.Combine(root, "source");
            textures = Path.Combine(root, "textures");
            binaries = Path.Combine(root, "binaries");
            Directory.CreateDirectory(Path.Combine(source, "ui.atlas"));
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        private void Options(string json) => File.WriteAllText(Path.Combine(source, "ui.atlas", "atlas.json"), json);

        private void Font(string rest = "") =>
            Options("{ \"fonts\": [ { \"name\": \"menu\", \"file\": \"" + Noto + "\", \"size\": 32" + rest + " } ] }");

        private void Compile() => ContentCompiler.CompileFolder(source, textures, binaries);

        private GlyphFontAsset Read() => GlyphFontAsset.Load(File.ReadAllBytes(Path.Combine(binaries, "menu.font.bytes")));

        private static FontGlyph Glyph(GlyphFontAsset font, char character) => font.Glyphs.Single(g => g.Character == character);

        [Test]
        public void TrueType_BecomesASheetInTheAtlas_WithTurkishLetters()
        {
            Font();
            Compile();
            var font = Read();
            Assert.AreEqual("menu", font.Sheet);
            foreach (var character in "AZaz09 ?.," + Turkish) Glyph(font, character);
            Assert.Greater(Glyph(font, 'W').Advance, Glyph(font, 'i').Advance * 2, "proportional");
            Assert.AreEqual(0, Glyph(font, ' ').Width);
            Assert.Greater(Glyph(font, ' ').Advance, 0);
            Assert.Less(Glyph(font, 'g').OffsetY, Glyph(font, 'o').OffsetY - 3, "g reaches below the baseline");
            Assert.Greater(Glyph(font, 'İ').Height, Glyph(font, 'I').Height + 2, "the dot is above the letter");
            Assert.That(font.LineHeight, Is.InRange(32f, 52f));

            var atlas = SpriteAtlas.Load(File.ReadAllBytes(Path.Combine(binaries, "ui.atlas.bytes")));
            var sheet = atlas.Sprites.Single(s => s.Name == "menu");
            Assert.AreEqual(new float2(font.SheetWidth, font.SheetHeight) / 16, sheet.Info.Size);

            // The glyph's pixels are white with the coverage in alpha.
            var texture = new Texture2D(2, 2);
            texture.LoadImage(File.ReadAllBytes(Path.Combine(textures, "ui.png")));
            var origin = (int2)math.round(sheet.Info.Uv.xy * new float2(texture.width, texture.height));
            var g = Glyph(font, 'H');
            var pixels = texture.GetPixels32();
            var solid = 0;
            for (var y = 0; y < g.Height; y++)
                for (var x = 0; x < g.Width; x++)
                {
                    var pixel = pixels[(origin.y + g.Y + y) * texture.width + origin.x + g.X + x];
                    Assert.AreEqual(255, pixel.r);
                    if (pixel.a > 200) solid++;
                }
            UnityEngine.Object.DestroyImmediate(texture);
            Assert.Greater(solid, g.Width * g.Height / 5);

            // And the runtime reads it.
            using var library = new SpriteLibrary();
            library.AddAtlas(atlas);
            using var runtime = BitmapFont.Load(font.ToBytes(), library, "menu");
            Assert.Greater(runtime.Measure("PİŞTİ", 1).x, 0);
        }

        [Test]
        public void Characters_CanBeListed()
        {
            Font(", \"characters\": \"AİA\"");
            Compile();
            CollectionAssert.AreEquivalent(new[] { ' ', '?', 'A', 'İ' }, Read().Glyphs.Select(g => g.Character).ToArray());
        }

        [Test]
        public void TheFile_MayBeRelativeToTheAtlasFolder()
        {
            File.Copy(Path.GetFullPath(Noto), Path.Combine(source, "own.ttf"));
            Options("{ \"fonts\": [ { \"name\": \"menu\", \"file\": \"../own.ttf\", \"characters\": \"A\" } ] }");
            Compile();
            Assert.Greater(Read().LineHeight, 48, "48 pixels unless a size is given");
        }

        [TestCase("{ \"fonts\": [ { \"file\": \"x.ttf\" } ] }", "name")]
        [TestCase("{ \"fonts\": [ { \"name\": \"menu\" } ] }", "file")]
        [TestCase("{ \"fonts\": [ { \"name\": \"menu\", \"file\": \"ghost.ttf\" } ] }", "ghost.ttf")]
        [TestCase("{ \"fonts\": [ { \"name\": \"menu\", \"file\": \"Noto\", \"size\": 4 } ] }", "size")]
        [TestCase("{ \"fonts\": [ { \"name\": \"menu\", \"file\": \"Noto\", \"characters\": \"漢\" } ] }", "U+6F22")]
        [TestCase("{ \"fonts\": [ { \"name\": \"dot\", \"file\": \"Noto\" } ] }", "dot")]
        [TestCase("{ \"fonts\": [ { \"name\": \"menu\", \"file\": \"Noto\" }, { \"name\": \"menu\", \"file\": \"Noto\" } ] }", "menu")]
        [TestCase("{ \"fonts\": [ { \"name\": \"menu\", \"file\": \"Noto\", \"size\": 200 } ], \"maxSize\": 256 }", "ui.atlas")]
        [TestCase("{ \"filter\": \"blurry\" }", "filter")]
        public void Mistakes_AreNamed(string options, string expected)
        {
            var dot = new Texture2D(1, 1);
            File.WriteAllBytes(Path.Combine(source, "ui.atlas", "dot.png"), dot.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(dot);
            Options(options.Replace("\"Noto\"", "\"" + Noto + "\""));
            StringAssert.Contains(expected, Assert.Throws<FlintAssetException>(Compile).Message);
        }

        [Test]
        public void AFontFileOfTheSameName_IsRefused()
        {
            Font();
            File.WriteAllText(Path.Combine(source, "menu.font.json"),
                "{ \"format\": \"flint.font\", \"version\": 1, \"sheet\": \"s\", \"characters\": [\"0\"] }");
            StringAssert.Contains("menu.font.json", Assert.Throws<FlintAssetException>(Compile).Message);
            Assert.IsFalse(File.Exists(Path.Combine(binaries, "menu.font.bytes")), "refused before anything is written");
        }

        [Test]
        public void TwoAtlases_MayNotWriteTheSameFont_AndNothingIsWritten()
        {
            Font(", \"characters\": \"A\"");
            Directory.CreateDirectory(Path.Combine(source, "hud.atlas"));
            File.Copy(Path.Combine(source, "ui.atlas", "atlas.json"), Path.Combine(source, "hud.atlas", "atlas.json"));
            var message = Assert.Throws<FlintAssetException>(Compile).Message;
            StringAssert.Contains("menu", message);
            StringAssert.Contains("hud.atlas", message);
            Assert.IsFalse(File.Exists(Path.Combine(binaries, "menu.font.bytes")));
            Assert.Throws<FlintAssetException>(() => ContentCompiler.CompileAtlases(source, textures, binaries));
        }

        [TestCase("{ }", FilterMode.Point)]
        [TestCase("{ \"filter\": \"bilinear\" }", FilterMode.Bilinear)]
        public void Filter_IsAppliedToTheImportedTexture(string options, FilterMode expected)
        {
            const string folder = "Assets/FlintFontTest";
            try
            {
                var dot = new Texture2D(4, 4);
                File.WriteAllBytes(Path.Combine(source, "ui.atlas", "dot.png"), dot.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(dot);
                Options(options);
                ContentCompiler.CompileFolder(source, folder, binaries);
                ContentCompiler.ImportAtlasTextures(source, folder);
                Assert.AreEqual(expected, AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "/ui.png").filterMode);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}

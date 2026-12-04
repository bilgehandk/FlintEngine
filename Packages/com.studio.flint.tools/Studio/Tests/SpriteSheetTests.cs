using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using UnityEngine;

namespace Flint.Studio.Tests
{
    // Cutting a sprite sheet into the pictures of an atlas.
    public sealed class SpriteSheetTests
    {
        private string root, source;

        [SetUp]
        public void SetUp()
        {
            root = Path.GetFullPath(Path.Combine("Temp", "FlintSheets", Guid.NewGuid().ToString("N")));
            source = Path.Combine(root, "Source");
            Directory.CreateDirectory(source);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        // Cells of 4 x 2 pixels, each of one colour; a clear cell is left out of the list.
        private string Sheet(int columns, int rows, params Color32?[] cells)
        {
            var texture = new Texture2D(columns * 4, rows * 2, TextureFormat.RGBA32, false);
            for (var y = 0; y < rows * 2; y++)
            for (var x = 0; x < columns * 4; x++)
            {
                // Cells are counted from the top left, pixels from the bottom left.
                var cell = (rows - 1 - y / 2) * columns + x / 4;
                texture.SetPixel(x, y, cells[cell] ?? new Color32(0, 0, 0, 0));
            }

            var path = Path.Combine(root, "My Gems.png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            return path;
        }

        private static Color32 First(string file)
        {
            var texture = new Texture2D(2, 2);
            texture.LoadImage(File.ReadAllBytes(file));
            Assert.AreEqual(4, texture.width);
            Assert.AreEqual(2, texture.height);
            var pixel = (Color32)texture.GetPixel(0, 0);
            UnityEngine.Object.DestroyImmediate(texture);
            return pixel;
        }

        [Test]
        public void Slicing_NumbersTheCellsFromTheTopLeft_AndLeavesClearOnesOut()
        {
            Color32 red = new Color32(255, 0, 0, 255), green = new Color32(0, 255, 0, 255), blue = new Color32(0, 0, 255, 255);
            var sheet = Sheet(2, 2, red, null, green, blue);

            var names = SpriteSheet.Slice(source, "gems", sheet, 4, 2);

            CollectionAssert.AreEqual(new[] { "My-Gems-0", "My-Gems-1", "My-Gems-2" }, names);
            var folder = Path.Combine(source, "gems.atlas");
            Assert.AreEqual(red, First(Path.Combine(folder, "My-Gems-0.png")));
            Assert.AreEqual(green, First(Path.Combine(folder, "My-Gems-1.png")));
            Assert.AreEqual(blue, First(Path.Combine(folder, "My-Gems-2.png")));
            Assert.AreEqual(3, AssetCatalog.Scan(source).Count);
        }

        [Test]
        public void ASheetThatDoesNotFit_IsRefused_AndNothingIsWritten()
        {
            Color32 white = new Color32(255, 255, 255, 255);
            var sheet = Sheet(2, 1, white, white);

            Assert.Throws<FlintAssetException>(() => SpriteSheet.Slice(source, "gems", sheet, 3, 2), "not a multiple");
            Assert.Throws<FlintAssetException>(() => SpriteSheet.Slice(source, "gems", sheet, 0, 2));
            Assert.Throws<FlintAssetException>(() => SpriteSheet.Slice(source, "gems", sheet, 4, -2));
            Assert.Throws<FlintAssetException>(() => SpriteSheet.Slice(source, "gems", Path.Combine(root, "none.png"), 4, 2));
            File.WriteAllText(Path.Combine(root, "text.png"), "not a picture");
            Assert.Throws<FlintAssetException>(() => SpriteSheet.Slice(source, "gems", Path.Combine(root, "text.png"), 4, 2));
            Assert.IsEmpty(AssetCatalog.Scan(source));
        }

        [Test]
        public void ATakenName_UndoesTheWholeSlice()
        {
            Color32 white = new Color32(255, 255, 255, 255);
            var sheet = Sheet(2, 1, white, white);
            Directory.CreateDirectory(Path.Combine(source, "art.atlas"));
            File.Copy(sheet, Path.Combine(source, "art.atlas", "My-Gems-1.png"));

            Assert.Throws<FlintAssetException>(() => SpriteSheet.Slice(source, "gems", sheet, 4, 2));

            Assert.AreEqual("art", AssetCatalog.Scan(source).Single().Atlas);
        }

        [Test]
        public void ASheetOfClearCells_IsRefused()
        {
            var sheet = Sheet(1, 1, new Color32?[] { null });

            Assert.Throws<FlintAssetException>(() => SpriteSheet.Slice(source, "gems", sheet, 4, 2));
        }
    }
}

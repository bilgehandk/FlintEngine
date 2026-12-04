using System.Collections.Generic;
using System.IO;
using Flint.Core;
using UnityEngine;

namespace Flint.Studio
{
    /// <summary>Cuts a picture that holds a grid of sprites into the single pictures of an atlas.</summary>
    public static class SpriteSheet
    {
        /// <summary>
        /// Writes every cell of <paramref name="width"/> by <paramref name="height"/> pixels of a PNG into an atlas of the
        /// source folder and returns their names: the file's name followed by <c>-0</c>, <c>-1</c> and so on, from the
        /// top left, row by row. Cells that are wholly clear are left out. Throws <see cref="FlintAssetException"/>, and
        /// writes nothing, when the sheet is not a whole number of cells or a name is taken.
        /// </summary>
        public static IReadOnlyList<string> Slice(string sourceFolder, string atlas, string file, int width, int height)
        {
            if (width <= 0 || height <= 0) throw new FlintAssetException("A cell is at least one pixel each way.");
            if (!File.Exists(file)) throw new FlintAssetException($"There is no file {file}.");
            var sheet = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var cell = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var scratch = Path.Combine(Path.GetTempPath(), "flint-sheet-" + Path.GetRandomFileName());
            var written = new List<string>();
            var done = false;
            try
            {
                if (!sheet.LoadImage(File.ReadAllBytes(file))) throw new FlintAssetException($"{Path.GetFileName(file)} is not a PNG picture.");
                if (sheet.width % width != 0 || sheet.height % height != 0)
                    throw new FlintAssetException($"{sheet.width} × {sheet.height} pixels are not a whole number of {width} × {height} cells.");
                Directory.CreateDirectory(scratch);
                var stem = Path.GetFileNameWithoutExtension(file);
                var names = new List<string>();
                var pixels = sheet.GetPixels32();
                var part = new Color32[width * height];
                // Texture rows run upwards; cells are counted from the top.
                for (var bottom = sheet.height - height; bottom >= 0; bottom -= height)
                for (var left = 0; left < sheet.width; left += width)
                {
                    var clear = true;
                    for (var y = 0; y < height; y++)
                    for (var x = 0; x < width; x++)
                    {
                        var pixel = pixels[(bottom + y) * sheet.width + left + x];
                        part[y * width + x] = pixel;
                        clear &= pixel.a == 0;
                    }

                    if (clear) continue;
                    cell.SetPixels32(part);
                    var piece = Path.Combine(scratch, $"{stem}-{names.Count}.png");
                    File.WriteAllBytes(piece, cell.EncodeToPNG());
                    var target = AssetCatalog.Import(sourceFolder, atlas, piece);
                    written.Add(target);
                    names.Add(Path.GetFileNameWithoutExtension(target));
                }

                if (names.Count == 0) throw new FlintAssetException($"Every cell of {Path.GetFileName(file)} is clear.");
                done = true;
                return names;
            }
            finally
            {
                if (!done)
                    foreach (var target in written) File.Delete(target);
                Object.DestroyImmediate(sheet);
                Object.DestroyImmediate(cell);
                if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
            }
        }
    }
}

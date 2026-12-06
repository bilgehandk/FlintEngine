using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using TrueTypeFont = UnityEngine.TextCore.Text.FontAsset;

namespace Flint.Tools
{
    /// <summary>Draws characters of a TrueType or OpenType file into a sheet, with Unity's own font engine.</summary>
    internal static class FontRasterizer
    {
        private const int Padding = 2;
        private const int WorkingSize = 2048;

        /// <summary>ASCII, the Latin letters of western Europe and Turkish, and the usual punctuation and money signs.</summary>
        public static string DefaultCharacters()
        {
            var characters = new StringBuilder();
            for (var c = '!'; c <= '~'; c++) characters.Append(c);
            for (var c = '\u00C0'; c <= '\u00FF'; c++) characters.Append(c);
            characters.Append("ĞğİıŞşŒœ¡¿«»°·×–—‘’“”•…€₺");
            return characters.ToString();
        }

        /// <summary>
        /// The sheet, white with the coverage of each pixel in alpha, and the font that describes it. The space and '?'
        /// are always included.
        /// </summary>
        public static GlyphFontAsset Rasterize(string file, string sheetName, int size, string characters, int maxSize,
            out Color32[] sheet, out int2 sheetSize)
        {
            var wanted = new List<char>();
            var seen = new HashSet<char>();
            foreach (var character in " ?" + characters)
                if (!char.IsControl(character) && seen.Add(character)) wanted.Add(character);
            wanted.Sort();

            var font = TrueTypeFont.CreateFontAsset(file, 0, size, Padding, GlyphRenderMode.SMOOTH, WorkingSize, WorkingSize);
            if (font == null) throw new FlintAssetException($"{file} is not a readable font.");
            try
            {
                font.TryAddCharacters(new string(wanted.ToArray()), out var missing);
                if (!string.IsNullOrEmpty(missing))
                {
                    var names = new StringBuilder();
                    foreach (var character in missing) names.Append($" '{character}' (U+{(int)character:X4})");
                    throw new FlintAssetException($"{Path.GetFileName(file)} has no room or no glyph for:{names}.");
                }

                var source = font.atlasTexture;
                var alpha = source.GetPixels32();
                var glyphs = new UnityEngine.TextCore.Glyph[wanted.Count];
                var sizes = new List<int2>();
                for (var i = 0; i < wanted.Count; i++)
                {
                    glyphs[i] = font.characterLookupTable[wanted[i]].glyph;
                    var rect = glyphs[i].glyphRect;
                    if (rect.width > 0 && rect.height > 0) sizes.Add(new int2(rect.width, rect.height));
                }

                if (!AtlasPacker.TryPack(sizes.ToArray(), Padding / 2, maxSize, out sheetSize, out var positions))
                    throw new FlintAssetException($"The characters of {Path.GetFileName(file)} at size {size} do not fit into {maxSize} x {maxSize} pixels.");

                sheet = new Color32[sheetSize.x * sheetSize.y];
                for (var i = 0; i < sheet.Length; i++) sheet[i] = new Color32(255, 255, 255, 0);
                var described = new FontGlyph[wanted.Count];
                var packed = 0;
                var descent = font.faceInfo.descentLine;
                for (var i = 0; i < wanted.Count; i++)
                {
                    var rect = glyphs[i].glyphRect;
                    var metrics = glyphs[i].metrics;
                    if (rect.width <= 0 || rect.height <= 0)
                    {
                        described[i] = new FontGlyph(wanted[i], 0, 0, 0, 0, 0, 0, metrics.horizontalAdvance);
                        continue;
                    }

                    var at = positions[packed++];
                    for (var y = 0; y < rect.height; y++)
                        for (var x = 0; x < rect.width; x++)
                            sheet[(at.y + y) * sheetSize.x + at.x + x].a = alpha[(rect.y + y) * source.width + rect.x + x].a;
                    described[i] = new FontGlyph(wanted[i], at.x, at.y, rect.width, rect.height,
                        metrics.horizontalBearingX, metrics.horizontalBearingY - rect.height - descent, metrics.horizontalAdvance);
                }

                return new GlyphFontAsset(sheetName, sheetSize.x, sheetSize.y, font.faceInfo.lineHeight, described);
            }
            finally
            {
                foreach (var texture in font.atlasTextures)
                    if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
                if (font.material != null) UnityEngine.Object.DestroyImmediate(font.material);
                UnityEngine.Object.DestroyImmediate(font);
            }
        }
    }
}

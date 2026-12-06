using System.IO;
using System.Linq;
using UnityEngine;

namespace Flint.Studio
{
    /// <summary>The placeholder pictures of the scene templates: small shapes drawn in code, one unit wide.</summary>
    public static class StarterArt
    {
        private const int Side = 16;

        /// <summary>
        /// Adds the starter sprites the source folder lacks to its <c>starter</c> atlas and returns whether anything was
        /// added. A sprite of that name anywhere in the project is left as it is.
        /// </summary>
        public static bool Ensure(string sourceFolder)
        {
            var present = AssetCatalog.Scan(sourceFolder).Where(a => a.Kind == AssetKind.Sprite).Select(a => a.Name).ToHashSet();
            var folder = Path.Combine(sourceFolder, "starter.atlas");
            var added = false;
            foreach (var name in SceneTemplates.StarterSprites)
            {
                if (present.Contains(name)) continue;
                Directory.CreateDirectory(folder);
                var options = Path.Combine(folder, "atlas.json");
                if (!File.Exists(options)) File.WriteAllText(options, "{ \"pixelsPerUnit\": 16, \"padding\": 2 }\n");
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), Draw(name));
                added = true;
            }

            return added;
        }

        private static byte[] Draw(string name)
        {
            // Cards are taller than they are wide.
            var height = name.EndsWith("card") ? 22 : Side;
            var pixels = new Color32[Side * height];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < Side; x++)
                pixels[y * Side + x] = Pixel(name.Substring(name.IndexOf('-') + 1), x, y, height);

            var texture = new Texture2D(Side, height, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(pixels);
                return texture.EncodeToPNG();
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        private static Color32 Pixel(string shape, int x, int y, int height)
        {
            var edge = x == 0 || y == 0 || x == Side - 1 || y == height - 1;
            var fromCenter = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(Side / 2f, height / 2f));
            switch (shape)
            {
                case "player":
                    var eye = y >= 9 && y <= 11 && (x == 5 || x == 10);
                    return edge ? new Color32(20, 60, 110, 255) : eye ? new Color32(255, 255, 255, 255) : new Color32(70, 160, 235, 255);
                case "wall":
                    var mortar = y % 5 == 0 || (x + (y / 5 % 2) * 4) % 8 == 0;
                    return edge || mortar ? new Color32(60, 52, 62, 255) : new Color32(128, 112, 118, 255);
                case "coin":
                    if (fromCenter > 6.5f) return default;
                    return fromCenter > 4.5f ? new Color32(176, 122, 16, 255) : new Color32(250, 204, 60, 255);
                case "card":
                    if (edge) return new Color32(40, 40, 60, 255);
                    return Mathf.Abs(x - 7.5f) + Mathf.Abs(y - height / 2f) < 5 ? new Color32(214, 70, 70, 255) : new Color32(240, 236, 226, 255);
                default:
                    if (fromCenter > 7.5f) return default;
                    var pupil = y >= 8 && y <= 9 && (x == 5 || x == 10);
                    return pupil ? new Color32(30, 10, 10, 255) : new Color32(205, 74, 90, 255);
            }
        }
    }
}

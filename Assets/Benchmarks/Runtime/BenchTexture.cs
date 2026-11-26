using UnityEngine;

namespace Flint.Benchmarks
{
    /// <summary>The shared 32x32 soft disc that all paths sample, so texture cost is identical.</summary>
    public static class BenchTexture
    {
        /// <summary>Creates the texture; the caller destroys it.</summary>
        public static Texture2D Create()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Flint bench disc", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var dx = (x + 0.5f) / size * 2 - 1;
                var dy = (y + 0.5f) / size * 2 - 1;
                var alpha = Mathf.Clamp01((1 - Mathf.Sqrt(dx * dx + dy * dy)) * 8);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}

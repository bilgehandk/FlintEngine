using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>Where one sprite lies on its atlas page, in pixels from the lower left corner.</summary>
    public readonly struct AtlasRegion
    {
        /// <summary>Sprite name.</summary>
        public readonly string Name;
        /// <summary>Lower left pixel.</summary>
        public readonly int2 Min;
        /// <summary>Width and height in pixels.</summary>
        public readonly int2 Size;

        internal AtlasRegion(string name, int2 min, int2 size)
        {
            Name = name;
            Min = min;
            Size = size;
        }
    }

    /// <summary>What a compiled atlas page holds, how full it is and what it costs.</summary>
    public sealed class AtlasReport
    {
        // Below this share of used pixels a page is worth mentioning.
        private const float Sparse = 0.5f;
        // The largest texture that every phone in use can be expected to load.
        private const int SafeSide = 2048;

        private AtlasReport(int2 size, AtlasRegion[] regions, float occupancy)
        {
            Size = size;
            Regions = Array.AsReadOnly(regions);
            Occupancy = occupancy;
        }

        /// <summary>Page width and height in pixels.</summary>
        public int2 Size { get; }
        /// <summary>The sprites in file order.</summary>
        public IReadOnlyList<AtlasRegion> Regions { get; }
        /// <summary>Share of the page covered by sprites, from 0 to 1; padding does not count.</summary>
        public float Occupancy { get; }

        /// <summary>Reads a compiled atlas.</summary>
        public static AtlasReport From(SpriteAtlas atlas)
        {
            if (atlas == null) throw new ArgumentNullException(nameof(atlas));
            var size = new int2(atlas.Width, atlas.Height);
            var regions = new AtlasRegion[atlas.Sprites.Count];
            long used = 0;
            for (var i = 0; i < regions.Length; i++)
            {
                var uv = atlas.Sprites[i].Info.Uv;
                var min = (int2)math.round(uv.xy * size);
                var extent = (int2)math.round(uv.zw * size) - min;
                regions[i] = new AtlasRegion(atlas.Sprites[i].Name, min, extent);
                used += (long)extent.x * extent.y;
            }

            return new AtlasReport(size, regions, (float)((double)used / ((long)size.x * size.y)));
        }

        /// <summary>The sprite covering a pixel position, or null.</summary>
        public string SpriteAt(float2 pixel)
        {
            foreach (var region in Regions)
                if (math.all(pixel >= region.Min & pixel < region.Min + region.Size)) return region.Name;
            return null;
        }

        /// <summary>Texture memory of a page without mip maps in a <c>mobileCompression</c> format.</summary>
        public static long Bytes(int2 size, string compression)
        {
            var block = AtlasSettings.BlockSide(compression);
            if (block == 1) return 4L * size.x * size.y;
            // Every ASTC block is sixteen bytes, whatever it covers.
            return 16L * ((size.x + block - 1) / block) * ((size.y + block - 1) / block);
        }

        /// <summary>What is worth changing about this page when it is built with this compression.</summary>
        public IReadOnlyList<string> Advice(string compression)
        {
            var advice = new List<string>();
            if (Occupancy < Sparse)
                advice.Add($"{1 - Occupancy:P0} of the page is empty: add sprites to it or merge it with another atlas.");
            if (math.cmax(Size) > SafeSide)
                advice.Add($"A side is longer than {SafeSide} pixels, which older phones cannot load: lower the max size or split the atlas.");
            if (AtlasSettings.BlockSide(compression) > 1)
                advice.Add("ASTC changes colors inside blocks: keep 'none' for pixel art, check painted art on a phone.");
            return advice;
        }
    }
}

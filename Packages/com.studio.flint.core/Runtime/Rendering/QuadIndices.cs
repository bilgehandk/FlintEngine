using System;
using Unity.Collections;

namespace Flint.Core
{
    /// <summary>The shared 16-bit index pattern of quad meshes.</summary>
    public static class QuadIndices
    {
        /// <summary>Largest number of quads addressable with 16-bit indices.</summary>
        public const int MaxQuadsPerChunk = 16383;

        /// <summary>Fills the array with the pattern 0,1,2,2,3,0 per quad. Its length must be a multiple of six.</summary>
        public static void Fill(NativeArray<ushort> indices)
        {
            if (indices.Length % 6 != 0 || indices.Length > MaxQuadsPerChunk * 6)
                throw new ArgumentException($"Length must be a multiple of 6 and at most {MaxQuadsPerChunk * 6}, got {indices.Length}.", nameof(indices));

            for (var quad = 0; quad < indices.Length / 6; quad++)
            {
                var i = quad * 6;
                var v = quad * 4;
                indices[i] = (ushort)v;
                indices[i + 1] = (ushort)(v + 1);
                indices[i + 2] = (ushort)(v + 2);
                indices[i + 3] = (ushort)(v + 2);
                indices[i + 4] = (ushort)(v + 3);
                indices[i + 5] = (ushort)v;
            }
        }
    }
}

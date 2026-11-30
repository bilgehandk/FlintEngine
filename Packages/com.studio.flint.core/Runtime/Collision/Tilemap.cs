using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// A grid of solid and empty tiles. Tile (0,0) has its lower left corner at the origin; everything outside the
    /// grid is empty, so surround a level with solid tiles to keep bodies inside.
    /// </summary>
    public sealed unsafe class Tilemap : IDisposable
    {
        private byte* tiles;
        private readonly float2 origin;
        private readonly float tileSize;

        /// <summary>Creates an empty map of <paramref name="width"/> by <paramref name="height"/> tiles.</summary>
        public Tilemap(int width, int height, float2 origin, float tileSize)
        {
            if (width < 1) throw new ArgumentOutOfRangeException(nameof(width));
            if (height < 1 || (long)width * height > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(height));
            if (!math.all(math.isfinite(origin))) throw new ArgumentOutOfRangeException(nameof(origin));
            if (!(tileSize > 0) || float.IsInfinity(tileSize)) throw new ArgumentOutOfRangeException(nameof(tileSize));

            Size = new int2(width, height);
            this.origin = origin;
            this.tileSize = tileSize;
            tiles = (byte*)UnsafeUtility.Malloc(width * height, 4, Allocator.Persistent);
            UnsafeUtility.MemClear(tiles, width * height);
        }

        /// <summary>Width and height in tiles.</summary>
        public int2 Size { get; }

        /// <summary>Whether a tile is solid. Cells outside the map are empty.</summary>
        public bool IsSolid(int2 cell) => View().IsSolid(cell);

        /// <summary>Makes a tile of the map solid or empty.</summary>
        public void SetSolid(int2 cell, bool solid)
        {
            ThrowIfDisposed();
            if (math.any(cell < 0 | cell >= Size)) throw new ArgumentOutOfRangeException(nameof(cell));
            tiles[cell.y * Size.x + cell.x] = solid ? (byte)1 : (byte)0;
        }

        /// <summary>The cell that contains a world point; it may lie outside the map.</summary>
        public int2 CellAt(float2 point) => (int2)math.floor((point - origin) / tileSize);

        /// <summary>Unmanaged view for systems and jobs. Valid until the map is disposed.</summary>
        public TilemapView View()
        {
            ThrowIfDisposed();
            return new TilemapView(tiles, Size, origin, tileSize);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (tiles == null) return;
            UnsafeUtility.Free(tiles, Allocator.Persistent);
            tiles = null;
        }

        private void ThrowIfDisposed()
        {
            if (tiles == null) throw new ObjectDisposedException(nameof(Tilemap));
        }
    }
}

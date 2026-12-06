using System;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Sides of a body on which a move was blocked.</summary>
    [Flags]
    public enum TileHits
    {
        /// <summary>Nothing blocked the move.</summary>
        None = 0,
        /// <summary>A tile to the left.</summary>
        Left = 1,
        /// <summary>A tile to the right.</summary>
        Right = 2,
        /// <summary>A tile below.</summary>
        Down = 4,
        /// <summary>A tile above.</summary>
        Up = 8,
    }

    /// <summary>Unmanaged, read only window onto a <see cref="Tilemap"/> for systems and Burst jobs.</summary>
    public readonly unsafe struct TilemapView
    {
        // Edges within this fraction of a tile count as touching; it grows with the coordinate to cover rounding.
        private const float Tolerance = 1e-4f;
        private const float RelativeTolerance = 5e-7f;

        [NativeDisableUnsafePtrRestriction] private readonly byte* tiles;
        private readonly int2 size;
        private readonly float2 origin;
        private readonly float tileSize;

        internal TilemapView(byte* tiles, int2 size, float2 origin, float tileSize)
        {
            this.tiles = tiles;
            this.size = size;
            this.origin = origin;
            this.tileSize = tileSize;
        }

        /// <summary>Width and height in tiles.</summary>
        public int2 Size => size;

        /// <summary>Whether a tile is solid. Cells outside the map are empty.</summary>
        public bool IsSolid(int2 cell) => math.all(cell >= 0 & cell < size) && tiles[cell.y * size.x + cell.x] != 0;

        /// <summary>
        /// Moves a box by <paramref name="delta"/>, first along X and then along Y, stopping each axis at the first
        /// solid tile in the way, however long the move is. Tiles the box already overlaps do not block it. A box without
        /// a positive size ignores the tiles, and a component that is not finite is not applied.
        /// </summary>
        public TileHits Move(ref float2 center, float2 halfSize, float2 delta)
        {
            var hits = MoveAxis(ref center, halfSize, delta.x, 0) ? (delta.x > 0 ? TileHits.Right : TileHits.Left) : TileHits.None;
            if (MoveAxis(ref center, halfSize, delta.y, 1)) hits |= delta.y > 0 ? TileHits.Up : TileHits.Down;
            return hits;
        }

        // Returns whether a tile stopped the move.
        private bool MoveAxis(ref float2 center, float2 half, float delta, int axis)
        {
            if (delta == 0 || !math.isfinite(delta)) return false;
            var other = 1 - axis;
            var target = center[axis] + delta;
            if (math.all(half > 0) && math.all(math.isfinite(center) & math.isfinite(half)))
            {
                // The rows (or columns) the box spans across the direction of the move.
                var low = (center[other] - half[other] - origin[other]) / tileSize;
                var high = (center[other] + half[other] - origin[other]) / tileSize;
                var first = math.max(Floor(low + Slack(low), size[other]), 0);
                var last = math.min(Ceil(high - Slack(high), size[other]) - 1, size[other] - 1);
                var forward = delta > 0 ? 1 : -1;
                // Cell coordinates of the leading edge before and after the move.
                var edge = (center[axis] + forward * half[axis] - origin[axis]) / tileSize;
                var reach = edge + delta / tileSize;
                int from, to;
                if (forward > 0)
                {
                    from = math.max(Ceil(edge - Slack(edge), size[axis]), 0);
                    to = math.min(Ceil(reach - Slack(reach), size[axis]) - 1, size[axis] - 1);
                }
                else
                {
                    from = math.min(Floor(edge + Slack(edge), size[axis]) - 1, size[axis] - 1);
                    to = math.max(Floor(reach + Slack(reach), size[axis]), 0);
                }

                for (var line = from; first <= last && (to - line) * forward >= 0; line += forward)
                for (var across = first; across <= last; across++)
                {
                    var cell = axis == 0 ? new int2(line, across) : new int2(across, line);
                    if (!IsSolid(cell)) continue;
                    var face = origin[axis] + (forward > 0 ? line : line + 1) * tileSize;
                    center[axis] = face - forward * half[axis];
                    return true;
                }
            }

            center[axis] = target;
            return false;
        }

        private static float Slack(float coordinate) => math.max(Tolerance, math.abs(coordinate) * RelativeTolerance);

        // Clamped just outside the map first, so that huge coordinates convert safely.
        private static int Floor(float coordinate, int length) => (int)math.floor(math.clamp(coordinate, -2f, length + 2f));
        private static int Ceil(float coordinate, int length) => (int)math.ceil(math.clamp(coordinate, -2f, length + 2f));
    }
}

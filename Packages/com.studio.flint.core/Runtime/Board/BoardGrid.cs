using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>A board of equal cells laid on the world: which cell a point is in, and where a cell is.</summary>
    public readonly struct BoardGrid
    {
        private readonly float2 min;
        private readonly float2 cell;

        /// <summary>A board whose lower left corner is <paramref name="min"/>, of cells of <paramref name="cellSize"/>.</summary>
        public BoardGrid(float2 min, float2 cellSize, int2 size)
        {
            if (!math.all(cellSize > 0)) throw new ArgumentOutOfRangeException(nameof(cellSize));
            if (!math.all(size > 0)) throw new ArgumentOutOfRangeException(nameof(size));
            this.min = min;
            cell = cellSize;
            Size = size;
        }

        /// <summary>Columns and rows.</summary>
        public int2 Size { get; }
        /// <summary>Number of cells.</summary>
        public int Count => Size.x * Size.y;

        /// <summary>The cell a point is in; false beside the board.</summary>
        public bool TryCell(float2 point, out int2 at)
        {
            var steps = math.floor((point - min) / cell);
            var inside = math.all(steps >= 0 & steps < Size);
            at = inside ? (int2)steps : default;
            return inside;
        }

        /// <summary>The area of a cell.</summary>
        public Rect2D CellRect(int2 at)
        {
            Require(at);
            var low = min + at * cell;
            return new Rect2D(low, low + cell);
        }

        /// <summary>The middle of a cell.</summary>
        public float2 Center(int2 at)
        {
            Require(at);
            return min + (at + new float2(0.5f)) * cell;
        }

        /// <summary>The number of a cell, counting along the rows from the lower left.</summary>
        public int Index(int2 at)
        {
            Require(at);
            return at.y * Size.x + at.x;
        }

        /// <summary>The cell with a number.</summary>
        public int2 Cell(int index)
        {
            if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            return new int2(index % Size.x, index / Size.x);
        }

        private void Require(int2 at)
        {
            if (!math.all(at >= 0 & at < Size)) throw new ArgumentOutOfRangeException(nameof(at));
        }
    }
}

using Unity.Mathematics;

namespace Game.Jewels
{
    /// <summary>
    /// Another picture of the board, drawn by someone else than <see cref="JewelsApp"/>: the game then draws only its
    /// numbers, menus and effects, and asks where the board appears among them.
    /// </summary>
    public interface IJewelsView
    {
        /// <summary>The point of the board behind a point of the game's flat picture.</summary>
        float2 BoardAt(float2 shown);

        /// <summary>Where a point of the board appears in the flat picture.</summary>
        float2 ShownAt(float2 board);
    }

    /// <summary>The tile of a cell, as the game currently moves and sizes it.</summary>
    public readonly struct JewelsTile
    {
        /// <summary>The kind of gem from 1, or <see cref="Flint.Core.MatchBoard.Empty"/>.</summary>
        public readonly int Kind;
        /// <summary>Where it is on the board.</summary>
        public readonly float2 Position;
        /// <summary>Where it was before the last step.</summary>
        public readonly float2 Previous;
        /// <summary>1 for a tile at rest; popping tiles shrink, hinted and chosen ones grow.</summary>
        public readonly float Scale;

        internal JewelsTile(int kind, float2 position, float2 previous, float scale)
        {
            Kind = kind;
            Position = position;
            Previous = previous;
            Scale = scale;
        }
    }
}

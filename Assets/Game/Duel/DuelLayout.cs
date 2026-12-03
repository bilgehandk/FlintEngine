using Flint.Core;
using Unity.Mathematics;

namespace Game.Duel
{
    /// <summary>Where things lie on the table, in world units around the middle of the screen.</summary>
    public static class DuelLayout
    {
        /// <summary>The size of a card.</summary>
        public static readonly float2 Card = new float2(1.6f, 2.25f);
        /// <summary>The columns: row 0 belongs to the player at the bottom, row 1 to the one at the top.</summary>
        public static readonly BoardGrid Board = new BoardGrid(new float2(-3.45f, -2.4f), new float2(2.3f, 2.8f), new int2(3, 2));
        /// <summary>The height of the player's hand.</summary>
        public const float HandY = -4.4f;
        /// <summary>The height of the opponent's hand.</summary>
        public const float TheirHandY = 5.4f;

        /// <summary>Where a card of the player's hand lies.</summary>
        public static float2 Hand(int index, int count) => HandLayout.Slot(index, count, new float2(0, HandY), 1.75f, 7);

        /// <summary>Where a card of the opponent's hand lies.</summary>
        public static float2 TheirHand(int index, int count) => HandLayout.Slot(index, count, new float2(0, TheirHandY), 1.2f, 5);

        /// <summary>The area of a card around its middle.</summary>
        public static Rect2D Around(float2 middle) => new Rect2D(middle - Card * 0.5f, middle + Card * 0.5f);
    }
}

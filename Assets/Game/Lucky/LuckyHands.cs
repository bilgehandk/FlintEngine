using System;

namespace Game.Lucky
{
    /// <summary>The four suits, in the order of card numbers.</summary>
    public enum LuckySuit
    {
        Spade,
        Heart,
        Diamond,
        Club,
    }

    /// <summary>What the numbers 0 to 51 mean: thirteen ranks, ace to king, in four suits.</summary>
    public static class LuckyCards
    {
        /// <summary>Cards in a deck.</summary>
        public const int Count = 52;
        private static readonly string[] Names = BuildNames();

        /// <summary>1 for an ace up to 13 for a king.</summary>
        public static int Rank(int card) => card % 13 + 1;

        /// <summary>The suit of a card.</summary>
        public static LuckySuit SuitOf(int card) => (LuckySuit)(card / 13);

        /// <summary>Whether a card is a jack, a queen or a king.</summary>
        public static bool IsFace(int card) => Rank(card) >= 11;

        /// <summary>The chips a card adds when it scores: an ace 11, a face 10, any other its rank.</summary>
        public static int Chips(int card)
        {
            var rank = Rank(card);
            return rank == 1 ? 11 : Math.Min(rank, 10);
        }

        /// <summary>The name of the picture of a card in the atlas, such as lucky-card-10d.</summary>
        public static string Sprite(int card) => Names[card];

        private static string[] BuildNames()
        {
            var ranks = new[] { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };
            var suits = new[] { "s", "h", "d", "c" };
            var names = new string[Count];
            for (var card = 0; card < Count; card++) names[card] = "lucky-card-" + ranks[card % 13] + suits[card / 13];
            return names;
        }
    }

    /// <summary>The poker hands, from the weakest.</summary>
    public enum HandKind
    {
        HighCard,
        Pair,
        TwoPair,
        ThreeKind,
        Straight,
        Flush,
        FullHouse,
        FourKind,
        StraightFlush,
    }

    /// <summary>What a played hand is and which of its cards score.</summary>
    public readonly struct HandResult
    {
        /// <summary>Creates a result.</summary>
        public HandResult(HandKind kind, int scoring)
        {
            Kind = kind;
            Scoring = scoring;
        }

        /// <summary>The kind of hand.</summary>
        public HandKind Kind { get; }

        /// <summary>Bit i is set when the i-th played card scores.</summary>
        public int Scoring { get; }
    }

    /// <summary>Recognizes the hand of one to five cards.</summary>
    public static class LuckyHands
    {
        /// <summary>The chips a kind of hand starts with.</summary>
        public static int BaseChips(HandKind kind) => BaseChipsTable[(int)kind];

        /// <summary>The mult a kind of hand starts with.</summary>
        public static int BaseMult(HandKind kind) => BaseMultTable[(int)kind];

        private static readonly int[] BaseChipsTable = { 5, 10, 20, 30, 30, 35, 40, 60, 100 };
        private static readonly int[] BaseMultTable = { 1, 2, 2, 3, 4, 4, 4, 7, 8 };

        /// <summary>
        /// The kind of <paramref name="cards"/> (one to five): a straight or a flush needs all five, and only the
        /// cards that make the kind score, the highest alone for a high card.
        /// </summary>
        public static HandResult Evaluate(int[] cards)
        {
            if (cards == null || cards.Length == 0 || cards.Length > 5) throw new ArgumentException("A hand is one to five cards.", nameof(cards));
            Span<int> counts = stackalloc int[14];
            for (var i = 0; i < cards.Length; i++) counts[LuckyCards.Rank(cards[i])]++;
            var all = (1 << cards.Length) - 1;
            var five = cards.Length == 5;
            var flush = five && SameSuit(cards);
            var straight = five && IsStraight(counts);
            var most = 0;
            var pairs = 0;
            var triples = false;
            for (var rank = 1; rank <= 13; rank++)
            {
                most = Math.Max(most, counts[rank]);
                if (counts[rank] == 2) pairs++;
                if (counts[rank] == 3) triples = true;
            }

            if (straight && flush) return new HandResult(HandKind.StraightFlush, all);
            if (most == 4) return new HandResult(HandKind.FourKind, Mask(cards, counts, 4));
            if (triples && pairs == 1) return new HandResult(HandKind.FullHouse, all);
            if (flush) return new HandResult(HandKind.Flush, all);
            if (straight) return new HandResult(HandKind.Straight, all);
            if (most == 3) return new HandResult(HandKind.ThreeKind, Mask(cards, counts, 3));
            if (pairs == 2) return new HandResult(HandKind.TwoPair, Mask(cards, counts, 2));
            if (pairs == 1) return new HandResult(HandKind.Pair, Mask(cards, counts, 2));
            return new HandResult(HandKind.HighCard, HighestMask(cards));
        }

        private static bool SameSuit(int[] cards)
        {
            for (var i = 1; i < cards.Length; i++)
                if (LuckyCards.SuitOf(cards[i]) != LuckyCards.SuitOf(cards[0])) return false;
            return true;
        }

        // Five different ranks in a row, an ace at either end.
        private static bool IsStraight(Span<int> counts)
        {
            for (var rank = 1; rank <= 13; rank++)
                if (counts[rank] > 1) return false;
            for (var low = 1; low <= 9; low++)
            {
                var run = true;
                for (var i = 0; i < 5; i++) run &= counts[low + i] == 1;
                if (run) return true;
            }

            return counts[10] == 1 && counts[11] == 1 && counts[12] == 1 && counts[13] == 1 && counts[1] == 1;
        }

        // The cards whose rank has exactly `size` or more cards, counted in `counts`.
        private static int Mask(int[] cards, Span<int> counts, int size)
        {
            var mask = 0;
            for (var i = 0; i < cards.Length; i++)
                if (counts[LuckyCards.Rank(cards[i])] >= size) mask |= 1 << i;
            return mask;
        }

        // An ace is the highest card.
        private static int HighestMask(int[] cards)
        {
            var best = 0;
            var bestValue = -1;
            for (var i = 0; i < cards.Length; i++)
            {
                var rank = LuckyCards.Rank(cards[i]);
                var value = rank == 1 ? 14 : rank;
                if (value <= bestValue) continue;
                bestValue = value;
                best = i;
            }

            return 1 << best;
        }
    }
}

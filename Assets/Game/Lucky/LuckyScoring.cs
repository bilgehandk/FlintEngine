using System;

namespace Game.Lucky
{
    /// <summary>The jokers a run can hold. Each acts on the hand in the order it is held.</summary>
    public enum JokerKind
    {
        /// <summary>+4 mult.</summary>
        PlainJoker,
        /// <summary>+30 chips.</summary>
        ChipStack,
        /// <summary>+8 mult when the hand holds a pair, three or four of a kind.</summary>
        PairLover,
        /// <summary>+3 mult for each scoring heart.</summary>
        HeartBeat,
        /// <summary>+20 chips for each scoring face card.</summary>
        FaceCard,
        /// <summary>Doubles the mult of a straight or a flush.</summary>
        DoubleDown,
        /// <summary>Doubles the mult of the last hand of a round.</summary>
        FinalHand,
        /// <summary>+1 mult for each $5 held.</summary>
        Thrifty,
        /// <summary>+31 chips for each scoring ace, 3, 5, 7 or 9.</summary>
        OddLot,
        /// <summary>+4 mult for each scoring 2, 4, 6, 8 or 10.</summary>
        EvenSteven,
    }

    /// <summary>What a score depends on besides the cards.</summary>
    public struct ScoreContext
    {
        /// <summary>Hands left after this one.</summary>
        public int HandsLeft;

        /// <summary>Money held.</summary>
        public int Money;

        /// <summary>The suit a boss blind leaves with no chips, if any.</summary>
        public LuckySuit? Debuffed;
    }

    /// <summary>The chips and the mult of a played hand.</summary>
    public readonly struct ScoreBreakdown
    {
        /// <summary>Creates a breakdown.</summary>
        public ScoreBreakdown(HandKind kind, int chips, float mult)
        {
            Kind = kind;
            Chips = chips;
            Mult = mult;
        }

        /// <summary>The kind of hand.</summary>
        public HandKind Kind { get; }

        /// <summary>The chips, from the kind, the scoring cards and the jokers.</summary>
        public int Chips { get; }

        /// <summary>The mult, from the kind and the jokers.</summary>
        public float Mult { get; }

        /// <summary>Chips times mult, rounded down.</summary>
        public long Total => (long)Math.Floor(Chips * (double)Mult);
    }

    /// <summary>Turns a played hand into a score.</summary>
    public static class LuckyScoring
    {
        /// <summary>Scores <paramref name="cards"/> (the hand <paramref name="result"/> was made of) with the jokers held.</summary>
        public static ScoreBreakdown Score(HandResult result, int[] cards, JokerKind[] jokers, ScoreContext context)
        {
            if (cards == null) throw new ArgumentNullException(nameof(cards));
            if (jokers == null) throw new ArgumentNullException(nameof(jokers));
            var chips = LuckyHands.BaseChips(result.Kind);
            float mult = LuckyHands.BaseMult(result.Kind);
            for (var i = 0; i < cards.Length; i++)
            {
                if ((result.Scoring >> i & 1) == 0) continue;
                if (context.Debuffed == LuckyCards.SuitOf(cards[i])) continue;
                chips += LuckyCards.Chips(cards[i]);
            }

            foreach (var joker in jokers) Apply(joker, result, cards, context, ref chips, ref mult);
            return new ScoreBreakdown(result.Kind, chips, mult);
        }

        private static void Apply(JokerKind joker, HandResult result, int[] cards, ScoreContext context, ref int chips, ref float mult)
        {
            switch (joker)
            {
                case JokerKind.PlainJoker: mult += 4; break;
                case JokerKind.ChipStack: chips += 30; break;
                case JokerKind.PairLover:
                    if (result.Kind == HandKind.Pair || result.Kind == HandKind.TwoPair || result.Kind == HandKind.ThreeKind
                        || result.Kind == HandKind.FullHouse || result.Kind == HandKind.FourKind) mult += 8;
                    break;
                case JokerKind.HeartBeat: mult += 3 * Count(result, cards, card => LuckyCards.SuitOf(card) == LuckySuit.Heart); break;
                case JokerKind.FaceCard: chips += 20 * Count(result, cards, LuckyCards.IsFace); break;
                case JokerKind.DoubleDown:
                    if (result.Kind == HandKind.Straight || result.Kind == HandKind.Flush || result.Kind == HandKind.StraightFlush) mult *= 2;
                    break;
                case JokerKind.FinalHand:
                    if (context.HandsLeft == 0) mult *= 2;
                    break;
                case JokerKind.Thrifty: mult += context.Money / 5; break;
                case JokerKind.OddLot: chips += 31 * Count(result, cards, card => LuckyCards.Rank(card) <= 9 && LuckyCards.Rank(card) % 2 == 1); break;
                case JokerKind.EvenSteven: mult += 4 * Count(result, cards, card => LuckyCards.Rank(card) <= 10 && LuckyCards.Rank(card) % 2 == 0); break;
                default: throw new ArgumentOutOfRangeException(nameof(joker));
            }
        }

        // Scoring cards that satisfy a test.
        private static int Count(HandResult result, int[] cards, Func<int, bool> test)
        {
            var count = 0;
            for (var i = 0; i < cards.Length; i++)
                if ((result.Scoring >> i & 1) != 0 && test(cards[i])) count++;
            return count;
        }
    }
}

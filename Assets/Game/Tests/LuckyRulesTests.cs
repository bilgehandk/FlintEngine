using System.Linq;
using Game.Lucky;
using NUnit.Framework;

namespace Game.Tests
{
    public sealed class LuckyRulesTests
    {
        // Cards are numbered as in a deck sorted by suit: spades, hearts, diamonds, clubs, ace to king.
        private static int C(int rank, LuckySuit suit) => (int)suit * 13 + rank - 1;
        private const LuckySuit S = LuckySuit.Spade, H = LuckySuit.Heart, D = LuckySuit.Diamond, K = LuckySuit.Club;

        private static int[] Hand(params (int rank, LuckySuit suit)[] cards) => cards.Select(c => C(c.rank, c.suit)).ToArray();

        [Test]
        public void Cards_KnowTheirRankSuitNameAndChips()
        {
            Assert.AreEqual(1, LuckyCards.Rank(C(1, S)));
            Assert.AreEqual(LuckySuit.Heart, LuckyCards.SuitOf(C(5, H)));
            Assert.AreEqual("lucky-card-10d", LuckyCards.Sprite(C(10, D)));
            Assert.AreEqual("lucky-card-Ks", LuckyCards.Sprite(C(13, S)));
            Assert.AreEqual(11, LuckyCards.Chips(C(1, K)), "an ace");
            Assert.AreEqual(10, LuckyCards.Chips(C(12, K)), "a face");
            Assert.AreEqual(7, LuckyCards.Chips(C(7, K)));
        }

        [Test]
        public void EveryKindOfHand_IsRecognized()
        {
            Assert.AreEqual(HandKind.HighCard, LuckyHands.Evaluate(Hand((2, S), (5, H), (9, D), (11, K), (13, S))).Kind);
            Assert.AreEqual(HandKind.Pair, LuckyHands.Evaluate(Hand((2, S), (2, H), (9, D), (11, K), (13, S))).Kind);
            Assert.AreEqual(HandKind.TwoPair, LuckyHands.Evaluate(Hand((2, S), (2, H), (9, D), (9, K), (13, S))).Kind);
            Assert.AreEqual(HandKind.ThreeKind, LuckyHands.Evaluate(Hand((2, S), (2, H), (2, D), (9, K), (13, S))).Kind);
            Assert.AreEqual(HandKind.Straight, LuckyHands.Evaluate(Hand((5, S), (6, H), (7, D), (8, K), (9, S))).Kind);
            Assert.AreEqual(HandKind.Flush, LuckyHands.Evaluate(Hand((2, S), (5, S), (9, S), (11, S), (13, S))).Kind);
            Assert.AreEqual(HandKind.FullHouse, LuckyHands.Evaluate(Hand((2, S), (2, H), (2, D), (9, K), (9, S))).Kind);
            Assert.AreEqual(HandKind.FourKind, LuckyHands.Evaluate(Hand((2, S), (2, H), (2, D), (2, K), (9, S))).Kind);
            Assert.AreEqual(HandKind.StraightFlush, LuckyHands.Evaluate(Hand((5, S), (6, S), (7, S), (8, S), (9, S))).Kind);
        }

        [Test]
        public void AnAce_EndsAStraightAtEitherEnd_ButDoesNotWrapAround()
        {
            Assert.AreEqual(HandKind.Straight, LuckyHands.Evaluate(Hand((1, S), (2, H), (3, D), (4, K), (5, S))).Kind, "ace low");
            Assert.AreEqual(HandKind.Straight, LuckyHands.Evaluate(Hand((10, S), (11, H), (12, D), (13, K), (1, S))).Kind, "ace high");
            Assert.AreEqual(HandKind.HighCard, LuckyHands.Evaluate(Hand((12, S), (13, H), (1, D), (2, K), (3, S))).Kind, "no wrap");
        }

        [Test]
        public void FewerThanFiveCards_NeverMakeAStraightOrAFlush()
        {
            Assert.AreEqual(HandKind.HighCard, LuckyHands.Evaluate(Hand((5, S), (6, S), (7, S), (8, S))).Kind);
            Assert.AreEqual(HandKind.Pair, LuckyHands.Evaluate(Hand((5, S), (5, H))).Kind);
            Assert.AreEqual(HandKind.FourKind, LuckyHands.Evaluate(Hand((5, S), (5, H), (5, D), (5, K))).Kind);
        }

        [Test]
        public void OnlyTheCardsOfTheKind_Score()
        {
            var pair = LuckyHands.Evaluate(Hand((2, S), (2, H), (9, D), (11, K), (13, S)));
            Assert.AreEqual(0b00011, pair.Scoring);
            var high = LuckyHands.Evaluate(Hand((2, S), (5, H), (13, D), (11, K), (9, S)));
            Assert.AreEqual(0b00100, high.Scoring, "the highest card alone");
            var flush = LuckyHands.Evaluate(Hand((2, S), (5, S), (9, S), (11, S), (13, S)));
            Assert.AreEqual(0b11111, flush.Scoring);
        }

        [Test]
        public void ThePlainScore_IsTheKindsChipsAndCardsTimesItsMult()
        {
            var cards = Hand((13, S), (13, H), (9, D), (4, K), (2, S));
            var result = LuckyHands.Evaluate(cards);
            var score = LuckyScoring.Score(result, cards, new JokerKind[0], new ScoreContext());
            Assert.AreEqual(10 + 10 + 10, score.Chips);
            Assert.AreEqual(2, score.Mult);
            Assert.AreEqual(60, score.Total);
        }

        [Test]
        public void ADebuffedSuit_AddsNoChips()
        {
            var cards = Hand((13, S), (13, H), (9, D), (4, K), (2, S));
            var result = LuckyHands.Evaluate(cards);
            var score = LuckyScoring.Score(result, cards, new JokerKind[0], new ScoreContext { Debuffed = LuckySuit.Heart });
            Assert.AreEqual(10 + 10, score.Chips, "the king of hearts adds nothing");
        }

        private static ScoreBreakdown With(JokerKind joker, int[] cards, ScoreContext context = default)
        {
            var result = LuckyHands.Evaluate(cards);
            return LuckyScoring.Score(result, cards, new[] { joker }, context);
        }

        [Test]
        public void EveryJoker_DoesWhatItsNameSays()
        {
            var pair = Hand((13, H), (13, S), (9, D), (4, K), (2, S));
            Assert.AreEqual(2 + 4, With(JokerKind.PlainJoker, pair).Mult, "+4 mult");
            Assert.AreEqual(30 + 30, With(JokerKind.ChipStack, pair).Chips, "+30 chips");
            Assert.AreEqual(2 + 8, With(JokerKind.PairLover, pair).Mult, "+8 mult with a pair in the hand");
            Assert.AreEqual(1, With(JokerKind.PairLover, Hand((2, S), (5, H), (9, D), (11, K), (13, S))).Mult, "nothing without: a high card has 1");
            Assert.AreEqual(2 + 3, With(JokerKind.HeartBeat, pair).Mult, "+3 mult for each scoring heart: one");
            Assert.AreEqual(30 + 40, With(JokerKind.FaceCard, pair).Chips, "+20 chips for each scoring face: two");
            var flush = Hand((2, S), (5, S), (9, S), (11, S), (13, S));
            Assert.AreEqual(4 * 2, With(JokerKind.DoubleDown, flush).Mult, "x2 on a flush");
            Assert.AreEqual(2, With(JokerKind.DoubleDown, pair).Mult, "nothing on a pair");
            Assert.AreEqual(2 * 2, With(JokerKind.FinalHand, pair, new ScoreContext { HandsLeft = 0 }).Mult, "x2 on the last hand");
            Assert.AreEqual(2, With(JokerKind.FinalHand, pair, new ScoreContext { HandsLeft = 2 }).Mult);
            Assert.AreEqual(2 + 3, With(JokerKind.Thrifty, pair, new ScoreContext { Money = 15 }).Mult, "+1 mult for each $5");
            Assert.AreEqual(30, With(JokerKind.OddLot, pair).Chips, "kings are not odd");
            Assert.AreEqual(10 + 7 + 7 + 31 * 2, With(JokerKind.OddLot, Hand((7, H), (7, S), (9, D), (4, K), (2, S))).Chips, "+31 chips for each odd rank");
            Assert.AreEqual(2, With(JokerKind.EvenSteven, pair).Mult, "kings are not even");
            Assert.AreEqual(2 + 4 * 2, With(JokerKind.EvenSteven, Hand((8, H), (8, S), (9, D), (3, K), (5, S))).Mult, "+4 mult for each even rank");
        }

        [Test]
        public void Jokers_ActInTheOrderTheyAreHeld()
        {
            var cards = Hand((13, H), (13, S), (9, D), (4, K), (2, S));
            var result = LuckyHands.Evaluate(cards);
            var addFirst = LuckyScoring.Score(result, cards, new[] { JokerKind.PlainJoker, JokerKind.FinalHand }, new ScoreContext());
            var doubleFirst = LuckyScoring.Score(result, cards, new[] { JokerKind.FinalHand, JokerKind.PlainJoker }, new ScoreContext());
            Assert.AreEqual((2 + 4) * 2, addFirst.Mult);
            Assert.AreEqual(2 * 2 + 4, doubleFirst.Mult);
        }
    }
}

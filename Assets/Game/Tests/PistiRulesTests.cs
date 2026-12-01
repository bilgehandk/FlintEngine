using System.Linq;
using Flint.Core;
using Flint.TestSupport;
using Game.Pisti;
using NUnit.Framework;

namespace Game.Tests
{
    public sealed class PistiRulesTests
    {
        // A table of chosen cards: the pile first (bottom to top), then the hands, then the rest of the deck.
        private static PistiGame Table(int[] pile, int[] you, int[] them, int[] deck = null)
        {
            var game = new PistiGame();
            game.Arrange(pile, you, them, deck ?? new int[0]);
            return game;
        }

        private static int C(int rank, Suit suit) => (int)suit * 13 + rank - 1;
        private const int Ace = 1, Two = 2, Seven = 7, Ten = 10, Jack = 11, Queen = 12, King = 13;

        [Test]
        public void Cards_KnowTheirRankSuitNameAndPoints()
        {
            Assert.AreEqual(1, PistiCards.Rank(0));
            Assert.AreEqual(Suit.Spade, PistiCards.SuitOf(0));
            Assert.AreEqual(13, PistiCards.Rank(12));
            Assert.AreEqual(Suit.Heart, PistiCards.SuitOf(13));
            Assert.AreEqual("card-As", PistiCards.Sprite(C(Ace, Suit.Spade)));
            Assert.AreEqual("card-10d", PistiCards.Sprite(C(Ten, Suit.Diamond)));
            Assert.AreEqual("card-Kc", PistiCards.Sprite(C(King, Suit.Club)));
            Assert.AreEqual("card-Qh", PistiCards.Sprite(C(Queen, Suit.Heart)));
            var points = Enumerable.Range(0, 52).Sum(PistiCards.Points);
            Assert.AreEqual(4 + 4 + 2 + 3, points, "aces, jacks, the two of clubs and the ten of diamonds");
            Assert.AreEqual(2, PistiCards.Points(C(Two, Suit.Club)));
            Assert.AreEqual(3, PistiCards.Points(C(Ten, Suit.Diamond)));
            Assert.AreEqual(0, PistiCards.Points(C(Ten, Suit.Club)));
        }

        [Test]
        public void Start_ShufflesAllFiftyTwo_AndDeals()
        {
            var game = new PistiGame();
            game.Start(42);
            Assert.AreEqual(4, game.PileCount);
            Assert.AreEqual(4, game.HandCount(0));
            Assert.AreEqual(4, game.HandCount(1));
            Assert.AreEqual(40, game.DeckCount);
            var all = Enumerable.Range(0, game.PileCount).Select(game.PileAt)
                .Concat(Enumerable.Range(0, 4).Select(i => game.Hand(0, i)))
                .Concat(Enumerable.Range(0, 4).Select(i => game.Hand(1, i)))
                .Concat(Enumerable.Range(0, game.DeckCount).Select(game.DeckAt)).ToList();
            CollectionAssert.AreEquivalent(Enumerable.Range(0, 52), all);
            var other = new PistiGame();
            other.Start(43);
            CollectionAssert.AreNotEqual(Enumerable.Range(0, 40).Select(game.DeckAt), Enumerable.Range(0, 40).Select(other.DeckAt));
            var same = new PistiGame();
            same.Start(42);
            Assert.AreEqual(game.Hand(0, 2), same.Hand(0, 2), "a seed gives the same game");
        }

        [Test]
        public void ARankThatMatches_CapturesThePile()
        {
            var game = Table(new[] { C(Two, Suit.Heart), C(Seven, Suit.Club), C(King, Suit.Spade) },
                new[] { C(King, Suit.Heart), C(Ace, Suit.Club) }, new[] { C(Two, Suit.Spade) });
            var result = game.Play(0, 0);
            Assert.IsTrue(result.Captured);
            Assert.IsFalse(result.Pisti);
            Assert.AreEqual(4, result.Cards);
            Assert.AreEqual(0, game.PileCount);
            Assert.AreEqual(4, game.CapturedCount(0));
            Assert.AreEqual(1, game.HandCount(0));
            Assert.AreEqual(C(Ace, Suit.Club), game.Hand(0, 0), "the hand closes up");
        }

        [Test]
        public void ADifferentRank_JoinsThePile()
        {
            var game = Table(new[] { C(Two, Suit.Heart) }, new[] { C(Seven, Suit.Club) }, new[] { C(Ace, Suit.Spade) });
            var result = game.Play(0, 0);
            Assert.IsFalse(result.Captured);
            Assert.AreEqual(2, game.PileCount);
            Assert.AreEqual(C(Seven, Suit.Club), game.PileAt(1));
            Assert.AreEqual(C(Seven, Suit.Club), game.Top);
        }

        [Test]
        public void ACardOnAnEmptyPile_JustStartsIt_AlsoAJack()
        {
            var game = Table(new int[0], new[] { C(Jack, Suit.Club) }, new[] { C(Ace, Suit.Spade) });
            Assert.IsFalse(game.Play(0, 0).Captured);
            Assert.AreEqual(1, game.PileCount);
        }

        [Test]
        public void AJack_CapturesWhatEverIsBelow()
        {
            var game = Table(new[] { C(Two, Suit.Heart), C(Seven, Suit.Club), C(King, Suit.Spade) },
                new[] { C(Jack, Suit.Heart) }, new[] { C(Two, Suit.Spade) });
            var result = game.Play(0, 0);
            Assert.IsTrue(result.Captured);
            Assert.IsFalse(result.Pisti, "a jack on a single other card is not a pisti");
            Assert.AreEqual(4, result.Cards);
        }

        [Test]
        public void AMatchOnASingleCard_IsAPisti_ForTenPoints()
        {
            var game = Table(new[] { C(Seven, Suit.Club) }, new[] { C(Seven, Suit.Heart) }, new[] { C(Two, Suit.Spade) });
            var result = game.Play(0, 0);
            Assert.IsTrue(result.Pisti);
            Assert.AreEqual(10, game.PistiPoints(0));
            Assert.AreEqual(1, game.Pistis(0));
        }

        [Test]
        public void AJackOnASingleJack_IsADoublePisti_ForTwentyPoints()
        {
            var game = Table(new[] { C(Jack, Suit.Club) }, new[] { C(Jack, Suit.Heart) }, new[] { C(Two, Suit.Spade) });
            var result = game.Play(0, 0);
            Assert.IsTrue(result.Pisti);
            Assert.AreEqual(20, game.PistiPoints(0));
        }

        [Test]
        public void WhenBothHandsAreEmpty_TheNextFourAreDealt_AndTheTurnPasses()
        {
            var deck = Enumerable.Range(20, 8).ToArray();
            var game = Table(new[] { C(Two, Suit.Heart) }, new[] { C(Seven, Suit.Club) }, new[] { C(Ace, Suit.Spade) }, deck);
            game.Play(0, 0);
            Assert.IsFalse(game.NeedsDeal);
            game.Play(1, 0);
            Assert.IsTrue(game.NeedsDeal);
            game.Deal();
            Assert.AreEqual(4, game.HandCount(0));
            Assert.AreEqual(4, game.HandCount(1));
            Assert.AreEqual(0, game.DeckCount);
            Assert.AreEqual(deck[0], game.Hand(0, 0), "you are dealt first");
            Assert.AreEqual(deck[4], game.Hand(1, 0));
            Assert.Throws<System.InvalidOperationException>(game.Deal, "nothing left");
        }

        [Test]
        public void TheEnd_GivesTheLastPileToTheLastCapturer_AndScoresTheCards()
        {
            var game = Table(new[] { C(Two, Suit.Club) }, new[] { C(Two, Suit.Heart) }, new[] { C(Ace, Suit.Spade) });
            game.Play(0, 0);
            Assert.IsFalse(game.Over);
            game.Play(1, 0);
            Assert.IsTrue(game.Over);
            // The first player captured the 2 of clubs (2 points, a pisti, 10); the ace stays on the pile.
            Assert.AreEqual(1, game.PileCount);
            game.Finish();
            Assert.AreEqual(0, game.PileCount);
            Assert.AreEqual(3, game.CapturedCount(0), "the last pile goes to the one who captured last");
            Assert.AreEqual(2 + 1 + 10 + 3, game.Score(0), "cards, the ace, the pisti and most cards");
            Assert.AreEqual(0, game.Score(1));
            Assert.AreEqual(0, game.Winner);
        }

        [Test]
        public void ATie_HasNoWinner_AndNoBonusForMostCards()
        {
            var game = Table(new int[0], new int[0], new int[0]);
            game.Finish();
            Assert.AreEqual(-1, game.Winner);
            Assert.AreEqual(0, game.Score(0));
        }

        [Test]
        public void Misuse_IsRefused()
        {
            var game = Table(new[] { C(Two, Suit.Club) }, new[] { C(Two, Suit.Heart) }, new int[0]);
            Assert.Throws<System.ArgumentOutOfRangeException>(() => game.Play(2, 0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => game.Play(0, 1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => game.Play(1, 0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => game.Hand(0, 5));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => game.PileAt(3));
            Assert.Throws<System.ArgumentException>(() => game.Arrange(new[] { 1, 1 }, new int[0], new int[0], new int[0]));
            Assert.Throws<System.ArgumentException>(() => game.Arrange(new[] { 60 }, new int[0], new int[0], new int[0]));
        }

        // --- the opponent

        [Test]
        public void TheOpponent_TakesAPisti_WhenItHasOne()
        {
            var game = Table(new[] { C(Seven, Suit.Club) }, new int[0], new[] { C(Ace, Suit.Spade), C(Seven, Suit.Heart), C(Jack, Suit.Club) });
            Assert.AreEqual(1, PistiOpponent.Choose(game, 1));
        }

        [Test]
        public void TheOpponent_KeepsItsJackForABigPile_AndDoesNotWasteItOnAnEmptyTable()
        {
            var empty = Table(new int[0], new int[0], new[] { C(Jack, Suit.Club), C(King, Suit.Heart) });
            Assert.AreEqual(1, PistiOpponent.Choose(empty, 1), "starts with the king");
            var small = Table(new[] { C(Seven, Suit.Heart), C(Queen, Suit.Club) }, new int[0], new[] { C(Jack, Suit.Heart), C(King, Suit.Heart) });
            Assert.AreEqual(1, PistiOpponent.Choose(small, 1), "two cards without points are not worth a jack");
            var big = Table(new[] { C(Ace, Suit.Club), C(Seven, Suit.Club), C(Ten, Suit.Diamond), C(Two, Suit.Club) }, new int[0],
                new[] { C(Jack, Suit.Heart), C(King, Suit.Heart) });
            Assert.AreEqual(0, PistiOpponent.Choose(big, 1), "four cards with points are");
        }

        [Test]
        public void TheOpponent_PlaysAMatchingRank_OnABiggerPile_ElseItsCheapestCard()
        {
            var match = Table(new[] { C(Two, Suit.Club), C(Seven, Suit.Club), C(King, Suit.Club) }, new int[0],
                new[] { C(Ace, Suit.Spade), C(King, Suit.Heart) });
            Assert.AreEqual(1, PistiOpponent.Choose(match, 1));
            var none = Table(new[] { C(Queen, Suit.Club) }, new int[0], new[] { C(Ace, Suit.Spade), C(Seven, Suit.Heart) });
            Assert.AreEqual(1, PistiOpponent.Choose(none, 1), "an ace would give points away");
        }

        [Test]
        public void ThousandGames_BetweenTheComputerAndItself_AlwaysEndWithEveryCardAccountedFor()
        {
            var wins = new int[3];
            for (var seed = 1; seed <= 1000; seed++)
            {
                var game = new PistiGame();
                game.Start((ulong)seed);
                var moves = 0;
                while (!game.Over)
                {
                    if (game.NeedsDeal) game.Deal();
                    var player = game.Turn;
                    game.Play(player, PistiOpponent.Choose(game, player));
                    Assert.Less(++moves, 60, $"game {seed} does not end");
                }

                game.Finish();
                Assert.AreEqual(52, game.CapturedCount(0) + game.CapturedCount(1), $"game {seed}");
                var cardPoints = Enumerable.Range(0, 2).Sum(p => game.Score(p) - game.PistiPoints(p) - game.MostCardsBonus(p));
                Assert.AreEqual(13, cardPoints, $"game {seed}");
                wins[game.Winner + 1]++;
            }

            Assert.Greater(wins[0], 0, "ties happen");
            Assert.Greater(wins[1], 300);
            Assert.Greater(wins[2], 300);
        }

        [Test]
        public void Playing_AllocatesNothing()
        {
            var game = new PistiGame();
            game.Start(5);
            AllocAssert.Zero(() =>
            {
                game.Start(5);
                while (!game.Over)
                {
                    if (game.NeedsDeal) game.Deal();
                    var player = game.Turn;
                    game.Play(player, PistiOpponent.Choose(game, player));
                }

                game.Finish();
            }, iterations: 20);
        }
    }
}

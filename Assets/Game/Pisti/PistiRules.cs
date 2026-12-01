using System;
using Flint.Core;

namespace Game.Pisti
{
    /// <summary>The four suits, in the order of card numbers.</summary>
    public enum Suit
    {
        Spade,
        Heart,
        Diamond,
        Club,
    }

    /// <summary>What the numbers 0 to 51 mean: thirteen ranks, ace to king, in four suits.</summary>
    public static class PistiCards
    {
        public const int Count = 52;
        private static readonly string[] Names = BuildNames();

        public static int Rank(int card) => card % 13 + 1;

        public static Suit SuitOf(int card) => (Suit)(card / 13);

        /// <summary>The name of the picture of a card in the atlas, such as card-10d.</summary>
        public static string Sprite(int card) => Names[card];

        /// <summary>Aces and jacks are worth one, the two of clubs two and the ten of diamonds three.</summary>
        public static int Points(int card)
        {
            var rank = Rank(card);
            if (rank == 1 || rank == 11) return 1;
            if (card == 3 * 13 + 1) return 2;
            return card == 2 * 13 + 9 ? 3 : 0;
        }

        private static string[] BuildNames()
        {
            var ranks = new[] { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };
            var suits = new[] { "s", "h", "d", "c" };
            var names = new string[Count];
            for (var card = 0; card < Count; card++) names[card] = "card-" + ranks[card % 13] + suits[card / 13];
            return names;
        }
    }

    /// <summary>What one played card did.</summary>
    public struct PlayResult
    {
        public int Player;
        public int Card;
        /// <summary>Whether the card took the pile.</summary>
        public bool Captured;
        /// <summary>Whether it matched the only card of the pile.</summary>
        public bool Pisti;
        /// <summary>How many cards were taken, the played one included.</summary>
        public int Cards;
    }

    /// <summary>
    /// One game of Pisti between two players, without pictures: a card that matches the rank of the top card of the pile, or
    /// a jack, takes the whole pile; matching the only card is a pisti, ten points (twenty for two jacks). Cards are dealt
    /// four at a time. Aces, jacks, the two of clubs and the ten of diamonds count, and the one with more cards gets three.
    /// Everything is preallocated: a game allocates nothing.
    /// </summary>
    public sealed class PistiGame
    {
        public const int HandSize = 4;
        private const int MostCards = 3;

        private readonly int[] deck = new int[PistiCards.Count];
        private readonly int[] pile = new int[PistiCards.Count];
        private readonly int[,] hands = new int[2, HandSize];
        private readonly int[] handCounts = new int[2];
        private readonly int[] captured = new int[2];
        private readonly int[] cardPoints = new int[2];
        private readonly int[] pistis = new int[2];
        private readonly int[] pistiPoints = new int[2];
        private int deckStart;
        private int deckEnd;
        private int lastCapturer = -1;
        private bool finished;

        public int PileCount { get; private set; }
        public int DeckCount => deckEnd - deckStart;
        /// <summary>The player to play next, zero for the one at the bottom.</summary>
        public int Turn { get; private set; }
        /// <summary>The card on top of the pile, or -1.</summary>
        public int Top => PileCount > 0 ? pile[PileCount - 1] : -1;
        public bool NeedsDeal => handCounts[0] == 0 && handCounts[1] == 0 && DeckCount > 0;
        public bool Over => handCounts[0] == 0 && handCounts[1] == 0 && DeckCount == 0;
        public int Pistis(int player) => pistis[Check(player)];
        public int PistiPoints(int player) => pistiPoints[Check(player)];
        public int CapturedCount(int player) => captured[Check(player)];
        public int HandCount(int player) => handCounts[Check(player)];
        public int Winner { get; private set; } = -1;
        /// <summary>The player who took cards last, or -1: the rest of the pile is theirs at the end.</summary>
        public int LastCapturer => lastCapturer;

        public int PileAt(int index) =>
            (uint)index < (uint)PileCount ? pile[index] : throw new ArgumentOutOfRangeException(nameof(index));

        public int DeckAt(int index) =>
            (uint)index < (uint)DeckCount ? deck[deckStart + index] : throw new ArgumentOutOfRangeException(nameof(index));

        public int Hand(int player, int index) =>
            (uint)index < (uint)handCounts[Check(player)] ? hands[player, index] : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>Three points for having taken more cards than the other player, once the game is over.</summary>
        public int MostCardsBonus(int player)
        {
            Check(player);
            return finished && captured[player] > captured[1 - player] ? MostCards : 0;
        }

        /// <summary>Points so far: the cards, the pistis and, after <see cref="Finish"/>, the most cards bonus.</summary>
        public int Score(int player) => cardPoints[Check(player)] + pistiPoints[player] + MostCardsBonus(player);

        /// <summary>Shuffles and deals: four cards to the pile, four to each player, the rest stays in the deck.</summary>
        public void Start(ulong seed)
        {
            for (var i = 0; i < PistiCards.Count; i++) deck[i] = i;
            new FlintRandom(seed).Shuffle(new Span<int>(deck));
            Reset();
            deckStart = 0;
            deckEnd = PistiCards.Count;
            for (var i = 0; i < 4; i++) pile[PileCount++] = deck[deckStart++];
            Deal();
        }

        /// <summary>Sets a table by hand, for tests and saved games. Cards may appear once.</summary>
        public void Arrange(int[] onPile, int[] first, int[] second, int[] inDeck)
        {
            var seen = new bool[PistiCards.Count];
            foreach (var list in new[] { onPile, first, second, inDeck })
                foreach (var card in list)
                {
                    if ((uint)card >= PistiCards.Count || seen[card]) throw new ArgumentException($"Card {card} is wrong or appears twice.");
                    seen[card] = true;
                }

            Reset();
            for (var i = 0; i < onPile.Length; i++) pile[i] = onPile[i];
            PileCount = onPile.Length;
            for (var i = 0; i < first.Length; i++) hands[0, i] = first[i];
            handCounts[0] = first.Length;
            for (var i = 0; i < second.Length; i++) hands[1, i] = second[i];
            handCounts[1] = second.Length;
            for (var i = 0; i < inDeck.Length; i++) deck[i] = inDeck[i];
            deckStart = 0;
            deckEnd = inDeck.Length;
        }

        /// <summary>Deals four cards to each player, the one at the bottom first, and gives them the turn.</summary>
        public void Deal()
        {
            if (DeckCount < 2 * HandSize) throw new InvalidOperationException("There are not enough cards left to deal.");
            for (var player = 0; player < 2; player++)
            {
                for (var i = 0; i < HandSize; i++) hands[player, i] = deck[deckStart++];
                handCounts[player] = HandSize;
            }

            Turn = 0;
        }

        /// <summary>Plays the card at a place of a hand.</summary>
        public PlayResult Play(int player, int index)
        {
            if ((uint)index >= (uint)handCounts[Check(player)]) throw new ArgumentOutOfRangeException(nameof(index));
            var card = hands[player, index];
            for (var i = index; i < handCounts[player] - 1; i++) hands[player, i] = hands[player, i + 1];
            handCounts[player]--;

            var result = new PlayResult { Player = player, Card = card };
            var before = PileCount;
            var matches = before > 0 && PistiCards.Rank(card) == PistiCards.Rank(pile[before - 1]);
            pile[PileCount++] = card;
            if (before > 0 && (matches || PistiCards.Rank(card) == 11))
            {
                result.Captured = true;
                result.Cards = PileCount;
                result.Pisti = before == 1 && matches;
                for (var i = 0; i < PileCount; i++) cardPoints[player] += PistiCards.Points(pile[i]);
                captured[player] += PileCount;
                if (result.Pisti)
                {
                    pistis[player]++;
                    pistiPoints[player] += PistiCards.Rank(card) == 11 ? 20 : 10;
                }

                PileCount = 0;
                lastCapturer = player;
            }

            Turn = 1 - player;
            return result;
        }

        /// <summary>Ends the game: what is left of the pile goes to the one who took last, and the winner is known.</summary>
        public void Finish()
        {
            if (lastCapturer >= 0)
            {
                for (var i = 0; i < PileCount; i++) cardPoints[lastCapturer] += PistiCards.Points(pile[i]);
                captured[lastCapturer] += PileCount;
                PileCount = 0;
            }

            finished = true;
            var first = Score(0);
            var second = Score(1);
            Winner = first > second ? 0 : second > first ? 1 : -1;
        }

        private int Check(int player) =>
            (uint)player < 2 ? player : throw new ArgumentOutOfRangeException(nameof(player));

        private void Reset()
        {
            PileCount = 0;
            Turn = 0;
            for (var player = 0; player < 2; player++)
            {
                handCounts[player] = 0;
                captured[player] = cardPoints[player] = pistis[player] = pistiPoints[player] = 0;
            }

            lastCapturer = -1;
            finished = false;
            Winner = -1;
            deckStart = deckEnd = 0;
        }
    }

    /// <summary>The computer player: takes a pisti when it can, keeps its jacks for a pile worth taking.</summary>
    public static class PistiOpponent
    {
        /// <summary>The place in the hand of the player of the card to play.</summary>
        public static int Choose(PistiGame game, int player)
        {
            var count = game.HandCount(player);
            if (count == 0) throw new InvalidOperationException("The player has no card.");
            var pile = game.PileCount;
            var top = game.Top;
            var pilePoints = 0;
            for (var i = 0; i < pile; i++) pilePoints += PistiCards.Points(game.PileAt(i));

            var match = -1;
            var jack = -1;
            var cheapest = 0;
            var cheapestCost = int.MaxValue;
            for (var i = 0; i < count; i++)
            {
                var card = game.Hand(player, i);
                var rank = PistiCards.Rank(card);
                if (pile > 0 && match < 0 && rank == PistiCards.Rank(top)) match = i;
                if (rank == 11 && jack < 0) jack = i;
                // What it costs to put the card down: its points, and a jack is worth more kept.
                var cost = PistiCards.Points(card) * 10 + (rank == 11 ? 100 : 0);
                if (cost < cheapestCost)
                {
                    cheapestCost = cost;
                    cheapest = i;
                }
            }

            if (match >= 0 && (pile == 1 || pile >= 2)) return match;
            if (jack >= 0 && pile > 0 && (pile >= 3 || pilePoints >= 2)) return jack;
            return cheapest;
        }
    }
}

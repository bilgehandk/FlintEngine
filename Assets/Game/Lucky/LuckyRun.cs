using System;
using System.Collections.Generic;
using Flint.Core;

namespace Game.Lucky
{
    /// <summary>Where a run stands.</summary>
    public enum RunPhase
    {
        /// <summary>A blind is being played.</summary>
        Playing,
        /// <summary>A blind was cleared and the shop is open.</summary>
        Shop,
        /// <summary>The boss of the last ante was cleared.</summary>
        Won,
        /// <summary>The hands ran out below the target.</summary>
        Lost,
    }

    /// <summary>What one played hand did.</summary>
    public readonly struct PlayOutcome
    {
        /// <summary>Creates an outcome.</summary>
        public PlayOutcome(HandResult hand, ScoreBreakdown score, bool cleared)
        {
            Hand = hand;
            Score = score;
            Cleared = cleared;
        }

        /// <summary>The hand that was played.</summary>
        public HandResult Hand { get; }

        /// <summary>Its chips, mult and total.</summary>
        public ScoreBreakdown Score { get; }

        /// <summary>Whether the blind was cleared by it.</summary>
        public bool Cleared { get; }
    }

    /// <summary>
    /// A run of eight antes of three blinds each: play up to five cards of a hand of eight against a target, discard
    /// to improve, buy jokers between blinds. The rules only; the game that shows them is <c>LuckyApp</c>.
    /// </summary>
    public sealed class LuckyRun
    {
        /// <summary>Antes in a run.</summary>
        public const int Antes = 8;
        /// <summary>Cards in a hand.</summary>
        public const int HandSize = 8;
        /// <summary>Most cards in one played hand.</summary>
        public const int MostPlayed = 5;
        /// <summary>Slots for jokers.</summary>
        public const int JokerSlots = 5;

        private static readonly long[] AnteTargets = { 100, 250, 600, 1500, 3500, 8000, 18000, 40000 };
        private static readonly int[] BlindMult10 = { 10, 15, 20 };
        private static readonly int[] BlindReward = { 3, 4, 5 };
        private static readonly int[] Prices = { 4, 4, 5, 5, 5, 7, 6, 6, 6, 6 };

        private readonly List<int> deck = new List<int>(LuckyCards.Count);
        private readonly List<int> hand = new List<int>(HandSize);
        private readonly List<JokerKind> jokers = new List<JokerKind>(JokerSlots);
        private readonly List<JokerKind> offers = new List<JokerKind>(2);
        private FlintRandom random;
        private int rerolls;

        /// <summary>Starts a run; the same seed deals the same cards and offers.</summary>
        public LuckyRun(ulong seed)
        {
            random = new FlintRandom(seed);
            Ante = 1;
            Money = 4;
            StartBlind();
        }

        /// <summary>The target of a blind: the ante's base times 1, 1.5 or 2.</summary>
        public static long TargetOf(int ante, int blind) => AnteTargets[ante - 1] * BlindMult10[blind] / 10;

        /// <summary>What a joker costs.</summary>
        public static int PriceOf(JokerKind joker) => Prices[(int)joker];

        /// <summary>Where the run stands.</summary>
        public RunPhase Phase { get; private set; }
        /// <summary>1 to 8.</summary>
        public int Ante { get; private set; }
        /// <summary>0 small, 1 big, 2 boss.</summary>
        public int BlindIndex { get; private set; }
        /// <summary>The score the blind asks for.</summary>
        public long Target { get; private set; }
        /// <summary>The score of this blind so far.</summary>
        public long Score { get; private set; }
        /// <summary>Hands that can still be played.</summary>
        public int HandsLeft { get; private set; }
        /// <summary>Discards that can still be made.</summary>
        public int DiscardsLeft { get; private set; }
        /// <summary>Dollars held.</summary>
        public int Money { get; private set; }
        /// <summary>The suit the boss blind leaves without chips; null on the other blinds.</summary>
        public LuckySuit? Debuffed { get; private set; }
        /// <summary>The cards in the hand, left to right.</summary>
        public IReadOnlyList<int> Hand => hand;
        /// <summary>Cards still in the deck.</summary>
        public int DeckLeft => deck.Count;
        /// <summary>The jokers held, in the order they act.</summary>
        public IReadOnlyList<JokerKind> Jokers => jokers;
        /// <summary>The jokers for sale.</summary>
        public IReadOnlyList<JokerKind> Offers => offers;
        /// <summary>What the next reroll costs.</summary>
        public int RerollCost => 3 + rerolls;

        /// <summary>Plays the cards at <paramref name="indices"/> of the hand (one to five, each once).</summary>
        public PlayOutcome Play(int[] indices)
        {
            Check(indices);
            if (Phase != RunPhase.Playing) throw new InvalidOperationException("No blind is being played.");
            if (HandsLeft == 0) throw new InvalidOperationException("No hands are left.");
            var cards = new int[indices.Length];
            for (var i = 0; i < indices.Length; i++) cards[i] = hand[indices[i]];
            var result = LuckyHands.Evaluate(cards);
            HandsLeft--;
            var score = LuckyScoring.Score(result, cards, jokers.ToArray(),
                new ScoreContext { HandsLeft = HandsLeft, Money = Money, Debuffed = Debuffed });
            Score += score.Total;
            Replace(indices);
            var cleared = Score >= Target;
            if (cleared) Clear();
            else if (HandsLeft == 0) Phase = RunPhase.Lost;
            return new PlayOutcome(result, score, cleared);
        }

        /// <summary>Swaps the cards at <paramref name="indices"/> for new ones; false when no discards are left.</summary>
        public bool Discard(int[] indices)
        {
            Check(indices);
            if (Phase != RunPhase.Playing || DiscardsLeft == 0) return false;
            DiscardsLeft--;
            Replace(indices);
            return true;
        }

        /// <summary>Buys the offer at <paramref name="offer"/>; false when it cannot be paid or the slots are full.</summary>
        public bool Buy(int offer)
        {
            if (Phase != RunPhase.Shop || (uint)offer >= (uint)offers.Count || jokers.Count >= JokerSlots) return false;
            var price = PriceOf(offers[offer]);
            if (Money < price) return false;
            Money -= price;
            jokers.Add(offers[offer]);
            offers.RemoveAt(offer);
            return true;
        }

        /// <summary>Draws two new offers for <see cref="RerollCost"/>; false when that cannot be paid.</summary>
        public bool Reroll()
        {
            if (Phase != RunPhase.Shop || Money < RerollCost) return false;
            Money -= RerollCost;
            rerolls++;
            Stock();
            return true;
        }

        /// <summary>Sells the joker in <paramref name="slot"/> for half its price.</summary>
        public bool Sell(int slot)
        {
            if ((uint)slot >= (uint)jokers.Count) return false;
            Money += PriceOf(jokers[slot]) / 2;
            jokers.RemoveAt(slot);
            return true;
        }

        /// <summary>Leaves the shop for the next blind.</summary>
        public void NextBlind()
        {
            if (Phase != RunPhase.Shop) throw new InvalidOperationException("The shop is not open.");
            if (++BlindIndex == 3)
            {
                BlindIndex = 0;
                Ante++;
            }

            StartBlind();
        }

        /// <summary>
        /// Puts the run in a state a test or a tutorial needs; whatever is left out stays as it is.
        /// </summary>
        public void Arrange(int? ante = null, int? blind = null, long? score = null, long? target = null, int? money = null,
            JokerKind[] jokers = null)
        {
            if (ante != null) Ante = ante.Value;
            if (blind != null) BlindIndex = blind.Value;
            if (ante != null || blind != null)
            {
                Target = TargetOf(Ante, BlindIndex);
                Debuffed = BlindIndex == 2 ? (LuckySuit)((Ante - 1) % 4) : (LuckySuit?)null;
            }

            if (score != null) Score = score.Value;
            if (target != null) Target = target.Value;
            if (money != null) Money = money.Value;
            if (jokers != null)
            {
                this.jokers.Clear();
                this.jokers.AddRange(jokers);
            }
        }

        private void Check(int[] indices)
        {
            if (indices == null || indices.Length == 0 || indices.Length > MostPlayed)
                throw new ArgumentException("One to five cards.", nameof(indices));
            for (var i = 0; i < indices.Length; i++)
            {
                if ((uint)indices[i] >= (uint)hand.Count) throw new ArgumentException("No such card in the hand.", nameof(indices));
                for (var j = 0; j < i; j++)
                    if (indices[j] == indices[i]) throw new ArgumentException("A card can be chosen once.", nameof(indices));
            }
        }

        // The chosen cards leave the hand; new ones are drawn up to a full hand while the deck lasts.
        private void Replace(int[] indices)
        {
            var sorted = (int[])indices.Clone();
            Array.Sort(sorted);
            for (var i = sorted.Length - 1; i >= 0; i--) hand.RemoveAt(sorted[i]);
            Draw();
        }

        private void Draw()
        {
            while (hand.Count < HandSize && deck.Count > 0)
            {
                hand.Add(deck[deck.Count - 1]);
                deck.RemoveAt(deck.Count - 1);
            }
        }

        private void StartBlind()
        {
            Phase = RunPhase.Playing;
            Target = TargetOf(Ante, BlindIndex);
            Debuffed = BlindIndex == 2 ? (LuckySuit)((Ante - 1) % 4) : (LuckySuit?)null;
            Score = 0;
            HandsLeft = 4;
            DiscardsLeft = 3;
            rerolls = 0;
            deck.Clear();
            hand.Clear();
            for (var card = 0; card < LuckyCards.Count; card++) deck.Add(card);
            var shuffled = deck.ToArray();
            random.Shuffle(shuffled);
            deck.Clear();
            deck.AddRange(shuffled);
            Draw();
        }

        private void Clear()
        {
            Money += BlindReward[BlindIndex] + HandsLeft;
            if (Ante == Antes && BlindIndex == 2)
            {
                Phase = RunPhase.Won;
                return;
            }

            Phase = RunPhase.Shop;
            Stock();
        }

        private void Stock()
        {
            offers.Clear();
            var kinds = Enum.GetValues(typeof(JokerKind)).Length;
            while (offers.Count < 2)
            {
                var joker = (JokerKind)random.NextInt(0, kinds);
                if (!offers.Contains(joker)) offers.Add(joker);
            }
        }
    }
}

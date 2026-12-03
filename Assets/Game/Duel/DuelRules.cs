using Flint.Core;
using Unity.Collections;

namespace Game.Duel
{
    /// <summary>A card standing in a column.</summary>
    public struct DuelUnit
    {
        /// <summary>The card, 0 to 51.</summary>
        public byte Card;
        /// <summary>What is left of its strength; an empty column has none.</summary>
        public byte Strength;
        /// <summary>Whether it strikes at the end of its owner's turn; a card just played waits one turn.</summary>
        public bool Ready;
    }

    /// <summary>One of the two players. Plain data.</summary>
    public struct DuelSide
    {
        /// <summary>Cards not drawn yet.</summary>
        public FixedList32Bytes<byte> Deck;
        /// <summary>Cards in the hand.</summary>
        public FixedList32Bytes<byte> Hand;
        /// <summary>The three columns.</summary>
        public FixedList32Bytes<DuelUnit> Units;
        /// <summary>Life left.</summary>
        public int Life;
        /// <summary>What may still be spent this turn.</summary>
        public int Energy;
    }

    /// <summary>A whole duel. Plain data, so a copy of it is a move that can be taken back.</summary>
    public struct DuelState
    {
        /// <summary>The player at the bottom.</summary>
        public DuelSide Bottom;
        /// <summary>The opponent at the top.</summary>
        public DuelSide Top;
        /// <summary>Turns begun, from 1; odd turns are the bottom player's.</summary>
        public int Turn;

        /// <summary>Whose turn it is, 0 for the bottom.</summary>
        public int Active => (Turn - 1) & 1;
    }

    /// <summary>
    /// The rules of the three column card duel. A card costs and has as much strength as its rank, ace to nine. At the
    /// end of a turn the cards that waited since the turn before strike: the card facing them, or the other player.
    /// </summary>
    public static class DuelRules
    {
        /// <summary>Columns of the table.</summary>
        public const int Columns = 3;
        /// <summary>Life at the start.</summary>
        public const int Life = 20;
        /// <summary>Cards dealt at the start.</summary>
        public const int Dealt = 4;
        /// <summary>Most cards in a hand.</summary>
        public const int HandLimit = 5;
        /// <summary>Most energy of a turn.</summary>
        public const int TopEnergy = 9;
        /// <summary>Turns of a duel; after them the player with more life wins.</summary>
        public const int Turns = 24;
        /// <summary><see cref="Winner"/> while the duel goes on.</summary>
        public const int Running = -1;
        /// <summary><see cref="Winner"/> when neither is ahead at the end.</summary>
        public const int Tie = 2;

        /// <summary>1 for an ace up to 9.</summary>
        public static int Cost(int card) => card % 13 + 1;

        /// <summary>A new duel: hearts and diamonds below, spades and clubs above, ace to nine, shuffled.</summary>
        public static DuelState New(ulong seed)
        {
            var random = new FlintRandom(seed);
            var state = new DuelState { Bottom = Side(ref random, 1, 2), Top = Side(ref random, 0, 3), Turn = 1 };
            state.Bottom.Energy = Energy(1);
            return state;
        }

        /// <summary>The energy of a turn: two in the first round, one more each round.</summary>
        public static int Energy(int turn) => System.Math.Min((turn + 1) / 2 + 1, TopEnergy);

        /// <summary>0 or 1 for the player who won, <see cref="Tie"/>, or <see cref="Running"/>.</summary>
        public static int Winner(in DuelState state)
        {
            if (state.Top.Life <= 0) return 0;
            if (state.Bottom.Life <= 0) return 1;
            if (state.Turn <= Turns) return Running;
            if (state.Bottom.Life == state.Top.Life) return Tie;
            return state.Bottom.Life > state.Top.Life ? 0 : 1;
        }

        /// <summary>Whether the player whose turn it is may put this card of the hand into this column.</summary>
        public static bool CanPlay(in DuelState state, int hand, int column)
        {
            var side = state.Active == 0 ? state.Bottom : state.Top;
            return Winner(state) == Running && (uint)hand < (uint)side.Hand.Length && (uint)column < Columns
                   && side.Units[column].Strength == 0 && Cost(side.Hand[hand]) <= side.Energy;
        }

        /// <summary>Puts a card into a column; false when the rules do not allow it.</summary>
        public static bool Play(ref DuelState state, int hand, int column)
        {
            if (!CanPlay(state, hand, column)) return false;
            if (state.Active == 0) Place(ref state.Bottom, hand, column);
            else Place(ref state.Top, hand, column);
            return true;
        }

        /// <summary>Lets the waiting cards strike and gives the turn to the other player, who draws a card.</summary>
        public static void EndTurn(ref DuelState state)
        {
            if (Winner(state) != Running) return;
            if (state.Active == 0) Strike(ref state.Bottom, ref state.Top);
            else Strike(ref state.Top, ref state.Bottom);
            state.Turn++;
            if (Winner(state) != Running) return;
            if (state.Active == 0) Begin(ref state.Bottom, state.Turn);
            else Begin(ref state.Top, state.Turn);
        }

        private static DuelSide Side(ref FlintRandom random, int first, int second)
        {
            var side = new DuelSide { Life = Life };
            for (var rank = 0; rank < 9; rank++)
            {
                side.Deck.Add((byte)(first * 13 + rank));
                side.Deck.Add((byte)(second * 13 + rank));
            }

            for (var i = side.Deck.Length - 1; i > 0; i--)
            {
                var j = random.NextInt(0, i + 1);
                (side.Deck[i], side.Deck[j]) = (side.Deck[j], side.Deck[i]);
            }

            for (var i = 0; i < Dealt; i++) Draw(ref side);
            for (var i = 0; i < Columns; i++) side.Units.Add(default);
            return side;
        }

        private static void Draw(ref DuelSide side)
        {
            if (side.Deck.Length == 0 || side.Hand.Length >= HandLimit) return;
            side.Hand.Add(side.Deck[side.Deck.Length - 1]);
            side.Deck.Length--;
        }

        private static void Begin(ref DuelSide side, int turn)
        {
            side.Energy = Energy(turn);
            Draw(ref side);
        }

        private static void Place(ref DuelSide side, int hand, int column)
        {
            var card = side.Hand[hand];
            side.Hand.RemoveAt(hand);
            side.Energy -= Cost(card);
            side.Units[column] = new DuelUnit { Card = card, Strength = (byte)Cost(card) };
        }

        private static void Strike(ref DuelSide attacker, ref DuelSide defender)
        {
            for (var column = 0; column < Columns; column++)
            {
                var unit = attacker.Units[column];
                if (unit.Strength == 0) continue;
                if (unit.Ready)
                {
                    var facing = defender.Units[column];
                    if (facing.Strength == 0) defender.Life -= unit.Strength;
                    else
                    {
                        // Both lose as much as the weaker one has left.
                        var blow = (byte)System.Math.Min(unit.Strength, facing.Strength);
                        unit.Strength -= blow;
                        facing.Strength -= blow;
                        defender.Units[column] = facing.Strength == 0 ? default : facing;
                    }
                }

                unit.Ready = true;
                attacker.Units[column] = unit.Strength == 0 ? default : unit;
            }
        }
    }

    /// <summary>A computer player that takes the move which looks best right now, until none is worth it.</summary>
    public static class DuelOpponent
    {
        /// <summary>The next card to play on the turn of <paramref name="state"/>; false when the turn should end.</summary>
        public static bool TryChoose(in DuelState state, out int hand, out int column)
        {
            var side = state.Active == 0 ? state.Bottom : state.Top;
            var other = state.Active == 0 ? state.Top : state.Bottom;
            hand = column = -1;
            var best = 0;
            for (var h = 0; h < side.Hand.Length; h++)
            for (var c = 0; c < DuelRules.Columns; c++)
            {
                if (!DuelRules.CanPlay(state, h, c)) continue;
                var value = Value(DuelRules.Cost(side.Hand[h]), other.Units[c].Strength);
                if (value <= best) continue;
                best = value;
                hand = h;
                column = c;
            }

            return hand >= 0;
        }

        private static int Value(int mine, int facing)
        {
            // An open column is pressure on the other player.
            if (facing == 0) return mine * 2;
            // Stopping a card saves life; removing it is better still, and what is left over counts.
            return mine >= facing ? 20 + facing * 2 + (mine - facing) : mine + facing;
        }
    }
}

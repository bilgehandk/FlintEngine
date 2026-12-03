using Flint.Core;
using Flint.TestSupport;
using Game.Duel;
using NUnit.Framework;
using Unity.Collections;

namespace Game.Tests
{
    public sealed class DuelRulesTests
    {
        // A card of a rank from the bottom player's hearts.
        private static byte Card(int rank) => (byte)(13 + rank - 1);

        private static DuelState With(params int[] ranks)
        {
            var state = DuelRules.New(1);
            state.Bottom.Hand.Clear();
            foreach (var rank in ranks) state.Bottom.Hand.Add(Card(rank));
            state.Bottom.Energy = DuelRules.TopEnergy;
            return state;
        }

        private static DuelUnit Unit(int strength, bool ready = true) =>
            new DuelUnit { Card = Card(strength), Strength = (byte)strength, Ready = ready };

        [Test]
        public void ADuelDeals_EighteenCardsOfItsColoursToEach_TheSameForTheSameSeed()
        {
            var state = DuelRules.New(5);
            Assert.AreEqual(state, DuelRules.New(5));
            Assert.AreNotEqual(state.Bottom.Hand, DuelRules.New(6).Bottom.Hand);
            Assert.AreEqual(DuelRules.Dealt, state.Bottom.Hand.Length);
            Assert.AreEqual(18 - DuelRules.Dealt, state.Bottom.Deck.Length);
            foreach (var card in state.Bottom.Deck) Assert.That(card / 13, Is.EqualTo(1).Or.EqualTo(2));
            foreach (var card in state.Top.Deck) Assert.That(card / 13, Is.EqualTo(0).Or.EqualTo(3));
            Assert.AreEqual(2, state.Bottom.Energy);
            Assert.AreEqual(0, state.Active);
            Assert.AreEqual(DuelRules.Running, DuelRules.Winner(state));
        }

        [Test]
        public void ACard_CostsItsRank_AndNeedsAFreeColumn()
        {
            var state = With(4, 3, 9);
            state.Bottom.Energy = 7;
            Assert.IsFalse(DuelRules.Play(ref state, 2, 0), "too dear");
            Assert.IsTrue(DuelRules.Play(ref state, 0, 1));
            Assert.AreEqual(3, state.Bottom.Energy);
            Assert.AreEqual(2, state.Bottom.Hand.Length);
            Assert.AreEqual(4, state.Bottom.Units[1].Strength);
            Assert.IsFalse(state.Bottom.Units[1].Ready);
            Assert.IsFalse(DuelRules.Play(ref state, 0, 1), "taken");
            Assert.IsFalse(DuelRules.Play(ref state, 5, 0));
            Assert.IsFalse(DuelRules.Play(ref state, 0, 3));
        }

        [Test]
        public void ANewCardWaits_ThenStrikesTheCardFacingItOrThePlayer()
        {
            var state = With(5);
            DuelRules.Play(ref state, 0, 0);
            DuelRules.EndTurn(ref state);
            Assert.AreEqual(DuelRules.Life, state.Top.Life, "it waits a turn");
            Assert.AreEqual(1, state.Active);
            Assert.AreEqual(DuelRules.Dealt + 1, state.Top.Hand.Length);
            DuelRules.EndTurn(ref state);
            DuelRules.EndTurn(ref state);
            Assert.AreEqual(DuelRules.Life - 5, state.Top.Life);

            state.Turn = 5;
            state.Bottom.Units[1] = Unit(7);
            state.Top.Units[1] = Unit(3, false);
            state.Bottom.Units[2] = Unit(2);
            state.Top.Units[2] = Unit(6);
            var life = state.Top.Life;
            DuelRules.EndTurn(ref state);
            Assert.AreEqual(4, state.Bottom.Units[1].Strength);
            Assert.AreEqual(0, state.Top.Units[1].Strength);
            Assert.AreEqual(0, state.Bottom.Units[2].Strength);
            Assert.AreEqual(4, state.Top.Units[2].Strength);
            Assert.AreEqual(life - 5, state.Top.Life, "only the open column reaches the player");
        }

        [Test]
        public void TheDuel_EndsWithoutLife_OrAfterItsLastTurn()
        {
            var state = With();
            state.Top.Life = 3;
            state.Bottom.Units[0] = Unit(3);
            DuelRules.EndTurn(ref state);
            Assert.AreEqual(0, DuelRules.Winner(state));
            var after = state;
            DuelRules.EndTurn(ref state);
            Assert.AreEqual(after, state, "nothing moves any more");

            state = With();
            state.Turn = DuelRules.Turns + 1;
            Assert.AreEqual(DuelRules.Tie, DuelRules.Winner(state));
            state.Bottom.Life--;
            Assert.AreEqual(1, DuelRules.Winner(state));
            state.Bottom.Life += 2;
            Assert.AreEqual(0, DuelRules.Winner(state));
        }

        [Test]
        public void TheOpponent_RemovesAnAttackerWhenItCan_AndStopsWhenNothingFits()
        {
            var state = With(2, 6, 8);
            state.Bottom.Energy = 8;
            state.Top.Units[2] = Unit(5);
            Assert.IsTrue(DuelOpponent.TryChoose(state, out var hand, out var column));
            Assert.AreEqual(2, column);
            Assert.Greater(DuelRules.Cost(state.Bottom.Hand[hand]), 5, "strong enough to be left standing");
            state.Bottom.Energy = 1;
            Assert.IsFalse(DuelOpponent.TryChoose(state, out _, out _));
        }

        [Test]
        public void TwoComputers_AlwaysFinish_AndThinkingAllocatesNothing()
        {
            var wins = new int[3];
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var state = DuelRules.New(seed);
                while (DuelRules.Winner(state) == DuelRules.Running)
                {
                    while (DuelOpponent.TryChoose(state, out var hand, out var column))
                        Assert.IsTrue(DuelRules.Play(ref state, hand, column));
                    DuelRules.EndTurn(ref state);
                }

                wins[DuelRules.Winner(state)]++;
            }

            Assert.Greater(wins[0], 20, string.Join(" ", wins));
            Assert.Greater(wins[1], 20, string.Join(" ", wins));
            var game = DuelRules.New(3);
            AllocAssert.Zero(() =>
            {
                var state = game;
                for (var turn = 0; turn < 6; turn++)
                {
                    while (DuelOpponent.TryChoose(state, out var hand, out var column)) DuelRules.Play(ref state, hand, column);
                    DuelRules.EndTurn(ref state);
                }
            });
        }
    }
}

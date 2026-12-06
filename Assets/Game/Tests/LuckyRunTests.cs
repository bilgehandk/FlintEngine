using System.Linq;
using Game.Lucky;
using NUnit.Framework;

namespace Game.Tests
{
    public sealed class LuckyRunTests
    {
        private static int[] Indices(int count) => Enumerable.Range(0, count).ToArray();

        [Test]
        public void ANewRun_StartsAtTheSmallBlindOfTheFirstAnteWithAFullHand()
        {
            var run = new LuckyRun(1);
            Assert.AreEqual(RunPhase.Playing, run.Phase);
            Assert.AreEqual(1, run.Ante);
            Assert.AreEqual(0, run.BlindIndex);
            Assert.AreEqual(100, run.Target);
            Assert.AreEqual(4, run.HandsLeft);
            Assert.AreEqual(3, run.DiscardsLeft);
            Assert.AreEqual(4, run.Money);
            Assert.AreEqual(8, run.Hand.Count);
            Assert.AreEqual(44, run.DeckLeft);
            Assert.AreEqual(8, run.Hand.Distinct().Count(), "a card once");
        }

        [Test]
        public void TheSameSeed_DealsTheSameCards_AndAnotherDealsOthers()
        {
            Assert.AreEqual(new LuckyRun(7).Hand.ToArray(), new LuckyRun(7).Hand.ToArray());
            Assert.AreNotEqual(new LuckyRun(7).Hand.ToArray(), new LuckyRun(8).Hand.ToArray());
        }

        [Test]
        public void TargetsRiseWithTheBlindAndTheAnte()
        {
            Assert.AreEqual(100, LuckyRun.TargetOf(1, 0));
            Assert.AreEqual(150, LuckyRun.TargetOf(1, 1));
            Assert.AreEqual(200, LuckyRun.TargetOf(1, 2));
            Assert.AreEqual(250, LuckyRun.TargetOf(2, 0));
            Assert.AreEqual(80000, LuckyRun.TargetOf(8, 2));
        }

        [Test]
        public void APlayedHand_ScoresAndIsReplacedFromTheDeck()
        {
            var run = new LuckyRun(3);
            var played = new[] { run.Hand[0], run.Hand[1] };
            var outcome = run.Play(new[] { 0, 1 });
            Assert.Greater(outcome.Score.Total, 0);
            Assert.AreEqual(outcome.Score.Total, run.Score);
            Assert.AreEqual(3, run.HandsLeft);
            Assert.AreEqual(8, run.Hand.Count);
            Assert.AreEqual(42, run.DeckLeft);
            Assert.IsFalse(run.Hand.Contains(played[0]) || run.Hand.Contains(played[1]));
        }

        [Test]
        public void ADiscard_ReplacesCardsWithoutScoring_AndCostsADiscard()
        {
            var run = new LuckyRun(3);
            Assert.IsTrue(run.Discard(new[] { 0, 1, 2 }));
            Assert.AreEqual(2, run.DiscardsLeft);
            Assert.AreEqual(4, run.HandsLeft);
            Assert.AreEqual(0, run.Score);
            Assert.AreEqual(8, run.Hand.Count);
            Assert.AreEqual(41, run.DeckLeft);
            Assert.IsTrue(run.Discard(new[] { 0 }) && run.Discard(new[] { 0 }));
            Assert.IsFalse(run.Discard(new[] { 0 }), "no discards left");
        }

        [TestCase(new int[0])]
        [TestCase(new[] { 0, 0 })]
        [TestCase(new[] { 8 })]
        [TestCase(new[] { -1 })]
        [TestCase(new[] { 0, 1, 2, 3, 4, 5 })]
        public void AHandOfTheWrongCards_IsRefused(int[] indices)
        {
            var run = new LuckyRun(3);
            Assert.Throws<System.ArgumentException>(() => run.Play(indices));
            Assert.Throws<System.ArgumentException>(() => run.Discard(indices));
            Assert.AreEqual(4, run.HandsLeft);
        }

        [Test]
        public void ClearingABlind_PaysAndOpensTheShop()
        {
            var run = new LuckyRun(5);
            run.Arrange(score: 99);
            var money = run.Money;
            var outcome = run.Play(new[] { 0 });
            Assert.IsTrue(outcome.Cleared);
            Assert.AreEqual(RunPhase.Shop, run.Phase);
            Assert.AreEqual(money + 3 + 3, run.Money, "the small blind pays 3 and each hand left 1");
            Assert.AreEqual(2, run.Offers.Count);
        }

        [Test]
        public void RunningOutOfHandsBelowTheTarget_EndsTheRun()
        {
            var run = new LuckyRun(5);
            run.Arrange(target: 1_000_000);
            for (var i = 0; i < 3; i++) run.Play(new[] { 0 });
            var last = run.Play(new[] { 0 });
            Assert.IsFalse(last.Cleared);
            Assert.AreEqual(RunPhase.Lost, run.Phase);
        }

        [Test]
        public void TheShop_SellsJokers_ForMoney_UpToFive()
        {
            var run = Shop(9);
            run.Arrange(money: 100);
            var offer = run.Offers[0];
            Assert.IsTrue(run.Buy(0));
            Assert.AreEqual(100 - LuckyRun.PriceOf(offer), run.Money);
            Assert.AreEqual(new[] { offer }, run.Jokers.ToArray());
            Assert.AreEqual(1, run.Offers.Count, "the bought one is gone");
            run.Arrange(jokers: new[] { JokerKind.PlainJoker, JokerKind.PlainJoker, JokerKind.PlainJoker, JokerKind.PlainJoker, JokerKind.PlainJoker });
            Assert.IsFalse(run.Buy(0), "the slots are full");
        }

        [Test]
        public void TheShop_RefusesWhatCannotBePaid_AndRerollsForMore()
        {
            var run = Shop(9);
            run.Arrange(money: 0);
            Assert.IsFalse(run.Buy(0));
            Assert.IsFalse(run.Reroll());
            run.Arrange(money: 20);
            Assert.AreEqual(3, run.RerollCost);
            Assert.IsTrue(run.Reroll());
            Assert.AreEqual(17, run.Money);
            Assert.AreEqual(4, run.RerollCost, "each reroll costs one more");
            Assert.AreEqual(2, run.Offers.Count);
        }

        [Test]
        public void ASoldJoker_ReturnsHalfItsPrice()
        {
            var run = Shop(9);
            run.Arrange(money: 0, jokers: new[] { JokerKind.DoubleDown });
            Assert.IsTrue(run.Sell(0));
            Assert.AreEqual(LuckyRun.PriceOf(JokerKind.DoubleDown) / 2, run.Money);
            Assert.AreEqual(0, run.Jokers.Count);
            Assert.IsFalse(run.Sell(0));
        }

        [Test]
        public void LeavingTheShop_StartsTheNextBlindWithAFreshDeck()
        {
            var run = Shop(9);
            run.NextBlind();
            Assert.AreEqual(RunPhase.Playing, run.Phase);
            Assert.AreEqual(1, run.BlindIndex);
            Assert.AreEqual(150, run.Target);
            Assert.AreEqual(0, run.Score);
            Assert.AreEqual(4, run.HandsLeft);
            Assert.AreEqual(3, run.DiscardsLeft);
            Assert.AreEqual(44, run.DeckLeft);
        }

        [Test]
        public void TheBossBlind_LeavesOneSuitWithoutChips_AndTheNextAnteStartsAfterIt()
        {
            var run = Shop(9);
            run.NextBlind();
            Assert.IsNull(run.Debuffed);
            run.Arrange(score: 10_000);
            run.Play(new[] { 0 });
            run.NextBlind();
            Assert.AreEqual(2, run.BlindIndex);
            Assert.AreEqual(LuckySuit.Spade, run.Debuffed, "the first ante's boss");
            run.Arrange(score: 10_000);
            run.Play(new[] { 0 });
            run.NextBlind();
            Assert.AreEqual(2, run.Ante);
            Assert.AreEqual(0, run.BlindIndex);
        }

        [Test]
        public void ClearingTheBossOfTheEighthAnte_WinsTheRun()
        {
            var run = new LuckyRun(2);
            run.Arrange(ante: 8, blind: 2, score: 1_000_000);
            var outcome = run.Play(new[] { 0 });
            Assert.IsTrue(outcome.Cleared);
            Assert.AreEqual(RunPhase.Won, run.Phase);
        }

        [Test]
        public void TheJokersHeld_ChangeWhatAHandScores()
        {
            var plain = new LuckyRun(4);
            var boosted = new LuckyRun(4);
            boosted.Arrange(jokers: new[] { JokerKind.ChipStack });
            Assert.Greater(boosted.Play(new[] { 0 }).Score.Total, plain.Play(new[] { 0 }).Score.Total);
        }

        // A run that has cleared the small blind.
        private static LuckyRun Shop(ulong seed)
        {
            var run = new LuckyRun(seed);
            run.Arrange(score: 1000);
            run.Play(new[] { 0 });
            Assert.AreEqual(RunPhase.Shop, run.Phase);
            return run;
        }
    }
}

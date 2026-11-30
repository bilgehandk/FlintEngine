using Game.Arcade;
using NUnit.Framework;

namespace Game.Tests
{
    public sealed class ArcadeRulesTests
    {
        [Test]
        public void New_StartsWithThreeLivesAndNothingElse()
        {
            var rules = ArcadeRules.New();
            Assert.AreEqual(ArcadeRules.StartLives, rules.Lives);
            Assert.AreEqual(0, rules.Score);
            Assert.AreEqual(0, rules.Coins);
            Assert.IsFalse(rules.Over);
            Assert.IsFalse(rules.Protected);
            Assert.IsFalse(rules.Dashing);
        }

        [Test]
        public void CollectCoin_ScoresAndAsksForASlimeEveryFifthTime()
        {
            var rules = ArcadeRules.New();
            for (var i = 1; i <= 12; i++)
                Assert.AreEqual(i % ArcadeRules.CoinsPerSlime == 0, rules.CollectCoin(), $"coin {i}");
            Assert.AreEqual(12, rules.Coins);
            Assert.AreEqual(12 * ArcadeRules.CoinPoints, rules.Score);
        }

        [Test]
        public void Hit_TakesALifeAndThenProtectsForAWhile()
        {
            var rules = ArcadeRules.New();
            Assert.IsTrue(rules.Hit());
            Assert.AreEqual(ArcadeRules.StartLives - 1, rules.Lives);
            Assert.IsTrue(rules.Protected);
            Assert.IsFalse(rules.Hit());
            rules.Tick(ArcadeRules.InvulnerableSeconds + 0.01f);
            Assert.IsFalse(rules.Protected);
            Assert.IsTrue(rules.Hit());
        }

        [Test]
        public void Hit_AfterTheLastLife_IsOverAndStaysAtZero()
        {
            var rules = ArcadeRules.New();
            for (var i = 0; i < ArcadeRules.StartLives; i++)
            {
                Assert.IsTrue(rules.Hit());
                rules.Tick(10);
            }

            Assert.IsTrue(rules.Over);
            Assert.IsFalse(rules.Hit());
            Assert.AreEqual(0, rules.Lives);
        }

        [Test]
        public void Dash_ProtectsBrieflyAndNeedsToCoolDown()
        {
            var rules = ArcadeRules.New();
            Assert.IsTrue(rules.TryDash());
            Assert.IsTrue(rules.Dashing);
            Assert.IsTrue(rules.Protected);
            Assert.IsFalse(rules.Hit());
            Assert.IsFalse(rules.TryDash());
            rules.Tick(ArcadeRules.DashSeconds + 0.01f);
            Assert.IsFalse(rules.Dashing);
            Assert.IsFalse(rules.TryDash(), "still cooling down");
            rules.Tick(ArcadeRules.DashCooldown);
            Assert.IsTrue(rules.TryDash());
        }
    }
}

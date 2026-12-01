using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class ShuffleTests
    {
        [Test]
        public void Shuffle_KeepsEveryItem_AndIsRepeatableForASeed()
        {
            var cards = new int[52];
            for (var i = 0; i < cards.Length; i++) cards[i] = i;
            var first = (int[])cards.Clone();
            new FlintRandom(7).Shuffle(first);
            var again = (int[])cards.Clone();
            new FlintRandom(7).Shuffle(again);
            CollectionAssert.AreEqual(first, again);
            CollectionAssert.AreEquivalent(cards, first);
            CollectionAssert.AreNotEqual(cards, first);
            var other = (int[])cards.Clone();
            new FlintRandom(8).Shuffle(other);
            CollectionAssert.AreNotEqual(first, other);
        }

        [Test]
        public void Shuffle_IsFair_EachItemLandsEverywhereAlmostEquallyOften()
        {
            var random = new FlintRandom(3);
            var seen = new int[4, 4];
            var items = new int[4];
            for (var round = 0; round < 40000; round++)
            {
                for (var i = 0; i < 4; i++) items[i] = i;
                random.Shuffle(items);
                for (var place = 0; place < 4; place++) seen[items[place], place]++;
            }

            foreach (var count in seen) Assert.That(count, Is.InRange(9500, 10500));
        }

        [Test]
        public void Shuffle_OfNothingOrOne_DoesNothing_AndAllocatesNothing()
        {
            var random = new FlintRandom(1);
            random.Shuffle(new int[0]);
            var one = new[] { 5 };
            random.Shuffle(one);
            Assert.AreEqual(5, one[0]);
            var cards = new int[52];
            AllocAssert.Zero(() => random.Shuffle(cards));
        }
    }

    public sealed class FixedTimestepTests
    {
        [Test]
        public void FixedTimestep_ZeroDelta_RunsNothing()
        {
            var time = new FixedTimestep(60);
            Assert.AreEqual(0, time.Advance(0));
            Assert.AreEqual(0f, time.Alpha);
            Assert.AreEqual(1.0 / 60, time.Step, 1e-12);
        }

        [Test]
        public void FixedTimestep_ExactFrames_RunExactlyOneStepEach()
        {
            var time = new FixedTimestep(60);
            for (var i = 0; i < 100000; i++) Assert.AreEqual(1, time.Advance(1.0 / 60), $"frame {i}");
            Assert.AreEqual(100000, time.Tick);
            Assert.AreEqual(0f, time.Alpha, 1e-4f);
        }

        [Test]
        public void FixedTimestep_PartialFrames_Accumulate()
        {
            var time = new FixedTimestep(10);
            Assert.AreEqual(0, time.Advance(0.04));
            Assert.AreEqual(0.4f, time.Alpha, 1e-5f);
            Assert.AreEqual(0, time.Advance(0.04));
            Assert.AreEqual(1, time.Advance(0.04));
            Assert.AreEqual(0.2f, time.Alpha, 1e-5f);
        }

        [Test]
        public void FixedTimestep_HugeDelta_IsCappedAndDropped()
        {
            var time = new FixedTimestep(10, 5);
            Assert.AreEqual(5, time.Advance(100.05));
            Assert.AreEqual(99.5, time.DroppedTime, 1e-6);
            Assert.AreEqual(0.5f, time.Alpha, 1e-4f);
            Assert.AreEqual(0, time.Advance(0));
        }

        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NaN)]
        [TestCase(-1.0)]
        public void FixedTimestep_InvalidDelta_CountsAsZero(double delta)
        {
            var time = new FixedTimestep(60);
            Assert.AreEqual(0, time.Advance(delta));
            Assert.AreEqual(1, time.Advance(1.0 / 60));
        }

        [Test]
        public void FixedTimestep_AlphaStaysInRange_ForRandomDeltas([Values(1, 2, 3)] int seed)
        {
            var random = new Random(seed);
            var time = new FixedTimestep(60, 4);
            var total = 0.0;
            for (var i = 0; i < 50000; i++)
            {
                var delta = random.NextDouble() * 0.1;
                total += delta;
                var steps = time.Advance(delta);
                Assert.That(steps, Is.InRange(0, 4), $"seed {seed} frame {i}");
                Assert.That(time.Alpha, Is.InRange(0f, 0.999999f), $"seed {seed} frame {i}");
            }

            var accounted = time.Tick * time.Step + time.DroppedTime + time.Alpha * time.Step;
            Assert.AreEqual(total, accounted, 1e-4, $"seed {seed}: time is conserved");
        }

        [TestCase(0, 5)]
        [TestCase(60, 0)]
        public void FixedTimestep_Constructor_RejectsNonPositive(int rate, int max)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new FixedTimestep(rate, max));
        }

        [Test]
        public void FixedTimestep_Advance_DoesNotAllocate()
        {
            var time = new FixedTimestep(60);
            Action action = () => { time.Advance(0.02); var _ = time.Alpha; };
            AllocAssert.Zero(action);
        }
    }

    public sealed class FlintRandomTests
    {
        [Test]
        public void Random_MatchesPcg32ReferenceVector()
        {
            // First outputs of pcg32-demo from the reference C implementation (seed 42, stream 54).
            var random = new FlintRandom(42, 54);
            foreach (var expected in new[] { 0xa15c02b7u, 0x7b47f409u, 0xba1d3330u, 0x83d2f293u, 0xbfa4784bu, 0xcbed606eu })
                Assert.AreEqual(expected, random.NextUInt());
        }

        [Test]
        public void Random_Copy_ForksTheSequence()
        {
            var a = new FlintRandom(7);
            a.NextUInt();
            var b = a;
            Assert.AreEqual(a.NextUInt(), b.NextUInt());
        }

        [Test]
        public void Random_NextInt_CoversRangeEvenly()
        {
            var random = new FlintRandom(1);
            var counts = new int[7];
            for (var i = 0; i < 70000; i++) counts[random.NextInt(-3, 4) + 3]++;
            foreach (var c in counts) Assert.That(c, Is.InRange(9500, 10500));
        }

        [Test]
        public void Random_NextInt_Boundaries()
        {
            var random = new FlintRandom(3);
            Assert.AreEqual(5, random.NextInt(5, 6));
            for (var i = 0; i < 1000; i++) Assert.Less(random.NextInt(int.MinValue, int.MaxValue), int.MaxValue);
            Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(2, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(3, 2));
        }

        [Test]
        public void Random_NextFloat_StaysInHalfOpenRange()
        {
            var random = new FlintRandom(9);
            for (var i = 0; i < 100000; i++)
            {
                var unit = random.NextFloat();
                Assert.IsTrue(unit >= 0f && unit < 1f);
                var ranged = random.NextFloat(-2f, 2f);
                Assert.IsTrue(ranged >= -2f && ranged < 2f);
            }
        }
    }
}

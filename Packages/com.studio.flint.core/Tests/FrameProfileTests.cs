using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    // The last frames' timings and counters, kept in a ring.
    public sealed class FrameProfileTests
    {
        private static FrameSample Sample(float total, int entities = 0) =>
            new FrameSample { Input = total / 8, Step = total / 2, Render = total / 4, Total = total, Steps = 1, Entities = entities };

        [Test]
        public void TheOldestFrameIsFirst_AndOldOnesFallOut()
        {
            var profile = new FrameProfile(3);
            Assert.AreEqual(0, profile.Count);
            Assert.AreEqual(0, profile.Last.Total);
            for (var i = 1; i <= 5; i++) profile.Add(Sample(i));

            Assert.AreEqual(3, profile.Capacity);
            Assert.AreEqual(3, profile.Count);
            Assert.AreEqual(3, profile[0].Total);
            Assert.AreEqual(5, profile[2].Total);
            Assert.AreEqual(5, profile.Last.Total);
            Assert.Throws<ArgumentOutOfRangeException>(() => { var _ = profile[3]; });
            Assert.Throws<ArgumentOutOfRangeException>(() => { var _ = profile[-1]; });
            profile.Clear();
            Assert.AreEqual(0, profile.Count);
            Assert.Throws<ArgumentOutOfRangeException>(() => new FrameProfile(0));
        }

        [Test]
        public void TheAverageAndTheWorst_AreTakenFieldByField()
        {
            var profile = new FrameProfile(8);
            Assert.AreEqual(0, profile.Average().Total);
            Assert.AreEqual(0, profile.Worst().Total);
            profile.Add(new FrameSample { Step = 6, Draw = 1, Audio = 0.5f, Total = 8, Steps = 3, Entities = 10, Quads = 4, Batches = 2 });
            profile.Add(new FrameSample { Step = 2, Draw = 3, Audio = 1.5f, Total = 6, Steps = 1, Entities = 20, Quads = 2, Batches = 1 });

            var average = profile.Average();
            var worst = profile.Worst();

            Assert.AreEqual((4f, 2f, 1f, 7f), (average.Step, average.Draw, average.Audio, average.Total));
            Assert.AreEqual((2, 15, 3, 1), (average.Steps, average.Entities, average.Quads, average.Batches), "counts are rounded down");
            Assert.AreEqual((6f, 3f, 1.5f, 8f), (worst.Step, worst.Draw, worst.Audio, worst.Total));
            Assert.AreEqual((3, 20, 4, 2), (worst.Steps, worst.Entities, worst.Quads, worst.Batches));
        }

        [Test]
        public void KeepingAndReadingFrames_DoesNotAllocate()
        {
            var profile = new FrameProfile(32);
            var total = 0f;
            Action frame = () =>
            {
                profile.Add(Sample(2, 5));
                total += profile.Average().Total + profile.Worst().Input + profile.Last.Render;
            };

            AllocAssert.Zero(frame);

            Assert.Greater(total, 0);
        }
    }
}

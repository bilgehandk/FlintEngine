using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class HapticTests
    {
        [Test]
        public void TheStrongestWishOfAFrameWins_AndIsHandedOutOnce()
        {
            var queue = new HapticQueue();
            queue.Play(Haptic.Light);
            queue.Play(Haptic.Heavy);
            queue.Play(Haptic.Medium);
            Assert.AreEqual(Haptic.Heavy, queue.Take(1));
            Assert.AreEqual(Haptic.None, queue.Take(2));
        }

        [Test]
        public void BuzzesCloseTogether_AreDropped_UnlessStronger()
        {
            var queue = new HapticQueue { MinInterval = 0.2f };
            queue.Play(Haptic.Medium);
            Assert.AreEqual(Haptic.Medium, queue.Take(1));
            queue.Play(Haptic.Medium);
            Assert.AreEqual(Haptic.None, queue.Take(1.1));
            queue.Play(Haptic.Heavy);
            Assert.AreEqual(Haptic.Heavy, queue.Take(1.15));
            queue.Play(Haptic.Light);
            Assert.AreEqual(Haptic.Light, queue.Take(1.5));
        }

        [Test]
        public void SwitchedOff_NothingIsHandedOut()
        {
            var queue = new HapticQueue { Enabled = false };
            queue.Play(Haptic.Heavy);
            Assert.AreEqual(Haptic.None, queue.Take(1));
            queue.Enabled = true;
            Assert.AreEqual(Haptic.None, queue.Take(2), "wishes made while off are forgotten");
        }

        [Test]
        public void Haptics_AllocateNothing()
        {
            var queue = new HapticQueue();
            var time = 0.0;
            AllocAssert.Zero(() =>
            {
                queue.Play(Haptic.Light);
                queue.Take(time += 1);
            }, 200);
        }
    }
}

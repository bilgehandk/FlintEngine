using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    public sealed class HostLoopTests
    {
        private sealed class CountingApp : IFlintApp
        {
            public int Initialized, Steps, Renders;
            public float LastDelta, LastAlpha;
            public void Initialize(World world) => Initialized++;
            public void FixedStep(World world, float deltaTime) { Steps++; LastDelta = deltaTime; }
            public void Render(World world, float alpha) { Renders++; LastAlpha = alpha; }
        }

        [Test]
        public void HostLoop_Frame_RunsFixedStepsThenRendersOnce()
        {
            var app = new CountingApp();
            using var loop = new HostLoop(app, 16);
            Assert.AreEqual(2, loop.Frame(2.5 / 60));
            Assert.AreEqual(1, app.Initialized);
            Assert.AreEqual(2, app.Steps);
            Assert.AreEqual(1, app.Renders);
            Assert.AreEqual(1f / 60, app.LastDelta, 1e-6f);
            Assert.AreEqual(0.5f, app.LastAlpha, 1e-4f);
            Assert.AreEqual(2, loop.Tick);
        }

        [Test]
        public void HostLoop_Constructor_RejectsNullApp()
        {
            Assert.Throws<ArgumentNullException>(() => new HostLoop(null, 16));
        }

        [Test]
        public void HostLoop_Frame_DoesNotAllocate()
        {
            using var loop = new HostLoop(new CountingApp(), 16);
            Action frame = () => loop.Frame(1.0 / 60);
            AllocAssert.Zero(frame);
        }

        [Test]
        public void HostLoop_Constructor_PropagatesInitializeFailure()
        {
            Assert.Throws<InvalidOperationException>(() => new HostLoop(new FailingApp(), 16));
        }

        private sealed class FailingApp : IFlintApp
        {
            public void Initialize(World world) => throw new InvalidOperationException("boom");
            public void FixedStep(World world, float deltaTime) { }
            public void Render(World world, float alpha) { }
        }
    }
}

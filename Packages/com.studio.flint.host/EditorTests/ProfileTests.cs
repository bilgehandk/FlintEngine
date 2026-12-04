using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    // The loop measures its own frames when asked to, and a debugger can slow it down or speed it up.
    public sealed class ProfileTests
    {
        private sealed class Busy : IFlintApp
        {
            public int Steps;
            public float ScaleSeen;

            public void Initialize(World world)
            {
                world.CreateEntity();
                world.CreateEntity();
            }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                Steps++;
                Spin(0.2);
            }

            public void Render(World world, RenderFrame frame)
            {
                ScaleSeen = frame.TimeScale;
                Spin(0.1);
            }

            private static void Spin(double milliseconds)
            {
                var end = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(milliseconds / 1000 * System.Diagnostics.Stopwatch.Frequency);
                while (System.Diagnostics.Stopwatch.GetTimestamp() < end) { }
            }
        }

        [Test]
        public void AFrame_IsMeasuredInItsParts()
        {
            var app = new Busy();
            using var loop = new HostLoop(app, 8);
            loop.Frame(1.0 / 60);
            Assert.IsNull(loop.Profile, "nothing is measured unless asked for");
            loop.Profile = new FrameProfile(4);

            loop.Frame(2.0 / 60);

            Assert.AreEqual(1, loop.Profile.Count);
            var sample = loop.Profile.Last;
            Assert.AreEqual(2, sample.Steps);
            Assert.AreEqual(2, sample.Entities);
            Assert.AreEqual(0, sample.Quads);
            Assert.AreEqual(0, sample.Batches);
            Assert.GreaterOrEqual(sample.Step, 0.39f);
            Assert.GreaterOrEqual(sample.Render, 0.09f);
            Assert.AreEqual(0, sample.Draw, "nothing draws");
            Assert.GreaterOrEqual(sample.Total, sample.Input + sample.Step + sample.Render + sample.Audio + sample.Draw - 0.001f);
        }

        [Test]
        public void Speed_ScalesTheSimulation_WithoutTheGameKnowing()
        {
            var app = new Busy();
            using var loop = new HostLoop(app, 8);
            Assert.AreEqual(1, loop.Speed);

            loop.Speed = 0.5f;
            for (var i = 0; i < 60; i++) loop.Frame(1.0 / 60);
            Assert.AreEqual(30, app.Steps, 1);
            Assert.AreEqual(1, app.ScaleSeen, "the game's own time scale is its own");

            loop.Speed = 2;
            app.Steps = 0;
            for (var i = 0; i < 30; i++) loop.Frame(1.0 / 60);
            Assert.AreEqual(60, app.Steps, 1);

            loop.Speed = -1;
            Assert.AreEqual(0, loop.Speed);
            loop.Speed = float.NaN;
            Assert.AreEqual(0, loop.Speed);
            loop.Speed = 1000;
            Assert.AreEqual(HostLoop.MaxSpeed, loop.Speed);
        }

        [Test]
        public void MeasuredFrames_DoNotAllocate()
        {
            using var loop = new HostLoop(new Busy(), 8) { Profile = new FrameProfile(16) };
            Action frame = () => loop.Frame(1.0 / 60);

            AllocAssert.Zero(frame);

            Assert.AreEqual(16, loop.Profile.Count);
        }
    }
}

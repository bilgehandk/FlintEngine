using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    public sealed class RewindTests
    {
        // Walks while Right is held, counts presses in steps and in the interface, and saves the count of the steps.
        private sealed class Walker : IFlintApp, ILoadingApp, IDisposable
        {
            private readonly ISaveStore save;
            private int waiting;
            public int Walked, Taps, GuiTaps, Disposed;
            public float Seen;

            public Walker(ISaveStore save, int loadSteps)
            {
                this.save = save;
                waiting = loadSteps;
            }

            public bool IsLoaded => waiting == 0;

            public void Initialize(World world) { }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                if (waiting > 0)
                {
                    if (--waiting == 0) Taps = save.Read("taps");
                    return;
                }

                if (input.IsHeld(InputButton.Right)) Walked++;
                if (input.WasPressed(InputButton.Primary)) save.Write("taps", ++Taps);
            }

            public void Render(World world, RenderFrame frame)
            {
                if (!IsLoaded) return;
                Seen += frame.DeltaTime;
                if (frame.Input.WasPressed(InputButton.Up)) GuiTaps++;
            }

            public void Dispose() => Disposed++;
        }

        private sealed class Script : IInputSource
        {
            private FlintRandom random = new FlintRandom(5);

            public void Poll(ref RawInput input)
            {
                ulong held = 0;
                if (random.NextInt(0, 3) > 0) held |= RawInput.Bit(InputButton.Right);
                if (random.NextInt(0, 4) == 0) held |= RawInput.Bit(InputButton.Primary);
                if (random.NextInt(0, 5) == 0) held |= RawInput.Bit(InputButton.Up);
                input = new RawInput { Held = held, Pointer = 0.5f };
            }
        }

        private struct State
        {
            public int Walked, Taps, GuiTaps, Saved;
            public float Seen;
            public long Tick;
        }

        private readonly List<Walker> made = new List<Walker>();
        private MemorySaveStore store;

        [SetUp]
        public void SetUp()
        {
            made.Clear();
            store = new MemorySaveStore();
            store.Write("taps", 100);
        }

        private FlintRewind New(int frames = 600, IInputSource input = null) => new FlintRewind(save =>
        {
            // Content arrives later in the first run than when it is played again.
            var walker = new Walker(save, made.Count == 0 ? 3 : 1);
            made.Add(walker);
            return walker;
        }, store, new RewindSettings { Capacity = frames, EntityCapacity = 8, Input = input ?? new Script() });

        private Walker App(FlintRewind rewind) => (Walker)rewind.App;

        private State Read(FlintRewind rewind)
        {
            var app = App(rewind);
            return new State
            {
                Walked = app.Walked, Taps = app.Taps, GuiTaps = app.GuiTaps, Seen = app.Seen, Saved = store.Read("taps"),
                Tick = rewind.Loop.Tick,
            };
        }

        private static double Duration(int frame) => frame % 3 == 0 ? 1.0 / 30 : 1.0 / 90;

        private List<State> Play(FlintRewind rewind, int frames)
        {
            while (!App(rewind).IsLoaded) rewind.Frame(1.0 / 60);
            var states = new List<State> { Read(rewind) };
            for (var i = 0; i < frames; i++)
            {
                rewind.Frame(Duration(i));
                states.Add(Read(rewind));
            }

            return states;
        }

        [Test]
        public void Seek_GivesTheGameOfThatFrame()
        {
            using var rewind = New();
            var states = Play(rewind, 90);
            Assert.AreEqual(90, rewind.Count);
            Assert.Greater(states[40].Taps, 100);
            foreach (var frame in new[] { 40, 7, 0 })
            {
                rewind.Seek(frame);
                var now = Read(rewind);
                Assert.AreEqual(states[frame].Walked, now.Walked, $"walked at {frame}");
                Assert.AreEqual(states[frame].Taps, now.Taps, $"taps at {frame}");
                Assert.AreEqual(states[frame].GuiTaps, now.GuiTaps, $"interface at {frame}");
                Assert.AreEqual(states[frame].Seen, now.Seen, 1e-4f, $"time seen at {frame}");
                Assert.AreEqual(states[frame].Saved, now.Saved, $"saved at {frame}");
                Assert.AreEqual(frame, rewind.Count);
                // The next seek goes back further, into what is left of the history.
            }

            Assert.AreEqual(4, made.Count);
            Assert.AreEqual(1, made[0].Disposed);
            Assert.AreEqual(0, made[3].Disposed);
        }

        [Test]
        public void AfterSeeking_TheGameGoesOnAndIsRecordedAgain()
        {
            using var rewind = New();
            Play(rewind, 40);
            rewind.Seek(10);
            var before = Read(rewind);
            for (var i = 0; i < 20; i++) rewind.Frame(1.0 / 60);
            Assert.AreEqual(30, rewind.Count);
            var played = Read(rewind);
            Assert.Greater(played.Walked, before.Walked);
            Assert.AreEqual(played.Taps, played.Saved, "writes reach the real store again");
            rewind.Seek(30);
            Assert.AreEqual(played.Walked, Read(rewind).Walked);
        }

        [Test]
        public void TheHistoryEndsAtItsCapacity_AndSeekingStaysInsideIt()
        {
            using var rewind = New(frames: 20);
            Play(rewind, 30);
            Assert.AreEqual(20, rewind.Count);
            Assert.IsTrue(rewind.Full);
            Assert.Throws<ArgumentOutOfRangeException>(() => rewind.Seek(21));
            Assert.Throws<ArgumentOutOfRangeException>(() => rewind.Seek(-1));
            rewind.Seek(20);
            Assert.AreEqual(20, rewind.Count);
        }

        [Test]
        public void RecordingAFrame_DoesNotAllocate()
        {
            using var rewind = New(frames: 4000);
            Play(rewind, 10);
            AllocAssert.Zero(() => rewind.Frame(1.0 / 60));
        }

        [Test]
        public void LookingAtAStoppedGame_DoesNotAllocate()
        {
            using var rewind = New();
            Play(rewind, 10);
            rewind.Loop.Paused = true;
            rewind.Frame(1.0 / 60);
            AllocAssert.Zero(() => rewind.Frame(1.0 / 60));
        }

        [Test]
        public void Paused_RunsNoStepsUntilOneIsAskedFor()
        {
            using var rewind = New();
            Play(rewind, 5);
            var loop = rewind.Loop;
            loop.Paused = true;
            var before = Read(rewind);
            for (var i = 0; i < 10; i++) Assert.AreEqual(0, loop.Frame(0.1));
            Assert.AreEqual(before.Walked, Read(rewind).Walked);
            Assert.AreEqual(before.GuiTaps, Read(rewind).GuiTaps, "the interface hears nothing while stopped");
            loop.StepOnce();
            Assert.AreEqual(1, loop.Frame(0.1));
            Assert.AreEqual(0, loop.Frame(0.1));
            Assert.AreEqual(before.Tick + 1, loop.Tick);
            loop.Paused = false;
            Assert.Greater(loop.Frame(0.1), 0);
        }

        [Test]
        public void WaitingWhileStopped_DoesNotUseUpTheHistory()
        {
            using var rewind = New();
            Play(rewind, 5);
            var before = rewind.Count;
            rewind.Loop.Paused = true;
            for (var i = 0; i < 100; i++) rewind.Frame(1.0 / 60);
            Assert.AreEqual(before + 1, rewind.Count);
            rewind.Loop.Paused = false;
            Play(rewind, 20);
            var played = Read(rewind);
            rewind.Seek(rewind.Count);
            Assert.AreEqual(played.Tick, rewind.Loop.Tick);
            Assert.AreEqual(played.Walked, Read(rewind).Walked);
            Assert.AreEqual(played.Taps, Read(rewind).Taps);
        }

        [Test]
        public void StoppedFrames_ArePartOfTheHistory()
        {
            using var rewind = New();
            Play(rewind, 5);
            rewind.Loop.Paused = true;
            rewind.Frame(1.0 / 60);
            rewind.Loop.StepOnce();
            rewind.Frame(1.0 / 60);
            rewind.Loop.Paused = false;
            rewind.Frame(1.0 / 60);
            var played = Read(rewind);
            rewind.Seek(rewind.Count);
            Assert.AreEqual(played.Tick, rewind.Loop.Tick);
            Assert.AreEqual(played.Walked, Read(rewind).Walked);
        }
    }
}

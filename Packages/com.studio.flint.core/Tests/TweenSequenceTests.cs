using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class TweenSequenceTests
    {
        private World world;
        private ComponentStore<Position2D> positions;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Tween2D> tweens;
        private ComponentStore<TweenSequence2D> playing;
        private TweenSequences sequences;

        [SetUp]
        public void SetUp()
        {
            world = new World(8);
            positions = world.Register<Position2D>(8);
            sprites = world.Register<Sprite2D>(8);
            tweens = world.Register<Tween2D>(8);
            playing = world.Register<TweenSequence2D>(8);
            sequences = new TweenSequences();
        }

        [TearDown]
        public void TearDown()
        {
            sequences.Dispose();
            world.Dispose();
        }

        private Entity Play(SequenceId id)
        {
            var e = world.CreateEntity();
            positions.Add(e, default);
            sprites.Add(e, new Sprite2D { Scale = 1 });
            tweens.Add(e, default);
            playing.Add(e, TweenSequence2D.Play(id));
            return e;
        }

        private void Step(float seconds)
        {
            new TweenSequenceJob { Playing = playing.View(), Tweens = tweens.View(), Sequences = sequences.View() }.Run();
            new TweenJob { Tweens = tweens.View(), Positions = positions.View(), Sprites = sprites.View(), DeltaTime = seconds }.Run();
        }

        private static readonly Tween2D Right = Tween2D.Move(0, new float2(4, 0), 1);
        private static readonly Tween2D Grow = Tween2D.Scale(1, 3, 1);

        [Test]
        public void Steps_PlayOneAfterTheOther()
        {
            var e = Play(sequences.Add(new[] { Right, Tween2D.Wait(1), Grow }));
            Step(0.5f);
            Assert.AreEqual(2, positions.Get(e).Value.x, 1e-5f);
            Assert.AreEqual(1, sprites.Get(e).Scale.x);
            Step(0.5f);
            Assert.AreEqual(4, positions.Get(e).Value.x, 1e-5f);
            Step(0.5f);
            Step(0.5f);
            Assert.AreEqual(4, positions.Get(e).Value.x, 1e-5f, "waiting changes nothing");
            Assert.AreEqual(1, sprites.Get(e).Scale.x);
            Step(0.5f);
            Assert.AreEqual(2, sprites.Get(e).Scale.x, 1e-5f);
            Assert.IsFalse(playing.Get(e).Finished);
            Step(0.5f);
            Step(0.1f);
            Assert.IsTrue(playing.Get(e).Finished);
            Assert.AreEqual(3, sprites.Get(e).Scale.x, 1e-5f);
            Step(5);
            Assert.AreEqual(4, positions.Get(e).Value.x, 1e-5f);
        }

        // Steps of 0.07 s at 60 steps a second: a step does not end on a step boundary, and what it overshoots belongs to
        // the next one. Three steps last 0.21 s, not three times five ticks.
        [Test]
        public void TheTimeAStepOvershoots_IsGivenToTheNext()
        {
            var e = Play(sequences.Add(new[]
            {
                Tween2D.Move(0, new float2(1, 0), 0.07f), Tween2D.Move(new float2(1, 0), new float2(2, 0), 0.07f),
                Tween2D.Move(new float2(2, 0), new float2(3, 0), 0.07f),
            }));
            var ticks = 0;
            while (!playing.Get(e).Finished && ticks < 100)
            {
                Step(1f / 60);
                ticks++;
            }

            Assert.LessOrEqual(ticks, 14, "0.21 s is 12.6 ticks, plus the tick that notices the end");
            Assert.AreEqual(3, positions.Get(e).Value.x, 1e-5f);
        }

        [Test]
        public void ALoopingSequence_StartsOver()
        {
            var e = Play(sequences.Add(new[] { Right, Tween2D.Move(new float2(4, 0), 0, 1) }, loop: true));
            for (var i = 0; i < 5; i++) Step(1);
            Assert.AreEqual(4, positions.Get(e).Value.x, 1e-5f, "the fifth step is a first one");
            Assert.IsFalse(playing.Get(e).Finished);
        }

        [Test]
        public void WithoutASequenceOrATween_NothingHappens()
        {
            var e = Play(default);
            Step(1);
            Assert.AreEqual(0, positions.Get(e).Value.x);
            var bare = world.CreateEntity();
            playing.Add(bare, TweenSequence2D.Play(sequences.Add(new[] { Right })));
            Step(1);
            Assert.IsFalse(playing.Get(bare).Finished);
        }

        [Test]
        public void Sequences_NeedStepsThatEnd()
        {
            Assert.Throws<ArgumentNullException>(() => sequences.Add(null));
            Assert.Throws<ArgumentException>(() => sequences.Add(new Tween2D[0]));
            var looping = Right;
            looping.Mode = TweenMode.Loop;
            Assert.Throws<ArgumentException>(() => sequences.Add(new[] { looping }));
            Assert.Throws<ArgumentException>(() => sequences.Add(new[] { Tween2D.Wait(0) }));
            Assert.Throws<ArgumentException>(() => sequences.Add(new[] { Tween2D.Wait(float.NaN) }));
            var disposed = new TweenSequences();
            disposed.Dispose();
            disposed.Dispose();
            Assert.Throws<ObjectDisposedException>(() => disposed.Add(new[] { Right }));
            Assert.Throws<ObjectDisposedException>(() => disposed.View());
        }

        [Test]
        public void Playing_AllocatesNothing()
        {
            Play(sequences.Add(new[] { Right, Grow }, loop: true));
            AllocAssert.Zero(() => Step(0.3f));
        }
    }
}

using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class AnimationTests
    {
        private SpriteTable sprites;
        private AnimationTable clips;
        private SpriteId a, b, c;

        [SetUp]
        public void SetUp()
        {
            sprites = new SpriteTable(4);
            a = sprites.Add(default);
            b = sprites.Add(default);
            c = sprites.Add(default);
            clips = new AnimationTable(2);
        }

        [TearDown]
        public void TearDown()
        {
            clips.Dispose();
            sprites.Dispose();
        }

        // a for 0.1 s, b for 0.2 s, c for 0.1 s.
        private AnimationId Clip(bool loop) => clips.Add(new[]
        {
            new AnimationFrame(a, 0.1f), new AnimationFrame(b, 0.2f), new AnimationFrame(c, 0.1f),
        }, loop);

        private SpriteId Sample(AnimationId clip, float time)
        {
            Assert.IsTrue(clips.View().TrySample(clip, time, out var sprite));
            return sprite;
        }

        [Test]
        public void Sample_PicksTheFrameThatContainsTheTime()
        {
            var clip = Clip(false);
            Assert.AreEqual(0.4f, clips.Length(clip), 1e-6f);
            Assert.AreEqual(a, Sample(clip, 0));
            Assert.AreEqual(a, Sample(clip, 0.099f));
            Assert.AreEqual(b, Sample(clip, 0.101f));
            Assert.AreEqual(b, Sample(clip, 0.299f));
            Assert.AreEqual(c, Sample(clip, 0.301f));
            Assert.AreEqual(c, Sample(clip, 0.4f), "the end shows the last frame");
            Assert.AreEqual(c, Sample(clip, 99));
            Assert.AreEqual(a, Sample(clip, -1));
        }

        [Test]
        public void Sample_ExactFrameBoundary_StartsTheNextFrame()
        {
            var clip = clips.Add(new[] { new AnimationFrame(a, 0.25f), new AnimationFrame(b, 0.25f) }, false);
            Assert.AreEqual(b, Sample(clip, 0.25f));
        }

        [Test]
        public void Sample_MatchesALinearSearch_ForManyFrames()
        {
            var random = new FlintRandom(31);
            var frames = new AnimationFrame[137];
            var ids = new[] { a, b, c };
            for (var i = 0; i < frames.Length; i++) frames[i] = new AnimationFrame(ids[random.NextInt(0, 3)], random.NextFloat(0.01f, 0.2f));
            var clip = clips.Add(frames, true);
            for (var n = 0; n < 2000; n++)
            {
                var time = random.NextFloat(0, clips.Length(clip));
                var end = 0f;
                var expected = frames[frames.Length - 1].Sprite;
                foreach (var frame in frames)
                {
                    end += frame.Duration;
                    if (time >= end) continue;
                    expected = frame.Sprite;
                    break;
                }

                Assert.AreEqual(expected, Sample(clip, time), $"time {time}");
            }
        }

        [Test]
        public void Sample_UnknownClip_IsFalse()
        {
            Assert.IsFalse(clips.View().TrySample(default, 0, out _));
            var clip = Clip(false);
            using var empty = new AnimationTable(1);
            Assert.IsFalse(empty.View().TrySample(clip, 0, out _));
        }

        [Test]
        public void Add_RejectsClipsWithoutUsableFrames()
        {
            Assert.Throws<ArgumentNullException>(() => clips.Add(null, true));
            Assert.Throws<ArgumentException>(() => clips.Add(new AnimationFrame[0], true));
            foreach (var bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentException>(() => clips.Add(new[] { new AnimationFrame(a, bad) }, true), $"duration {bad}");
            Assert.Throws<ArgumentException>(() => clips.Add(new[] { new AnimationFrame(default, 1) }, true));
            Assert.AreEqual(0, clips.Count);
            Assert.Throws<ArgumentException>(() => clips.Length(default));
        }

        [Test]
        public void Disposed_Throws_AndDisposingTwiceIsFine()
        {
            var table = new AnimationTable(1);
            table.Dispose();
            table.Dispose();
            Assert.Throws<ObjectDisposedException>(() => table.Add(new[] { new AnimationFrame(a, 1) }, true));
            Assert.Throws<ObjectDisposedException>(() => table.View());
        }

        private static World World(out ComponentStore<SpriteAnimation2D> animations, out ComponentStore<Sprite2D> drawn)
        {
            var world = new World(8);
            animations = world.Register<SpriteAnimation2D>(8);
            drawn = world.Register<Sprite2D>(8);
            return world;
        }

        private void Step(ComponentStore<SpriteAnimation2D> animations, ComponentStore<Sprite2D> drawn, float delta) =>
            new AnimateSpritesJob { Animations = animations.View(), Sprites = drawn.View(), Clips = clips.View(), DeltaTime = delta }.Run();

        [Test]
        public void Job_LoopingClip_WrapsItsTimeAndSetsTheSprite()
        {
            using var world = World(out var animations, out var drawn);
            var e = world.CreateEntity();
            animations.Add(e, SpriteAnimation2D.Play(Clip(true)));
            drawn.Add(e, default);
            Step(animations, drawn, 0.15f);
            Assert.AreEqual(b, drawn.Get(e).Sprite);
            Step(animations, drawn, 0.3f);
            Assert.AreEqual(0.05f, animations.Get(e).Time, 1e-5f);
            Assert.AreEqual(a, drawn.Get(e).Sprite);
            Step(animations, drawn, 40.05f);
            Assert.AreEqual(0.1f, animations.Get(e).Time, 1e-4f, "many loops in one step");
            Assert.IsFalse(animations.Get(e).Finished);
        }

        [Test]
        public void Job_OneShotClip_StopsOnTheLastFrameAndReportsIt()
        {
            using var world = World(out var animations, out var drawn);
            var e = world.CreateEntity();
            animations.Add(e, SpriteAnimation2D.Play(Clip(false)));
            drawn.Add(e, default);
            Step(animations, drawn, 0.35f);
            Assert.IsFalse(animations.Get(e).Finished);
            Step(animations, drawn, 1);
            Assert.AreEqual(0.4f, animations.Get(e).Time, 1e-6f);
            Assert.IsTrue(animations.Get(e).Finished);
            Assert.AreEqual(c, drawn.Get(e).Sprite);

            animations.Get(e).Time = 0;
            Step(animations, drawn, 0);
            Assert.IsFalse(animations.Get(e).Finished, "restarting clears the flag");
            Assert.AreEqual(a, drawn.Get(e).Sprite);
        }

        [Test]
        public void Job_NegativeSpeed_PlaysBackwards()
        {
            using var world = World(out var animations, out var drawn);
            var once = world.CreateEntity();
            var backwards = SpriteAnimation2D.Play(Clip(false), -2);
            backwards.Time = 0.4f;
            animations.Add(once, backwards);
            drawn.Add(once, default);
            var looping = world.CreateEntity();
            animations.Add(looping, SpriteAnimation2D.Play(Clip(true), -1));
            drawn.Add(looping, default);

            Step(animations, drawn, 0.1f);
            Assert.AreEqual(b, drawn.Get(once).Sprite);
            Assert.AreEqual(0.3f, animations.Get(looping).Time, 1e-5f);
            Step(animations, drawn, 1);
            Assert.AreEqual(0, animations.Get(once).Time);
            Assert.IsTrue(animations.Get(once).Finished);
            Assert.AreEqual(a, drawn.Get(once).Sprite);
        }

        [Test]
        public void Job_SpeedZero_Holds_AndNonFiniteValuesRestart()
        {
            using var world = World(out var animations, out var drawn);
            var e = world.CreateEntity();
            animations.Add(e, SpriteAnimation2D.Play(Clip(true), 0));
            drawn.Add(e, default);
            animations.Get(e).Time = 0.15f;
            Step(animations, drawn, 5);
            Assert.AreEqual(0.15f, animations.Get(e).Time);
            animations.Get(e).Speed = float.NaN;
            Step(animations, drawn, 0.1f);
            Assert.AreEqual(0, animations.Get(e).Time);
            Assert.AreEqual(a, drawn.Get(e).Sprite);
        }

        [Test]
        public void Job_SkipsUnknownClips_AndAnimatesWithoutASprite()
        {
            using var world = World(out var animations, out var drawn);
            var unknown = world.CreateEntity();
            animations.Add(unknown, default);
            drawn.Add(unknown, new Sprite2D { Sprite = c });
            var invisible = world.CreateEntity();
            animations.Add(invisible, SpriteAnimation2D.Play(Clip(true)));
            Step(animations, drawn, 0.2f);
            Assert.AreEqual(c, drawn.Get(unknown).Sprite);
            Assert.AreEqual(0, animations.Get(unknown).Time);
            Assert.AreEqual(0.2f, animations.Get(invisible).Time, 1e-6f);
        }

        [Test]
        public void Job_DoesNotAllocate()
        {
            using var world = World(out var animations, out var drawn);
            var clip = Clip(true);
            for (var i = 0; i < 8; i++)
            {
                var e = world.CreateEntity();
                animations.Add(e, SpriteAnimation2D.Play(clip));
                drawn.Add(e, default);
            }

            Action step = () => Step(animations, drawn, 0.016f);
            AllocAssert.Zero(step);
        }

        private struct Animated
        {
            public AnimationId Clip;
        }

        [Test]
        public void Schema_RefusesAnimationHandles_BecauseContentCannotResolveThemYet()
        {
            Assert.Throws<ArgumentException>(() => new ComponentSchema().Add<SpriteAnimation2D>("a"));
            Assert.Throws<ArgumentException>(() => new ComponentSchema().Add<Animated>("b"));
        }
    }
}

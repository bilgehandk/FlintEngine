using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class TweenGestureTests
    {
        [TestCase(Ease.Linear, 0.25f, 0.25f)]
        [TestCase(Ease.QuadIn, 0.5f, 0.25f)]
        [TestCase(Ease.QuadOut, 0.5f, 0.75f)]
        [TestCase(Ease.QuadInOut, 0.25f, 0.125f)]
        [TestCase(Ease.QuadInOut, 0.75f, 0.875f)]
        [TestCase(Ease.CubicOut, 0.5f, 0.875f)]
        [TestCase(Ease.SineInOut, 0.5f, 0.5f)]
        [TestCase(Ease.BackOut, 0.5f, 1.0876975f)]
        public void Easing_HasTheKnownValues(Ease ease, float t, float expected)
        {
            Assert.AreEqual(expected, Easing.Apply(ease, t), 1e-5f);
        }

        [Test]
        public void Easing_StartsAtZeroEndsAtOne_AndClamps([Values] Ease ease)
        {
            Assert.AreEqual(0, Easing.Apply(ease, 0), 1e-5f);
            Assert.AreEqual(1, Easing.Apply(ease, 1), 1e-5f);
            Assert.AreEqual(0, Easing.Apply(ease, -3), 1e-5f);
            Assert.AreEqual(1, Easing.Apply(ease, 3), 1e-5f);
            Assert.AreEqual(0, Easing.Apply(ease, float.NaN), 1e-5f);
        }

        private static World World(out ComponentStore<Tween2D> tweens, out ComponentStore<Position2D> positions, out ComponentStore<Sprite2D> sprites)
        {
            var world = new World(8);
            tweens = world.Register<Tween2D>(8);
            positions = world.Register<Position2D>(8);
            sprites = world.Register<Sprite2D>(8);
            return world;
        }

        private static void Step(ComponentStore<Tween2D> tweens, ComponentStore<Position2D> positions, ComponentStore<Sprite2D> sprites, float dt) =>
            new TweenJob { Tweens = tweens.View(), Positions = positions.View(), Sprites = sprites.View(), DeltaTime = dt }.Run();

        [Test]
        public void Job_MovesAPositionOnceAndStops()
        {
            using var world = World(out var tweens, out var positions, out var sprites);
            var e = world.CreateEntity();
            positions.Add(e, default);
            tweens.Add(e, Tween2D.Move(new float2(0, 0), new float2(10, 20), 2));
            Step(tweens, positions, sprites, 0.5f);
            Assert.AreEqual(new float2(2.5f, 5), positions.Get(e).Value);
            Assert.IsFalse(tweens.Get(e).Finished);
            Step(tweens, positions, sprites, 5);
            Assert.AreEqual(new float2(10, 20), positions.Get(e).Value);
            Assert.IsTrue(tweens.Get(e).Finished);
        }

        [Test]
        public void Job_ScalesASprite_Looping_AndPingPong()
        {
            using var world = World(out var tweens, out var positions, out var sprites);
            var loop = world.CreateEntity();
            sprites.Add(loop, default);
            var pulse = Tween2D.Scale(1, 3, 1);
            pulse.Mode = TweenMode.Loop;
            tweens.Add(loop, pulse);
            var bounce = world.CreateEntity();
            positions.Add(bounce, default);
            var there = Tween2D.Move(0, new float2(4, 0), 1);
            there.Mode = TweenMode.PingPong;
            tweens.Add(bounce, there);

            Step(tweens, positions, sprites, 1.25f);
            Assert.AreEqual(new float2(1.5f), sprites.Get(loop).Scale);
            Assert.AreEqual(3, positions.Get(bounce).Value.x, 1e-5f, "on the way back");
            Step(tweens, positions, sprites, 1);
            Assert.AreEqual(1, positions.Get(bounce).Value.x, 1e-5f);
            Assert.IsFalse(tweens.Get(loop).Finished);
        }

        [Test]
        public void Job_AppliesTheEase_AndSurvivesBadValues()
        {
            using var world = World(out var tweens, out var positions, out var sprites);
            var e = world.CreateEntity();
            positions.Add(e, default);
            var eased = Tween2D.Move(0, new float2(1, 0), 1, Ease.QuadIn);
            tweens.Add(e, eased);
            Step(tweens, positions, sprites, 0.5f);
            Assert.AreEqual(0.25f, positions.Get(e).Value.x, 1e-6f);
            tweens.Get(e).Duration = 0;
            Step(tweens, positions, sprites, 0.1f);
            Assert.AreEqual(1, positions.Get(e).Value.x, "no duration means arrived");
            Assert.IsTrue(tweens.Get(e).Finished);
            tweens.Get(e).Time = float.NaN;
            tweens.Get(e).Duration = 1;
            Step(tweens, positions, sprites, 0.1f);
            Assert.AreEqual(0, positions.Get(e).Value.x);
        }

        [Test]
        public void Job_DoesNotAllocate_AndTargetsThatAreMissingAreSkipped()
        {
            using var world = World(out var tweens, out var positions, out var sprites);
            for (var i = 0; i < 8; i++)
                tweens.Add(world.CreateEntity(), i % 2 == 0 ? Tween2D.Move(0, 1, 1) : Tween2D.Scale(1, 2, 1));
            Action step = () => Step(tweens, positions, sprites, 0.01f);
            AllocAssert.Zero(step);
        }

        [Test]
        public void StandardSchema_LoadsTweensFromContent()
        {
            var schema = ComponentSchema.CreateStandard();
            using var world = new World(1);
            var tweens = world.Register<Tween2D>(1);
            var json = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [ { ""components"": { ""flint.tween"": { ""To"": [4, 0], ""Duration"": 2, ""Ease"": ""BackOut"", ""Mode"": ""PingPong"" } } } ] }";
            using var template = SceneAsset.Load(SceneJson.Compile(json, schema)).Bind(world, schema);
            var tween = tweens.Get(template.Instantiate()[0]);
            Assert.AreEqual(new float2(4, 0), tween.To);
            Assert.AreEqual(Ease.BackOut, tween.Ease);
            Assert.AreEqual(TweenMode.PingPong, tween.Mode);
            Assert.AreEqual(TweenTarget.Position, tween.Target);
        }

        // Pointer positions are in screen heights: aspect 2 means the screen is two heights wide.
        private static InputState Touch(float x, float y, bool down = false, bool held = false, bool up = false)
        {
            var input = new InputState { Pointer = new float2(x / 2, y) };
            var bit = RawInput.Bit(InputButton.Pointer);
            if (down) input.Pressed = bit;
            if (down || held) input.Held = bit;
            if (up)
            {
                input.Released = bit;
                input.Held = 0;
            }

            return input;
        }

        private const float Dt = 1f / 60;

        private static bool Feed(ref GestureRecognizer recognizer, InputState input, out Gesture gesture) =>
            recognizer.Update(input, Dt, 2, out gesture);

        private static Gesture? Run(ref GestureRecognizer recognizer, params InputState[] frames)
        {
            Gesture? found = null;
            foreach (var frame in frames)
                if (Feed(ref recognizer, frame, out var gesture))
                    found = gesture;
            return found;
        }

        [Test]
        public void Tap_IsAShortStillTouch()
        {
            var recognizer = new GestureRecognizer();
            var tap = Run(ref recognizer, Touch(1, 0.5f, down: true), Touch(1.005f, 0.5f, held: true), Touch(1.005f, 0.5f, up: true));
            Assert.AreEqual(GestureKind.Tap, tap.Value.Kind);
            Assert.AreEqual(new float2(1.005f, 0.5f), tap.Value.Position);
            var quick = Run(ref recognizer, Touch(0.2f, 0.2f, down: true, up: true));
            Assert.AreEqual(GestureKind.Tap, quick.Value.Kind, "down and up within one step");
        }

        [TestCase(0.3f, 0f, SwipeDirection.Right)]
        [TestCase(-0.3f, 0.05f, SwipeDirection.Left)]
        [TestCase(0.05f, 0.3f, SwipeDirection.Up)]
        [TestCase(0f, -0.3f, SwipeDirection.Down)]
        public void Swipe_IsAFastMovement(float dx, float dy, SwipeDirection direction)
        {
            var recognizer = new GestureRecognizer();
            var swipe = Run(ref recognizer, Touch(1, 0.5f, down: true), Touch(1 + dx / 2, 0.5f + dy / 2, held: true), Touch(1 + dx, 0.5f + dy, up: true));
            Assert.AreEqual(GestureKind.Swipe, swipe.Value.Kind);
            Assert.AreEqual(direction, swipe.Value.Swipe);
            Assert.AreEqual(dx, swipe.Value.Delta.x, 1e-5f);
            Assert.AreEqual(dy, swipe.Value.Delta.y, 1e-5f);
        }

        [Test]
        public void LongPress_FiresOnce_AndIsNotATap()
        {
            var recognizer = new GestureRecognizer();
            Feed(ref recognizer, Touch(1, 0.5f, down: true), out _);
            var count = 0;
            for (var i = 0; i < 60; i++)
                if (Feed(ref recognizer, Touch(1, 0.5f, held: true), out var gesture))
                {
                    Assert.AreEqual(GestureKind.LongPress, gesture.Kind);
                    Assert.Greater(i, 25);
                    count++;
                }

            Assert.AreEqual(1, count);
            Assert.IsFalse(Feed(ref recognizer, Touch(1, 0.5f, up: true), out _));
        }

        [Test]
        public void Drag_ReportsEachMovement_AndASlowOneIsNoSwipe()
        {
            var recognizer = new GestureRecognizer();
            Feed(ref recognizer, Touch(1, 0.5f, down: true), out _);
            Assert.IsFalse(Feed(ref recognizer, Touch(1.01f, 0.5f, held: true), out _), "still within the tap distance");
            Assert.IsTrue(Feed(ref recognizer, Touch(1.1f, 0.5f, held: true), out var drag));
            Assert.AreEqual(GestureKind.Drag, drag.Kind);
            Assert.AreEqual(0.1f, drag.Delta.x, 1e-5f, "everything since the touch began");
            Assert.IsTrue(Feed(ref recognizer, Touch(1.12f, 0.5f, held: true), out drag));
            Assert.AreEqual(0.02f, drag.Delta.x, 1e-5f);
            Assert.IsFalse(Feed(ref recognizer, Touch(1.12f, 0.5f, held: true), out _), "not moving");
            for (var i = 0; i < 90; i++) Feed(ref recognizer, Touch(1.12f, 0.5f, held: true), out _);
            Assert.IsFalse(Feed(ref recognizer, Touch(1.2f, 0.5f, up: true), out _));
        }

        [Test]
        public void WithoutATouch_NothingHappens_AndRecognizingDoesNotAllocate()
        {
            var recognizer = new GestureRecognizer();
            Assert.IsFalse(Feed(ref recognizer, Touch(1, 1, held: true), out _), "held without a press");
            Assert.IsFalse(Feed(ref recognizer, Touch(1, 1, up: true), out _));
            Action frame = () =>
            {
                Feed(ref recognizer, Touch(1, 0.5f, down: true), out _);
                Feed(ref recognizer, Touch(1.3f, 0.5f, up: true), out _);
            };
            AllocAssert.Zero(frame);
        }
    }
}

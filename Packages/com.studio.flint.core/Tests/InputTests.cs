using System;
using System.Linq;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class InputTests
    {
        private static ulong Bits(params InputButton[] buttons) =>
            buttons.Aggregate(0UL, (mask, button) => mask | RawInput.Bit(button));

        [Test]
        public void RawInput_Bit_IsDistinctForEveryButton()
        {
            var all = (InputButton[])Enum.GetValues(typeof(InputButton));
            Assert.LessOrEqual(all.Length, 64);
            Assert.AreEqual(all.Length, all.Select(RawInput.Bit).Distinct().Count());
        }

        [Test]
        public void InputLatch_Wheel_ReachesTheFrameAndTheNextStepOnce()
        {
            var latch = new InputLatch();
            Assert.AreEqual(new float2(0, 1), latch.Sample(new RawInput { Scroll = new float2(0, 1) }).Scroll);
            Assert.AreEqual(new float2(1, 2), latch.Sample(new RawInput { Scroll = new float2(1, 2) }).Scroll);
            Assert.AreEqual(new float2(1, 3), latch.Consume().Scroll, "frames without a step add up");
            Assert.AreEqual(float2.zero, latch.Consume().Scroll);
            latch.Sample(new RawInput { Scroll = new float2(0, 1) });
            latch.DiscardEdges();
            Assert.AreEqual(float2.zero, latch.Consume().Scroll);
        }

        [Test]
        public void InputLatch_Wheel_IgnoresWhatIsNotANumber()
        {
            var latch = new InputLatch();
            Assert.AreEqual(float2.zero, latch.Sample(new RawInput { Scroll = new float2(float.NaN, 1) }).Scroll);
            Assert.AreEqual(float2.zero, latch.Consume().Scroll);
        }

        [Test]
        public void InputState_Queries_ReadTheirOwnMask()
        {
            var state = new InputState
            {
                Held = Bits(InputButton.Up), Pressed = Bits(InputButton.Primary), Released = Bits(InputButton.Back),
            };
            Assert.IsTrue(state.IsHeld(InputButton.Up));
            Assert.IsFalse(state.IsHeld(InputButton.Primary));
            Assert.IsTrue(state.WasPressed(InputButton.Primary));
            Assert.IsFalse(state.WasPressed(InputButton.Up));
            Assert.IsTrue(state.WasReleased(InputButton.Back));
            Assert.IsFalse(state.WasReleased(InputButton.Up));
        }

        [Test]
        public void InputLatch_Sample_DerivesEdgesFromHeldButtons()
        {
            var latch = new InputLatch();
            var jump = RawInput.Bit(InputButton.Primary);

            var down = latch.Sample(new RawInput { Held = jump });
            Assert.AreEqual(jump, down.Pressed);
            Assert.AreEqual(0UL, down.Released);

            var still = latch.Sample(new RawInput { Held = jump });
            Assert.AreEqual(0UL, still.Pressed);
            Assert.AreEqual(jump, still.Held);

            var up = latch.Sample(default);
            Assert.AreEqual(jump, up.Released);
            Assert.AreEqual(0UL, up.Held);
        }

        [Test]
        public void InputLatch_Sample_KeepsATapThatIsNeverSeenHeld()
        {
            var latch = new InputLatch();
            var tap = RawInput.Bit(InputButton.Pointer);
            var frame = latch.Sample(new RawInput { Pressed = tap, Released = tap });
            Assert.IsTrue(frame.WasPressed(InputButton.Pointer));
            Assert.IsTrue(frame.WasReleased(InputButton.Pointer));
            Assert.IsFalse(frame.IsHeld(InputButton.Pointer));

            var step = latch.Consume();
            Assert.IsTrue(step.WasPressed(InputButton.Pointer));
            Assert.IsTrue(step.WasReleased(InputButton.Pointer));
        }

        // A second key bound to the same button must not look like a second press, nor releasing one like a release.
        [Test]
        public void InputLatch_Sample_IgnoresPlatformEdgesThatDoNotChangeTheButton()
        {
            var latch = new InputLatch();
            var fire = RawInput.Bit(InputButton.Primary);
            latch.Sample(new RawInput { Held = fire });
            var second = latch.Sample(new RawInput { Held = fire, Pressed = fire });
            Assert.AreEqual(0UL, second.Pressed);
            var oneOfTwoReleased = latch.Sample(new RawInput { Held = fire, Released = fire });
            Assert.AreEqual(0UL, oneOfTwoReleased.Released);
        }

        [Test]
        public void InputLatch_Consume_DeliversEachEdgeOnce()
        {
            var latch = new InputLatch();
            var jump = RawInput.Bit(InputButton.Primary);
            latch.Sample(new RawInput { Held = jump });

            var first = latch.Consume();
            var second = latch.Consume();
            Assert.AreEqual(jump, first.Pressed);
            Assert.AreEqual(0UL, second.Pressed);
            Assert.AreEqual(jump, second.Held);
        }

        [Test]
        public void InputLatch_Consume_KeepsEdgesAcrossFramesWithoutSteps()
        {
            var latch = new InputLatch();
            var a = RawInput.Bit(InputButton.Primary);
            var b = RawInput.Bit(InputButton.Secondary);
            latch.Sample(new RawInput { Held = a });
            latch.Sample(new RawInput { Held = b });
            latch.Sample(default);

            var step = latch.Consume();
            Assert.AreEqual(a | b, step.Pressed);
            Assert.AreEqual(a | b, step.Released);
            Assert.AreEqual(0UL, step.Held);
        }

        [Test]
        public void InputLatch_DiscardEdges_DropsEdgesButKeepsHeldButtons()
        {
            var latch = new InputLatch();
            var jump = RawInput.Bit(InputButton.Primary);
            latch.Sample(new RawInput { Held = jump });
            latch.DiscardEdges();
            var step = latch.Consume();
            Assert.AreEqual(0UL, step.Pressed);
            Assert.AreEqual(jump, step.Held);
            Assert.AreEqual(0UL, latch.Sample(new RawInput { Held = jump }).Pressed, "still held, so no new press");
        }

        [TestCase(new[] { InputButton.Right }, 0f, 0f, 1f, 0f)]
        [TestCase(new[] { InputButton.Left, InputButton.Right }, 0f, 0f, 0f, 0f)]
        [TestCase(new[] { InputButton.Down }, 0f, 0f, 0f, -1f)]
        [TestCase(new InputButton[0], 0.5f, -0.25f, 0.5f, -0.25f)]
        [TestCase(new[] { InputButton.Right }, 1f, 0f, 1f, 0f)]
        [TestCase(new[] { InputButton.Up, InputButton.Right }, 0f, 0f, 0.70710678f, 0.70710678f)]
        [TestCase(new InputButton[0], 30f, 40f, 0.6f, 0.8f)]
        public void InputLatch_Move_CombinesButtonsAndAxisWithLengthAtMostOne(InputButton[] held, float ax, float ay, float x, float y)
        {
            var latch = new InputLatch();
            var raw = new RawInput { Held = Bits(held), Axis = new float2(ax, ay) };
            var frame = latch.Sample(raw);
            var step = latch.Consume();
            Assert.AreEqual(x, frame.Move.x, 1e-6f);
            Assert.AreEqual(y, frame.Move.y, 1e-6f);
            Assert.AreEqual(frame.Move, step.Move);
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InputLatch_Sample_IgnoresNonFiniteAnalogValues(float bad)
        {
            var latch = new InputLatch();
            latch.Sample(new RawInput { Pointer = new float2(0.25f, 0.75f) });
            var frame = latch.Sample(new RawInput { Axis = new float2(bad, 1), Pointer = new float2(0.5f, bad) });
            Assert.AreEqual(float2.zero, frame.Move);
            Assert.AreEqual(new float2(0.25f, 0.75f), frame.Pointer, "the last good pointer position is kept");
        }

        [Test]
        public void InputLatch_Pointer_ReportsTheLatestPosition()
        {
            var latch = new InputLatch();
            latch.Sample(new RawInput { Pointer = new float2(0.1f, 0.2f) });
            latch.Sample(new RawInput { Pointer = new float2(0.3f, 0.4f) });
            Assert.AreEqual(new float2(0.3f, 0.4f), latch.Consume().Pointer);
        }

        // Oracle: for every button, a step sees a press exactly when at least one rising edge happened since the last step.
        [Test]
        public void InputLatch_RandomFrames_MatchTheEdgeOracle([Values(1, 2, 3, 4, 5, 6, 7, 8)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            var latch = new InputLatch();
            ulong previous = 0, pendingDown = 0, pendingUp = 0;
            for (var frame = 0; frame < 2000; frame++)
            {
                var held = (ulong)random.NextInt(0, 16);
                latch.Sample(new RawInput { Held = held });
                pendingDown |= held & ~previous;
                pendingUp |= previous & ~held;
                previous = held;

                var steps = random.NextInt(0, 4);
                for (var i = 0; i < steps; i++)
                {
                    var state = latch.Consume();
                    Assert.AreEqual(pendingDown, state.Pressed, $"seed {seed} frame {frame} step {i}");
                    Assert.AreEqual(pendingUp, state.Released, $"seed {seed} frame {frame} step {i}");
                    Assert.AreEqual(held, state.Held, $"seed {seed} frame {frame} step {i}");
                    pendingDown = pendingUp = 0;
                }
            }
        }

        [Test]
        public void InputLatch_SampleAndConsume_DoNotAllocate()
        {
            var latch = new InputLatch();
            Action frame = () =>
            {
                latch.Sample(new RawInput { Held = 5, Axis = 1 });
                latch.Consume();
                latch.DiscardEdges();
            };
            AllocAssert.Zero(frame);
        }
    }
}

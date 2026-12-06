using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class CameraRigTests
    {
        private const float Step = 1f / 60;

        private static void AssertNear(float2 expected, float2 actual, float tolerance = 1e-4f, string message = null)
        {
            Assert.AreEqual(expected.x, actual.x, tolerance, message);
            Assert.AreEqual(expected.y, actual.y, tolerance, message);
        }

        private static CameraRig Rig() => new CameraRig(5);

        [TestCase(0f, 0f, 10f, 5f)]
        [TestCase(-30f, -30f, -10f, -5f)]
        [TestCase(30f, 30f, 10f, 5f)]
        [TestCase(5f, 2f, 5f, 2f)]
        public void ClampedTo_KeepsTheViewInside(float x, float y, float wantX, float wantY)
        {
            var bounds = new Rect2D(new float2(-20, -10), new float2(20, 10));
            // Half height 5 on a 2:1 screen shows 20 x 10.
            var camera = new Camera2D(new float2(x, y), 5).ClampedTo(bounds, 2);
            var expected = x == 0 ? new float2(0, 0) : new float2(wantX, wantY);
            AssertNear(expected, camera.Center);
            Assert.AreEqual(5, camera.HalfHeight);
        }

        [Test]
        public void ClampedTo_CentersAnAxisTheLevelDoesNotFill()
        {
            var bounds = new Rect2D(new float2(0, 0), new float2(8, 40));
            var camera = new Camera2D(new float2(100, 100), 5).ClampedTo(bounds, 2);
            AssertNear(new float2(4, 35), camera.Center);
        }

        [Test]
        public void ClampedTo_NeverShowsOutside([Values(1, 2, 3)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            var bounds = new Rect2D(new float2(-50, -30), new float2(70, 90));
            for (var i = 0; i < 500; i++)
            {
                var aspect = random.NextFloat(0.4f, 2.5f);
                var camera = new Camera2D(new float2(random.NextFloat(-200, 200), random.NextFloat(-200, 200)), random.NextFloat(1, 20));
                var view = camera.ClampedTo(bounds, aspect).View(aspect);
                Assert.IsTrue(math.all(view.Min >= bounds.Min - 1e-3f) && math.all(view.Max <= bounds.Max + 1e-3f), $"seed {seed} case {i}");
            }
        }

        [Test]
        public void Rig_WithoutSettings_SitsOnItsTarget()
        {
            var rig = Rig();
            rig.Step(new float2(3, 4), 5, 2, Step);
            AssertNear(new float2(3, 4), rig.At(1).Center);
            Assert.AreEqual(5, rig.At(1).HalfHeight);
        }

        [Test]
        public void Rig_DeadZone_MovesOnlyWhenTheTargetLeavesIt()
        {
            var rig = Rig();
            rig.DeadZone = new float2(2, 1);
            rig.Snap(0, 5, 2);
            rig.Step(new float2(1.5f, -0.9f), 5, 2, Step);
            AssertNear(0, rig.At(1).Center);
            rig.Step(new float2(5, -4), 5, 2, Step);
            AssertNear(new float2(3, -3), rig.At(1).Center);
        }

        [Test]
        public void Rig_Smoothing_ClosesTheSameShareInTheSameTime_AtAnyStepLength()
        {
            var slow = Rig();
            var fast = Rig();
            slow.SmoothTime = fast.SmoothTime = 0.5f;
            slow.Snap(0, 5, 2);
            fast.Snap(0, 5, 2);
            for (var i = 0; i < 30; i++) slow.Step(new float2(10, 0), 5, 2, 1f / 30);
            for (var i = 0; i < 120; i++) fast.Step(new float2(10, 0), 5, 2, 1f / 120);
            // After two smoothing times 1 - e^-2 of the way is behind it.
            Assert.AreEqual(10 * (1 - math.exp(-2)), slow.At(1).Center.x, 1e-3f);
            Assert.AreEqual(slow.At(1).Center.x, fast.At(1).Center.x, 1e-3f);
        }

        [Test]
        public void Rig_At_InterpolatesBetweenTheLastTwoSteps()
        {
            var rig = Rig();
            rig.Snap(0, 5, 2);
            rig.Step(new float2(2, 0), 7, 2, Step);
            AssertNear(new float2(1, 0), rig.At(0.5f).Center);
            Assert.AreEqual(6, rig.At(0.5f).HalfHeight, 1e-5f);
        }

        [Test]
        public void Rig_Snap_JumpsWithoutInterpolating()
        {
            var rig = Rig();
            rig.Step(new float2(1, 1), 5, 2, Step);
            rig.Snap(new float2(40, 40), 5, 2);
            AssertNear(new float2(40, 40), rig.At(0).Center);
        }

        [Test]
        public void Rig_Bounds_HoldEvenWhileShaking()
        {
            var rig = Rig();
            var bounds = new Rect2D(new float2(-20, -10), new float2(20, 10));
            rig.SetBounds(bounds);
            rig.Shake.Amplitude = 3;
            rig.Snap(new float2(100, 100), 5, 2);
            for (var i = 0; i < 120; i++)
            {
                rig.Shake.Add(1);
                rig.Step(new float2(100, 100), 5, 2, Step);
                var view = rig.At(0.5f).View(2);
                Assert.IsTrue(math.all(view.Max <= bounds.Max + 1e-3f), $"step {i}");
            }

            rig.ClearBounds();
            rig.Shake.Reset();
            rig.Snap(new float2(100, 100), 5, 2);
            AssertNear(new float2(100, 100), rig.At(1).Center);
        }

        [Test]
        public void Shake_StaysWithinItsAmplitude_FadesOut_AndRepeats()
        {
            var shake = CameraShake.Create(0.5f, seed: 3);
            var again = CameraShake.Create(0.5f, seed: 3);
            AssertNear(0, shake.Offset);
            shake.Add(5);
            again.Add(5);
            Assert.AreEqual(1, shake.Trauma);
            var moved = 0f;
            for (var i = 0; i < 120; i++)
            {
                shake.Step(Step);
                again.Step(Step);
                Assert.LessOrEqual(math.cmax(math.abs(shake.Offset)), 0.5f + 1e-4f);
                AssertNear(shake.Offset, again.Offset, 0);
                moved = math.max(moved, math.length(shake.Offset));
            }

            Assert.Greater(moved, 0.1f);
            Assert.AreEqual(0, shake.Trauma);
            AssertNear(0, shake.Offset);
        }

        [Test]
        public void Shake_OffsetAt_BlendsTheLastTwoSteps()
        {
            var shake = CameraShake.Create(1, seed: 9);
            shake.Add(1);
            shake.Step(Step);
            var first = shake.Offset;
            shake.Step(Step);
            AssertNear((first + shake.Offset) * 0.5f, shake.OffsetAt(0.5f), 1e-5f);
        }

        [Test]
        public void RigAndShake_AllocateNothing()
        {
            var rig = Rig();
            rig.DeadZone = 1;
            rig.SmoothTime = 0.2f;
            rig.SetBounds(new Rect2D(-50, 50));
            var i = 0;
            Action step = () =>
            {
                if (++i % 30 == 0) rig.Shake.Add(0.5f);
                rig.Step(new float2(i % 90, -(i % 40)), 5, 2, Step);
                rig.At(0.3f);
            };
            AllocAssert.Zero(step, 200);
        }
    }
}

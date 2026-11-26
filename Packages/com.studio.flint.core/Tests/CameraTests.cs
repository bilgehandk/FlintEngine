using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class CameraTests
    {
        private static void AssertNear(float2 expected, float2 actual, float tolerance, string message = null)
        {
            Assert.AreEqual(expected.x, actual.x, tolerance, message);
            Assert.AreEqual(expected.y, actual.y, tolerance, message);
        }

        [Test]
        public void Camera_View_UsesHalfHeightAndAspect()
        {
            var view = new Camera2D(new float2(10, 20), 5).View(2);
            Assert.AreEqual(new float2(0, 15), view.Min);
            Assert.AreEqual(new float2(20, 25), view.Max);
        }

        [TestCase(0f, 0f, 0f, 15f)]
        [TestCase(1f, 1f, 20f, 25f)]
        [TestCase(0.5f, 0.5f, 10f, 20f)]
        [TestCase(0.25f, 1f, 5f, 25f)]
        public void Camera_ScreenToWorld_MapsTheScreenOntoTheView(float sx, float sy, float wx, float wy)
        {
            var camera = new Camera2D(new float2(10, 20), 5);
            AssertNear(new float2(wx, wy), camera.ScreenToWorld(new float2(sx, sy), 2), 1e-5f);
        }

        [Test]
        public void Camera_WorldToScreen_InvertsScreenToWorld([Values(1, 2, 3)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            for (var i = 0; i < 200; i++)
            {
                var camera = new Camera2D(new float2(random.NextFloat(-100, 100), random.NextFloat(-100, 100)), random.NextFloat(0.5f, 50));
                var aspect = random.NextFloat(0.3f, 3);
                var screen = new float2(random.NextFloat(-0.5f, 1.5f), random.NextFloat(-0.5f, 1.5f));
                var back = camera.WorldToScreen(camera.ScreenToWorld(screen, aspect), aspect);
                AssertNear(screen, back, 1e-3f, $"seed {seed} case {i}");
            }
        }

        [TestCase(-1f, 0f, 2f)]
        [TestCase(0f, 0f, 2f)]
        [TestCase(0.5f, 5f, 4f)]
        [TestCase(1f, 10f, 6f)]
        [TestCase(2f, 10f, 6f)]
        public void Camera_Lerp_InterpolatesAndClamps(float t, float x, float halfHeight)
        {
            var result = Camera2D.Lerp(new Camera2D(new float2(0, 1), 2), new Camera2D(new float2(10, 1), 6), t);
            AssertNear(new float2(x, 1), result.Center, 1e-6f);
            Assert.AreEqual(halfHeight, result.HalfHeight, 1e-6f);
        }

        // 1080 px tall, 5 units half height asks for 108 px per unit: 16 px art fits 6 times, not 7.
        [TestCase(1920, 1080, 5f, 16f, 5.625f)]
        [TestCase(1920, 1080, 8.4375f, 16f, 8.4375f)]
        [TestCase(320, 180, 5.625f, 16f, 5.625f)]
        [TestCase(320, 180, 100f, 16f, 5.625f)]
        [TestCase(100, 50, 5f, 100f, 0.25f)]
        public void PixelPerfect_Snap_UsesAnIntegerZoom(int width, int height, float requested, float ppu, float expected)
        {
            var snapped = PixelPerfect.Snap(new Camera2D(float2.zero, requested), new int2(width, height), ppu);
            Assert.AreEqual(expected, snapped.HalfHeight, 1e-4f);
        }

        [Test]
        public void PixelPerfect_Snap_PutsScreenEdgesOnThePixelGrid([Values(1, 2, 3, 4)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            for (var i = 0; i < 300; i++)
            {
                var screen = new int2(random.NextInt(200, 2600), random.NextInt(200, 1500));
                var ppu = random.NextInt(8, 64);
                var camera = new Camera2D(new float2(random.NextFloat(-50, 50), random.NextFloat(-50, 50)), random.NextFloat(1, 20));
                var snapped = PixelPerfect.Snap(camera, screen, ppu);

                var pixelsPerUnit = screen.y / (2.0 * snapped.HalfHeight);
                var zoom = pixelsPerUnit / ppu;
                var message = $"seed {seed} case {i} screen {screen} ppu {ppu}";
                Assert.AreEqual(math.round(zoom), zoom, 1e-4, message);
                Assert.GreaterOrEqual(math.round(zoom), 1, message);

                var view = snapped.View(screen.x / (float)screen.y);
                var left = view.Min.x * pixelsPerUnit;
                var bottom = view.Min.y * pixelsPerUnit;
                Assert.AreEqual(math.round(left), left, 0.02, message);
                Assert.AreEqual(math.round(bottom), bottom, 0.02, message);
                Assert.LessOrEqual(math.cmax(math.abs(snapped.Center - camera.Center)), 0.5 / pixelsPerUnit + 1e-4, message);
            }
        }

        [TestCase(0, 1080, 16f, 5f)]
        [TestCase(1920, 0, 16f, 5f)]
        [TestCase(1920, 1080, 0f, 5f)]
        [TestCase(1920, 1080, float.NaN, 5f)]
        [TestCase(1920, 1080, 16f, 0f)]
        [TestCase(1920, 1080, 16f, float.NaN)]
        public void PixelPerfect_Snap_ReturnsInvalidInputUnchanged(int width, int height, float ppu, float halfHeight)
        {
            var camera = new Camera2D(new float2(0.013f, 0.027f), halfHeight);
            var result = PixelPerfect.Snap(camera, new int2(width, height), ppu);
            Assert.AreEqual(camera.Center, result.Center);
            Assert.AreEqual(camera.HalfHeight, result.HalfHeight);
        }

        [Test]
        public void SafeArea_ToWorld_MapsTheNormalizedRectangleIntoTheView()
        {
            var view = new Rect2D(new float2(-10, -5), new float2(10, 5));
            var safe = SafeArea.ToWorld(view, new Rect2D(new float2(0.1f, 0), new float2(1, 0.9f)));
            AssertNear(new float2(-8, -5), safe.Min, 1e-5f);
            AssertNear(new float2(10, 4), safe.Max, 1e-5f);
        }

        [Test]
        public void Camera_Math_DoesNotAllocate()
        {
            var camera = new Camera2D(1, 5);
            System.Action frame = () =>
            {
                var snapped = PixelPerfect.Snap(camera, new int2(640, 360), 16);
                var view = snapped.View(1.5f);
                SafeArea.ToWorld(view, view);
                snapped.ScreenToWorld(0.5f, 1.5f);
            };
            AllocAssert.Zero(frame);
        }
    }
}

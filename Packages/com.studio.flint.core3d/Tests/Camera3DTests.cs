using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core3D.Tests
{
    // The camera turns screen points into rays and back, and knows what it sees.
    public sealed class Camera3DTests
    {
        private static void Near(float3 expected, float3 actual, float tolerance = 1e-4f) =>
            Assert.IsTrue(math.all(math.abs(expected - actual) < tolerance), $"expected {expected}, was {actual}");

        private static Camera3D Perspective() => Camera3D.Perspective(new float3(0, 0, -10), quaternion.identity, math.PI / 2, 1, 100);

        [Test]
        public void TheMiddleOfTheScreen_LooksForward_AndTheEdgesByTheFieldOfView()
        {
            var camera = Perspective();

            var middle = camera.ScreenRay(0.5f, 2);
            var top = camera.ScreenRay(new float2(0.5f, 1), 2);
            var right = camera.ScreenRay(new float2(1, 0.5f), 2);

            Near(new float3(0, 0, -10), middle.Origin);
            Near(new float3(0, 0, 1), middle.Direction);
            Near(math.normalize(new float3(0, 1, 1)), top.Direction);
            Near(math.normalize(new float3(2, 0, 1)), right.Direction);
        }

        [Test]
        public void APointOnARay_ComesBackToItsScreenPoint()
        {
            var camera = Camera3D.Perspective(new float3(3, 8, -6), Camera3D.LookAt(new float3(3, 8, -6), 0), 1, 0.5f, 50);
            var screen = new float2(0.2f, 0.7f);

            var ray = camera.ScreenRay(screen, 1.5f);
            var back = camera.WorldToScreen(ray.Origin + ray.Direction * 7, 1.5f);

            Near(new float3(screen, 0), new float3(back.xy, 0));
            Near(new float3(0.5f, 0.5f, math.length(new float3(3, 8, -6))), camera.WorldToScreen(0, 1.5f), 1e-3f);
        }

        [Test]
        public void AnOrthographicCamera_ShootsParallelRays()
        {
            var camera = Camera3D.Orthographic(new float3(0, 10, 0), Camera3D.LookAt(new float3(0, 10, 0), 0, new float3(0, 0, 1)), 4, 0, 100);

            var corner = camera.ScreenRay(1, 2);

            Near(new float3(8, 10, 4), corner.Origin);
            Near(new float3(0, -1, 0), corner.Direction);
            Near(new float3(1, 1, 10), camera.WorldToScreen(new float3(8, 0, 4), 2));
        }

        [TestCase(0, 0, 0, true)]
        [TestCase(0, 0, -9.6f, false, TestName = "before the near plane")]
        [TestCase(0, 0, 91, false, TestName = "behind the far plane")]
        [TestCase(11.1f, 0, 0, false, TestName = "right of the view")]
        [TestCase(10.5f, 0, 0, true, TestName = "straddling the right side")]
        [TestCase(-11.5f, 0, 0, false, TestName = "left of the view")]
        [TestCase(0, 11.5f, 0, false, TestName = "above")]
        [TestCase(0, -11.5f, 0, false, TestName = "below")]
        public void TheFrustum_HoldsWhatTouchesTheView(float x, float y, float z, bool seen) =>
            Assert.AreEqual(seen, Perspective().Frustum(1).Intersects(new float3(x, y, z), 0.5f));

        [Test]
        public void TheFrustumOfAnOrthographicCamera_IsABox_ThatFollowsTheCamera()
        {
            var camera = Camera3D.Orthographic(new float3(100, 0, 0), quaternion.RotateY(math.PI / 2), 2, 1, 20);
            var view = camera.Frustum(2);

            Assert.IsTrue(view.Intersects(new float3(110, 1.9f, -3.9f), 0));
            Assert.IsFalse(view.Intersects(new float3(110, 2.1f, 0), 0));
            Assert.IsFalse(view.Intersects(new float3(110, 0, 4.1f), 0));
            Assert.IsFalse(view.Intersects(new float3(90, 0, 0), 0));
            Assert.IsFalse(view.Intersects(new float3(121, 0, 0), 0));
        }
    }
}

using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class ShapeOverlapTests
    {
        private static Collider2D Box(float hx, float hy) => Collider2D.Box(new float2(hx, hy));
        private static Collider2D Circle(float radius) => Collider2D.Circle(radius);

        private static void Hits(Collider2D a, float2 pa, Collider2D b, float2 pb, float2 normal, float depth)
        {
            Assert.IsTrue(Overlap2D.Test(a, pa, b, pb, out var n, out var d), "expected an overlap");
            Assert.AreEqual(normal.x, n.x, 1e-5f, "normal x");
            Assert.AreEqual(normal.y, n.y, 1e-5f, "normal y");
            Assert.AreEqual(depth, d, 1e-5f, "depth");
        }

        private static void Misses(Collider2D a, float2 pa, Collider2D b, float2 pb)
        {
            Assert.IsFalse(Overlap2D.Test(a, pa, b, pb, out var normal, out var depth));
            Assert.AreEqual(float2.zero, normal);
            Assert.AreEqual(0, depth);
        }

        [Test]
        public void Collider_Factories_CollideWithEverythingByDefault()
        {
            var box = Collider2D.Box(new float2(1, 2));
            Assert.AreEqual(ColliderShape.Box, box.Shape);
            Assert.AreEqual(new float2(1, 2), box.HalfSize);
            Assert.AreEqual(1u, box.Layers);
            Assert.AreEqual(uint.MaxValue, box.Mask);
            var circle = Collider2D.Circle(3, layers: 4, mask: 2);
            Assert.AreEqual(ColliderShape.Circle, circle.Shape);
            Assert.AreEqual(new float2(3, 3), circle.HalfSize);
            Assert.AreEqual(4u, circle.Layers);
            Assert.AreEqual(2u, circle.Mask);
        }

        [TestCase(1u, 1u, 1u, 1u, true)]
        [TestCase(1u, 2u, 2u, 1u, true)]
        [TestCase(1u, 2u, 2u, 2u, false)]
        [TestCase(1u, 0u, 1u, 1u, false)]
        [TestCase(0u, 1u, 1u, 1u, false)]
        public void Collider_CanCollide_NeedsBothMasksToAccept(uint layersA, uint maskA, uint layersB, uint maskB, bool expected)
        {
            var a = Collider2D.Circle(1, layersA, maskA);
            var b = Collider2D.Circle(1, layersB, maskB);
            Assert.AreEqual(expected, a.CanCollide(b));
            Assert.AreEqual(expected, b.CanCollide(a));
        }

        [Test]
        public void BoxBox_SeparatesAlongTheSmallerOverlap()
        {
            Hits(Box(1, 1), 0, Box(1, 1), new float2(1.5f, 0.2f), new float2(1, 0), 0.5f);
            Hits(Box(1, 1), 0, Box(1, 1), new float2(-1.5f, 0.2f), new float2(-1, 0), 0.5f);
            Hits(Box(1, 1), 0, Box(1, 1), new float2(0.2f, 1.75f), new float2(0, 1), 0.25f);
            Hits(Box(1, 1), 0, Box(1, 1), new float2(0.2f, -1.75f), new float2(0, -1), 0.25f);
        }

        [Test]
        public void BoxBox_SameCenter_PushesAlongPositiveX()
        {
            Hits(Box(1, 1), 5, Box(1, 1), 5, new float2(1, 0), 2);
        }

        [Test]
        public void CircleCircle_NormalFollowsTheCenters()
        {
            Hits(Circle(1), 0, Circle(2), new float2(1.2f, 1.6f), new float2(0.6f, 0.8f), 1);
            Hits(Circle(1), 7, Circle(2), 7, new float2(1, 0), 3);
        }

        [Test]
        public void CircleCircle_CornerRegionOfTheBoundsDoesNotCount()
        {
            // The bounding boxes overlap, the circles do not.
            Misses(Circle(1), 0, Circle(1), new float2(1.5f, 1.5f));
        }

        [Test]
        public void BoxCircle_Outside_UsesTheClosestPoint()
        {
            Hits(Box(1, 1), 0, Circle(1), new float2(1.5f, 0), new float2(1, 0), 0.5f);
            // Closest point is the corner (1,1); the center is 0.5 away along (0.6, 0.8).
            Hits(Box(1, 1), 0, Circle(1), new float2(1.3f, 1.4f), new float2(0.6f, 0.8f), 0.5f);
            Misses(Box(1, 1), 0, Circle(1), new float2(1.8f, 1.8f));
        }

        [Test]
        public void BoxCircle_CenterInside_LeavesThroughTheNearestSide()
        {
            Hits(Box(2, 1), 0, Circle(0.5f), new float2(0, -0.75f), new float2(0, -1), 0.75f);
            Hits(Box(2, 1), 0, Circle(0.5f), new float2(1.75f, 0), new float2(1, 0), 0.75f);
        }

        [Test]
        public void CircleBox_IsTheMirrorOfBoxCircle()
        {
            Hits(Circle(1), new float2(1.5f, 0), Box(1, 1), 0, new float2(-1, 0), 0.5f);
        }

        [Test]
        public void Offset_MovesTheShape()
        {
            var shifted = Box(1, 1);
            shifted.Offset = new float2(10, 0);
            Misses(shifted, 0, Box(1, 1), 0);
            Hits(shifted, 0, Box(1, 1), new float2(11.5f, 0), new float2(1, 0), 0.5f);
        }

        [Test]
        public void TouchingShapes_DoNotOverlap()
        {
            Misses(Box(1, 1), 0, Box(1, 1), new float2(2, 0));
            Misses(Circle(1), 0, Circle(1), new float2(2, 0));
            Misses(Box(1, 1), 0, Circle(1), new float2(0, 2));
        }

        [TestCase(0f, 1f)]
        [TestCase(-1f, 1f)]
        [TestCase(float.NaN, 1f)]
        [TestCase(float.PositiveInfinity, 1f)]
        public void InvalidSize_NeverOverlaps(float bad, float good)
        {
            Misses(Box(bad, good), 0, Box(1, 1), 0);
            Misses(Box(1, 1), 0, Box(good, bad), 0);
            Misses(Circle(bad), 0, Circle(1), 0);
        }

        [Test]
        public void InvalidPosition_NeverOverlaps()
        {
            Misses(Box(1, 1), new float2(float.NaN, 0), Box(1, 1), 0);
            Misses(Box(1, 1), 0, Circle(1), new float2(0, float.NegativeInfinity));
        }

        // Oracle: a hit means some point lies in both shapes, and moving B by normal * depth separates them.
        [Test]
        public void RandomPairs_AgreeWithSampledPoints_AndTheNormalSeparates()
        {
            var random = new FlintRandom(11);
            var hits = 0;
            for (var n = 0; n < 3000; n++)
            {
                var a = Random(ref random);
                var b = Random(ref random);
                var pa = new float2(random.NextFloat(-2, 2), random.NextFloat(-2, 2));
                var pb = new float2(random.NextFloat(-2, 2), random.NextFloat(-2, 2));
                var hit = Overlap2D.Test(a, pa, b, pb, out var normal, out var depth);
                Assert.AreEqual(Overlap2D.Test(b, pb, a, pa, out _, out var mirrored), hit);
                Assert.AreEqual(depth, mirrored, 1e-4f);
                if (SharedPoint(a, pa, b, pb)) Assert.IsTrue(hit, $"case {n}: a shared point but no hit");
                if (!hit) continue;
                hits++;
                Assert.AreEqual(1, math.length(normal), 1e-4f);
                Assert.IsFalse(Overlap2D.Test(a, pa, b, pb + normal * (depth + 1e-3f), out _, out _), $"case {n}: still overlapping");
                // The depth is not overestimated: pushing clearly less than it leaves them overlapping.
                if (depth > 0.01f)
                    Assert.IsTrue(Overlap2D.Test(a, pa, b, pb + normal * (depth - 0.005f), out _, out _), $"case {n}: depth too large");
            }

            Assert.That(hits, Is.InRange(300, 2700), "the cases must contain both outcomes");
        }

        private static Collider2D Random(ref FlintRandom random) => random.NextInt(0, 2) == 0
            ? Collider2D.Box(new float2(random.NextFloat(0.1f, 1.5f), random.NextFloat(0.1f, 1.5f)))
            : Collider2D.Circle(random.NextFloat(0.1f, 1.5f));

        private static bool Contains(in Collider2D shape, float2 center, float2 point) => shape.Shape == ColliderShape.Circle
            ? math.distancesq(point, center) < shape.HalfSize.x * shape.HalfSize.x
            : math.all(math.abs(point - center) < shape.HalfSize);

        private static bool SharedPoint(in Collider2D a, float2 pa, in Collider2D b, float2 pb)
        {
            const int steps = 60;
            for (var x = 0; x <= steps; x++)
            for (var y = 0; y <= steps; y++)
            {
                var point = pa - a.HalfSize + 2 * a.HalfSize * new float2(x, y) / steps;
                if (Contains(a, pa, point) && Contains(b, pb, point)) return true;
            }

            return false;
        }
    }
}

using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Exact tests between two colliders. Usable from Burst jobs.</summary>
    public static class Overlap2D
    {
        /// <summary>
        /// Whether the interiors of two shapes intersect; touching shapes do not. <paramref name="normal"/> is the unit
        /// direction from A to B and moving B by <c>normal * depth</c> separates them. Layers are not considered.
        /// Invalid sizes or positions never overlap.
        /// </summary>
        public static bool Test(in Collider2D a, float2 positionA, in Collider2D b, float2 positionB, out float2 normal, out float depth)
        {
            var centerA = positionA + a.Offset;
            var centerB = positionB + b.Offset;
            if (a.HasValidSize && b.HasValidSize && math.all(math.isfinite(centerA) & math.isfinite(centerB)))
                return Centered(a.Shape, a.Extents, centerA, b.Shape, b.Extents, centerB, out normal, out depth);
            normal = 0;
            depth = 0;
            return false;
        }

        // Shapes that are already known to be valid; a circle has its radius in both extents.
        internal static bool Centered(ColliderShape shapeA, float2 halfA, float2 centerA,
            ColliderShape shapeB, float2 halfB, float2 centerB, out float2 normal, out float depth)
        {
            var offset = centerB - centerA;
            if (shapeA == ColliderShape.Box)
            {
                return shapeB == ColliderShape.Box
                    ? BoxBox(halfA + halfB, offset, out normal, out depth)
                    : BoxCircle(halfA, offset, halfB.x, out normal, out depth);
            }

            if (shapeB == ColliderShape.Circle) return CircleCircle(halfA.x + halfB.x, offset, out normal, out depth);
            var hit = BoxCircle(halfB, -offset, halfA.x, out normal, out depth);
            // "0 - normal" instead of "-normal": no negative zeros in the contact data.
            normal = 0 - normal;
            return hit;
        }

        private static bool BoxBox(float2 reach, float2 offset, out float2 normal, out float depth)
        {
            var overlap = reach - math.abs(offset);
            if (!math.all(overlap > 0))
            {
                normal = 0;
                depth = 0;
                return false;
            }

            var alongX = overlap.x <= overlap.y;
            depth = alongX ? overlap.x : overlap.y;
            normal = Axis(alongX, offset);
            return true;
        }

        private static bool CircleCircle(float reach, float2 offset, out float2 normal, out float depth)
        {
            var squared = math.lengthsq(offset);
            if (!(squared < reach * reach))
            {
                normal = 0;
                depth = 0;
                return false;
            }

            var distance = math.sqrt(squared);
            normal = distance > 0 ? offset / distance : new float2(1, 0);
            depth = math.max(reach - distance, 0);
            return true;
        }

        // The offset points from the box center to the circle center.
        private static bool BoxCircle(float2 half, float2 offset, float radius, out float2 normal, out float depth)
        {
            var outside = offset - math.clamp(offset, -half, half);
            if (math.any(outside != 0)) return CircleCircle(radius, outside, out normal, out depth);

            // The center is inside the box: leave through the nearest side.
            var exit = half - math.abs(offset);
            var alongX = exit.x <= exit.y;
            depth = (alongX ? exit.x : exit.y) + radius;
            normal = Axis(alongX, offset);
            return true;
        }

        private static float2 Axis(bool alongX, float2 direction)
        {
            if (alongX) return new float2(direction.x < 0 ? -1 : 1, 0);
            return new float2(0, direction.y < 0 ? -1 : 1);
        }
    }
}

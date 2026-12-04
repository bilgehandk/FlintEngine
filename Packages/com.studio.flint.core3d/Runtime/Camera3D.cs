using Unity.Mathematics;

namespace Flint.Core3D
{
    /// <summary>A half line.</summary>
    public struct Ray3D
    {
        /// <summary>Where it starts.</summary>
        public float3 Origin;
        /// <summary>Where it goes, one unit long.</summary>
        public float3 Direction;

        /// <summary>The point at a distance from the start.</summary>
        public float3 At(float distance) => Origin + Direction * distance;

        /// <summary>Where the ray crosses the plane through <paramref name="point"/>, from either side.</summary>
        public bool TryHitPlane(float3 point, float3 normal, out float distance)
        {
            var closing = math.dot(Direction, normal);
            distance = math.abs(closing) < 1e-8f ? -1 : math.dot(point - Origin, normal) / closing;
            return distance >= 0;
        }

        /// <summary>
        /// Where the ray enters a box along the axes, given by its middle and half size; 0 when it starts inside. The
        /// direction need not be one unit long: the distance then counts in directions.
        /// </summary>
        public bool TryHitBox(float3 center, float3 extents, out float distance)
        {
            var start = Origin - center;
            var enter = 0f;
            var leave = float.MaxValue;
            distance = 0;
            for (var axis = 0; axis < 3; axis++)
            {
                if (math.abs(Direction[axis]) < 1e-12f)
                {
                    if (math.abs(start[axis]) > extents[axis]) return false;
                    continue;
                }

                var a = (-extents[axis] - start[axis]) / Direction[axis];
                var b = (extents[axis] - start[axis]) / Direction[axis];
                enter = math.max(enter, math.min(a, b));
                leave = math.min(leave, math.max(a, b));
                if (enter > leave) return false;
            }

            distance = enter;
            return true;
        }
    }

    /// <summary>A camera that looks along its +z axis. Screen points are (0, 0) at the bottom left and (1, 1) at the top right.</summary>
    public struct Camera3D
    {
        /// <summary>Where it is.</summary>
        public float3 Position;
        /// <summary>How it is turned.</summary>
        public quaternion Rotation;
        /// <summary>Vertical field of view in radians; used while <see cref="OrthoHalfHeight"/> is 0.</summary>
        public float VerticalFov;
        /// <summary>Half of the visible height of an orthographic camera, or 0 for a perspective one.</summary>
        public float OrthoHalfHeight;
        /// <summary>The nearest distance seen.</summary>
        public float Near;
        /// <summary>The farthest distance seen.</summary>
        public float Far;

        /// <summary>Whether things keep their size with distance.</summary>
        public bool IsOrthographic => OrthoHalfHeight > 0;

        /// <summary>A camera with a vertical field of view in radians.</summary>
        public static Camera3D Perspective(float3 position, quaternion rotation, float verticalFov, float near, float far) =>
            new Camera3D { Position = position, Rotation = rotation, VerticalFov = verticalFov, Near = near, Far = far };

        /// <summary>A camera that shows <paramref name="halfHeight"/> world units above and below its middle.</summary>
        public static Camera3D Orthographic(float3 position, quaternion rotation, float halfHeight, float near, float far) =>
            new Camera3D { Position = position, Rotation = rotation, OrthoHalfHeight = halfHeight, Near = near, Far = far };

        /// <summary>The turn that makes a camera at <paramref name="from"/> look at <paramref name="target"/> with y up.</summary>
        public static quaternion LookAt(float3 from, float3 target) => LookAt(from, target, new float3(0, 1, 0));

        /// <summary>Like <see cref="LookAt(float3, float3)"/> with another up, which must not point along the view.</summary>
        public static quaternion LookAt(float3 from, float3 target, float3 up) => quaternion.LookRotationSafe(target - from, up);

        /// <summary>What passes through a screen point; <paramref name="aspect"/> is width / height.</summary>
        public Ray3D ScreenRay(float2 screen, float aspect)
        {
            var centered = screen * 2 - 1;
            if (IsOrthographic)
                return new Ray3D
                {
                    Origin = Position + math.mul(Rotation, new float3(centered * new float2(aspect, 1) * OrthoHalfHeight, 0)),
                    Direction = math.mul(Rotation, new float3(0, 0, 1)),
                };
            var tangent = math.tan(VerticalFov * 0.5f);
            var local = new float3(centered * new float2(aspect, 1) * tangent, 1);
            return new Ray3D { Origin = Position, Direction = math.mul(Rotation, math.normalize(local)) };
        }

        /// <summary>
        /// The screen point of a world point, with the distance along the view as z. The point is meaningless for a
        /// perspective camera when that distance is not positive.
        /// </summary>
        public float3 WorldToScreen(float3 world, float aspect)
        {
            var local = math.mul(math.conjugate(Rotation), world - Position);
            var half = IsOrthographic ? OrthoHalfHeight : local.z * math.tan(VerticalFov * 0.5f);
            return new float3(local.xy / (new float2(aspect, 1) * half) * 0.5f + 0.5f, local.z);
        }

        /// <summary>What the camera sees at an aspect ratio.</summary>
        public Frustum Frustum(float aspect)
        {
            var result = default(Frustum);
            result.Near = Plane(new float3(0, 0, 1), -Near);
            result.Far = Plane(new float3(0, 0, -1), Far);
            if (IsOrthographic)
            {
                var width = OrthoHalfHeight * aspect;
                result.Left = Plane(new float3(1, 0, 0), width);
                result.Right = Plane(new float3(-1, 0, 0), width);
                result.Bottom = Plane(new float3(0, 1, 0), OrthoHalfHeight);
                result.Top = Plane(new float3(0, -1, 0), OrthoHalfHeight);
                return result;
            }

            var tall = math.tan(VerticalFov * 0.5f);
            var wide = tall * aspect;
            result.Left = Plane(math.normalize(new float3(1, 0, wide)), 0);
            result.Right = Plane(math.normalize(new float3(-1, 0, wide)), 0);
            result.Bottom = Plane(math.normalize(new float3(0, 1, tall)), 0);
            result.Top = Plane(math.normalize(new float3(0, -1, tall)), 0);
            return result;
        }

        // A plane given in the camera's space, moved into the world.
        private float4 Plane(float3 normal, float offset)
        {
            var turned = math.mul(Rotation, normal);
            return new float4(turned, offset - math.dot(turned, Position));
        }
    }

    /// <summary>Six planes around what a camera sees; a plane's xyz points inwards and w is its offset.</summary>
    public struct Frustum
    {
        /// <summary>The near plane.</summary>
        public float4 Near;
        /// <summary>The far plane.</summary>
        public float4 Far;
        /// <summary>The left side.</summary>
        public float4 Left;
        /// <summary>The right side.</summary>
        public float4 Right;
        /// <summary>The lower side.</summary>
        public float4 Bottom;
        /// <summary>The upper side.</summary>
        public float4 Top;

        /// <summary>
        /// Whether a box along the world axes may be seen. A box outside but near a corner of the view can pass: culling
        /// must never remove what is visible.
        /// </summary>
        public bool Intersects(float3 center, float3 extents) =>
            Touches(Near, center, extents) && Touches(Far, center, extents) && Touches(Left, center, extents)
            && Touches(Right, center, extents) && Touches(Bottom, center, extents) && Touches(Top, center, extents);

        private static bool Touches(float4 plane, float3 center, float3 extents) =>
            math.dot(plane.xyz, center) + plane.w >= -math.dot(math.abs(plane.xyz), extents);
    }
}

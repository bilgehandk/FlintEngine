using System;
using Flint.Core3D;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>The ends of the handles of a 3D gizmo on screen, in pixels from the top left.</summary>
    public struct GizmoArms
    {
        /// <summary>The origin.</summary>
        public float2 Center;
        /// <summary>The end of the arm along x.</summary>
        public float2 X;
        /// <summary>The end of the arm along y.</summary>
        public float2 Y;
        /// <summary>The end of the arm along z.</summary>
        public float2 Z;
    }

    /// <summary>Handles on a point in space as a camera shows it. Screen points are pixels from the top left, y downwards.</summary>
    public static class Gizmo3D
    {
        // Rays flatter than this to a plane say too little about where on it the pointer is.
        private const float Grazing = 0.05f;

        /// <summary>Where a world point shows; false when it is not in front of the camera.</summary>
        public static bool TryProject(in Camera3D camera, float2 size, float3 world, out float2 screen)
        {
            var seen = camera.WorldToScreen(world, size.x / size.y);
            screen = new float2(seen.x, 1 - seen.y) * size;
            return camera.IsOrthographic || seen.z > camera.Near;
        }

        /// <summary>What passes through a screen point.</summary>
        public static Ray3D Ray(in Camera3D camera, float2 size, float2 screen)
        {
            var normalized = screen / size;
            return camera.ScreenRay(new float2(normalized.x, 1 - normalized.y), size.x / size.y);
        }

        /// <summary>
        /// The handles at <paramref name="origin"/>: arms along the world axes that are <see cref="Gizmo.Arm"/> pixels long
        /// when they lie across the view. False when the origin does not show.
        /// </summary>
        public static bool TryArms(in Camera3D camera, float2 size, float3 origin, out GizmoArms arms)
        {
            arms = default;
            if (!TryProject(camera, size, origin, out arms.Center)) return false;
            var depth = camera.WorldToScreen(origin, size.x / size.y).z;
            var half = camera.IsOrthographic ? camera.OrthoHalfHeight : depth * math.tan(camera.VerticalFov * 0.5f);
            var length = Gizmo.Arm * 2 * half / size.y;
            TryProject(camera, size, origin + new float3(length, 0, 0), out arms.X);
            TryProject(camera, size, origin + new float3(0, length, 0), out arms.Y);
            TryProject(camera, size, origin + new float3(0, 0, length), out arms.Z);
            return true;
        }

        /// <summary>The handle under the pointer.</summary>
        public static GizmoHandle Hit(GizmoMode mode, in GizmoArms arms, float2 pointer)
        {
            // The ring and the square are those of the flat gizmo.
            var flat = Gizmo.Hit(mode, arms.Center, pointer);
            if (mode == GizmoMode.None || mode == GizmoMode.Rotate || flat == GizmoHandle.Both) return flat;
            var best = Gizmo.Reach;
            var found = GizmoHandle.None;
            Closer(arms.Center, arms.X, pointer, GizmoHandle.X, ref best, ref found);
            Closer(arms.Center, arms.Y, pointer, GizmoHandle.Y, ref best, ref found);
            Closer(arms.Center, arms.Z, pointer, GizmoHandle.Z, ref best, ref found);
            return found;
        }

        /// <summary>
        /// The world distance a drag from <paramref name="pressed"/> to <paramref name="current"/> moves
        /// <paramref name="origin"/>: along one axis for its arm; over the level ground through the origin for the square,
        /// or straight up and down with <paramref name="upright"/>.
        /// </summary>
        public static float3 Drag(in Camera3D camera, float2 size, float3 origin, GizmoHandle handle, float2 pressed, float2 current,
            bool upright)
        {
            var from = Ray(camera, size, pressed);
            var to = Ray(camera, size, current);
            if (handle == GizmoHandle.X || handle == GizmoHandle.Y || handle == GizmoHandle.Z)
            {
                var axis = handle == GizmoHandle.X ? new float3(1, 0, 0) : handle == GizmoHandle.Y ? new float3(0, 1, 0) : new float3(0, 0, 1);
                return TryAlong(from, origin, axis, out var a) && TryAlong(to, origin, axis, out var b) ? axis * (b - a) : float3.zero;
            }

            var forward = math.mul(camera.Rotation, new float3(0, 0, 1));
            var up = new float3(0, 1, 0);
            var normal = up;
            // An upright drag is read on a standing plane that faces the camera.
            if (upright) normal = math.normalizesafe(new float3(forward.x, 0, forward.z), forward);
            else if (math.abs(from.Direction.y) < Grazing || math.abs(to.Direction.y) < Grazing) normal = forward;
            if (!from.TryHitPlane(origin, normal, out var near) || !to.TryHitPlane(origin, normal, out var far)) return float3.zero;
            var moved = to.At(far) - from.At(near);
            return upright ? up * moved.y : moved;
        }

        // How far along a line through the origin the point closest to a ray lies.
        private static bool TryAlong(in Ray3D ray, float3 origin, float3 axis, out float along)
        {
            var offset = origin - ray.Origin;
            var shared = math.dot(axis, ray.Direction);
            var across = 1 - shared * shared;
            along = across < 1e-4f ? 0 : (shared * math.dot(ray.Direction, offset) - math.dot(axis, offset)) / across;
            return across >= 1e-4f;
        }

        private static void Closer(float2 start, float2 end, float2 point, GizmoHandle handle, ref float best, ref GizmoHandle found)
        {
            var arm = end - start;
            var along = math.saturate(math.dot(point - start, arm) / math.max(math.lengthsq(arm), 1e-6f));
            var distance = math.distance(point, start + arm * along);
            if (distance > best) return;
            best = distance;
            found = handle;
        }
    }
}

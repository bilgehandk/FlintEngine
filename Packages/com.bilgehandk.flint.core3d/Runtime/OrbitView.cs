using System;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Core3D
{
    /// <summary>
    /// A perspective camera that circles a point: what an editor turns with the mouse, and how a scene without a camera
    /// of its own is shown. A new one has to be given a distance.
    /// </summary>
    public struct OrbitView
    {
        /// <summary>The vertical field of view in radians, 30 degrees.</summary>
        public const float Fov = math.PI / 6;
        /// <summary>The steepest look from above or below, a little short of straight.</summary>
        public const float MaxPitch = 1.55f;
        /// <summary>The closest distance.</summary>
        public const float MinDistance = 0.1f;
        /// <summary>The farthest distance.</summary>
        public const float MaxDistance = 10000;

        /// <summary>The point in the middle of the view.</summary>
        public float3 Target;
        /// <summary>The turn about the upright axis in radians; 0 looks along +z.</summary>
        public float Yaw;
        /// <summary>How steeply it looks down, in radians; negative looks up.</summary>
        public float Pitch;
        /// <summary>How far from the target the camera stands.</summary>
        public float Distance;

        /// <summary>The camera that shows this view.</summary>
        public Camera3D Camera
        {
            get
            {
                var rotation = quaternion.EulerYXZ(Pitch, Yaw, 0);
                var position = Target - math.mul(rotation, new float3(0, 0, Distance));
                return Camera3D.Perspective(position, rotation, Fov, Distance * 0.02f, Distance * 20);
            }
        }

        /// <summary>Turns about the target: x about the upright axis, y further down.</summary>
        public void Orbit(float2 radians)
        {
            Yaw += radians.x;
            Pitch = math.clamp(Pitch + radians.y, -MaxPitch, MaxPitch);
        }

        /// <summary>Multiplies the distance; below one comes closer.</summary>
        public void Dolly(float factor)
        {
            if (factor > 0) Distance = math.clamp(Distance * factor, MinDistance, MaxDistance);
        }

        /// <summary>
        /// Moves the target so that what is at its distance follows a pointer that moved by this many pixels, to the right
        /// and down, over a view <paramref name="height"/> pixels high.
        /// </summary>
        public void Pan(float2 pixels, float height)
        {
            var unit = 2 * Distance * math.tan(Fov * 0.5f) / math.max(height, 1);
            Target -= math.mul(Camera.Rotation, new float3(pixels.x, -pixels.y, 0)) * unit;
        }

        /// <summary>Aims at the middle of a box and moves until all of it is seen at an aspect ratio of width / height.</summary>
        public void Frame(float3 min, float3 max, float aspect, float margin = 1.05f)
        {
            Target = (min + max) * 0.5f;
            // The ball around the box fits the narrower of the two fields of view; a single point shows its surroundings.
            var radius = math.max(math.length(max - min) * 0.5f, 0.5f);
            var tall = math.tan(Fov * 0.5f);
            var half = math.atan(math.min(tall, tall * math.max(aspect, 0.01f)));
            Distance = math.clamp(radius / math.sin(half) * margin, MinDistance, MaxDistance);
        }
    }

    /// <summary>The space the meshes of a world take.</summary>
    public static unsafe class MeshExtent
    {
        /// <summary>
        /// The box along the world axes around every mesh that has a position, turned and scaled as it is now. False when
        /// there is none.
        /// </summary>
        public static bool TryOf(World world, MeshTable table, out float3 min, out float3 max)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (table == null) throw new ArgumentNullException(nameof(table));
            min = float.MaxValue;
            max = float.MinValue;
            if (!world.TryStore<Mesh3D>(out var meshes) || !world.TryStore<Position3D>(out var positions)) return false;
            world.TryStore<Rotation3D>(out var rotations);
            world.TryStore<Scale3D>(out var scales);
            var view = meshes.View();
            var rotationView = rotations == null ? default : rotations.View();
            var scaleView = scales == null ? default : scales.View();
            var found = false;
            for (var i = 0; i < view.Count; i++)
            {
                var mesh = view.Data[i].Mesh;
                var entity = view.Entities[i];
                if ((uint)(mesh.Value - 1) >= (uint)table.Count || !positions.TryGet(entity, out var position)) continue;
                Transforms.Read(entity, rotationView, scaleView, out var rotation, out var scale);
                var bounds = table.Bounds(mesh);
                var turn = new float3x3(rotation);
                var center = position.Value + math.mul(turn, bounds.Center * scale);
                var size = bounds.Extents * math.abs(scale);
                var extents = math.abs(turn.c0) * size.x + math.abs(turn.c1) * size.y + math.abs(turn.c2) * size.z;
                min = math.min(min, center - extents);
                max = math.max(max, center + extents);
                found = true;
            }

            return found;
        }
    }
}

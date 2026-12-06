using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.Core3D;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>What a scene document says about one entity in space.</summary>
    public struct SpaceEntity
    {
        /// <summary>Where it is.</summary>
        public float3 Position;
        /// <summary>How it is turned.</summary>
        public quaternion Rotation;
        /// <summary>How large it is, per axis.</summary>
        public float3 Scale;
        /// <summary>The name of its mesh, or null.</summary>
        public string Mesh;
        /// <summary>The name of its material, or null for the default one.</summary>
        public string Material;
        /// <summary>The colour its material is multiplied with.</summary>
        public uint Color;
    }

    /// <summary>The 3D entities of a scene document: those with a flint3d.position.</summary>
    public static class SceneSpace
    {
        /// <summary>The component of the place.</summary>
        public const string PositionKey = "flint3d.position";
        /// <summary>The component of the turn.</summary>
        public const string RotationKey = "flint3d.rotation";
        /// <summary>The component of the size.</summary>
        public const string ScaleKey = "flint3d.scale";
        /// <summary>The component of the transform before a step.</summary>
        public const string PreviousKey = "flint3d.previous";
        /// <summary>The component of the mesh.</summary>
        public const string MeshKey = "flint3d.mesh";

        /// <summary>Whether any entity has a place in space.</summary>
        public static bool Has3D(SceneDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            foreach (var entity in document.Entities)
                if (entity.Component(PositionKey) != null) return true;
            return false;
        }

        /// <summary>The entity as the game would place it; false when it has no place in space.</summary>
        public static bool TryRead(SceneDocument document, int id, out SpaceEntity entity)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            entity = default;
            var position = document.Get(id, PositionKey, "Value");
            if (position == null) return false;
            entity.Position = Vector(position);
            entity.Rotation = Turn(document.Get(id, RotationKey, "Value"));
            var scale = document.Get(id, ScaleKey, "Value");
            entity.Scale = scale == null ? 1 : Vector(scale);
            entity.Mesh = document.Get(id, MeshKey, "Mesh")?.AsText();
            entity.Material = document.Get(id, MeshKey, "Material")?.AsText();
            entity.Color = document.Get(id, MeshKey, "Color")?.AsColor() ?? uint.MaxValue;
            return true;
        }

        /// <summary>The entity as <see cref="TryRead(SceneDocument, int, out SpaceEntity)"/>, posed when the pose is its own.</summary>
        public static bool TryRead(SceneDocument document, int id, ScenePose pose, out SpaceEntity entity)
        {
            if (!TryRead(document, id, out entity)) return false;
            if (pose != null && document.Find(id).Name == pose.Entity) pose.Place(ref entity);
            return true;
        }

        /// <summary>The entities whose position shows inside the screen rectangle, in file order.</summary>
        public static List<int> PickArea(SceneDocument document, in Camera3D camera, float2 size, float2 min, float2 max,
            Func<int, bool> hidden, ScenePose pose = null)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            var found = new List<int>();
            foreach (var entity in document.Entities)
            {
                if (hidden != null && hidden(entity.Id)) continue;
                if (!TryRead(document, entity.Id, pose, out var placed)) continue;
                if (Gizmo3D.TryProject(camera, size, placed.Position, out var at) && math.all(at >= min & at <= max)) found.Add(entity.Id);
            }

            return found;
        }

        internal static float3 Vector(SceneValue value)
        {
            var parts = value.AsVector(3);
            return new float3(parts[0], parts[1], parts[2]);
        }

        // As the scene compiler reads a turn: three angles in degrees or the four numbers of a quaternion.
        internal static quaternion Turn(SceneValue written)
        {
            if (written == null || written.IsNull) return quaternion.identity;
            if (IsAngles(written)) return quaternion.Euler(math.radians(Vector(written)));
            var parts = written.AsVector(4);
            var value = new float4(parts[0], parts[1], parts[2], parts[3]);
            return math.all(value == 0) ? quaternion.identity : new quaternion(value);
        }

        internal static bool IsAngles(SceneValue written) => written.Kind == SceneValueKind.Array && written.Items.Count == 3;
    }

    /// <summary>A drag of 3D entities in the scene view. Every call counts from where the drag started.</summary>
    public interface ISpaceDrag : IDisposable
    {
        /// <summary>Moves by a world distance, on multiples of <paramref name="snap"/> when above zero.</summary>
        void Move(float3 delta, float snap);

        /// <summary>Turns about the upright axis, in steps of <paramref name="snap"/> radians when above zero.</summary>
        void Turn(float radians, float snap);

        /// <summary>Multiplies the sizes.</summary>
        void Scale(float3 factor);
    }

    /// <summary>
    /// A drag in the 3D view that writes keys of a clip, as one undo step. Only what the drag has changed gets keys.
    /// </summary>
    public sealed class RecordSession3D : ISpaceDrag
    {
        private readonly TimelineDocument document;
        private readonly int clip;
        private readonly float time;
        private readonly float3 position, scale;
        private readonly float yaw;
        private readonly IDisposable gesture;
        private bool3 moved, sized;
        private bool turned;

        /// <summary>Starts a drag at <paramref name="time"/> seconds into a clip.</summary>
        public RecordSession3D(TimelineDocument document, int clip, float time)
        {
            this.document = document ?? throw new ArgumentNullException(nameof(document));
            this.clip = clip;
            this.time = time;
            position = new float3(Value(TimelineProperty.PositionX), Value(TimelineProperty.PositionY), Value(TimelineProperty.PositionZ));
            scale = new float3(Value(TimelineProperty.ScaleX), Value(TimelineProperty.ScaleY), Value(TimelineProperty.ScaleZ));
            yaw = Value(TimelineProperty.RotationY);
            gesture = document.Gesture("Record");
        }

        /// <inheritdoc />
        public void Move(float3 delta, float snap)
        {
            if (snap > 0) delta = math.round(delta / snap) * snap;
            moved |= delta != 0;
            var to = position + delta;
            if (moved.x) Key(TimelineProperty.PositionX, to.x);
            if (moved.y) Key(TimelineProperty.PositionY, to.y);
            if (moved.z) Key(TimelineProperty.PositionZ, to.z);
        }

        /// <inheritdoc />
        public void Turn(float radians, float snap)
        {
            if (snap > 0) radians = math.round(radians / snap) * snap;
            turned |= radians != 0;
            if (turned) Key(TimelineProperty.RotationY, yaw + math.degrees(radians));
        }

        /// <inheritdoc />
        public void Scale(float3 factor)
        {
            sized |= factor != 1;
            var to = scale * factor;
            if (sized.x) Key(TimelineProperty.ScaleX, to.x);
            if (sized.y) Key(TimelineProperty.ScaleY, to.y);
            if (sized.z) Key(TimelineProperty.ScaleZ, to.z);
        }

        /// <summary>Ends the drag.</summary>
        public void Dispose() => gesture.Dispose();

        private float Value(TimelineProperty property) => document.ValueAt(clip, property, time);
        private void Key(TimelineProperty property, float value) => document.SetKey(clip, property, time, value);
    }

    /// <summary>
    /// Moving, turning or scaling the selected 3D entities with the pointer, as one undo step. Every call counts from
    /// where the drag started.
    /// </summary>
    public sealed class SpaceTransform : ISpaceDrag
    {
        private sealed class Target
        {
            public int Id;
            public float3 Position;
            public float3? Previous;
            public bool HadRotation, HadScale;
            // What the file held, null for a field it leaves out.
            public SceneValue Rotation, Scale;
            public quaternion Turned;
            public float3 Size;
        }

        private readonly SceneDocument document;
        private readonly List<Target> targets = new List<Target>();
        private readonly IDisposable gesture;

        /// <summary>Starts a drag; entities without a place in space are left out.</summary>
        public SpaceTransform(SceneDocument document, IEnumerable<int> ids)
        {
            this.document = document ?? throw new ArgumentNullException(nameof(document));
            if (ids == null) throw new ArgumentNullException(nameof(ids));
            foreach (var id in ids)
            {
                if (!SceneSpace.TryRead(document, id, out var read)) continue;
                var entity = document.Find(id);
                var rotation = entity.Component(SceneSpace.RotationKey);
                var scale = entity.Component(SceneSpace.ScaleKey);
                var previous = document.Get(id, SceneSpace.PreviousKey, "Position");
                targets.Add(new Target
                {
                    Id = id, Position = read.Position, Turned = read.Rotation, Size = read.Scale,
                    Previous = previous == null ? (float3?)null : SceneSpace.Vector(previous),
                    HadRotation = rotation != null, Rotation = rotation?.Written("Value"),
                    HadScale = scale != null, Scale = scale?.Written("Value"),
                });
            }

            gesture = document.Gesture("Transform");
        }

        /// <summary>Moves by a world distance. The first entity snaps along the axes that moved; the others follow it.</summary>
        public void Move(float3 delta, float snap)
        {
            if (targets.Count == 0) return;
            var anchor = targets[0].Position;
            // An axis the pointer did not move along has not asked for snapping either.
            var applied = math.select(Snap(anchor + delta, snap) - anchor, float3.zero, delta == 0);
            document.Change("Move", edit =>
            {
                foreach (var target in targets)
                {
                    Place(edit, target.Id, SceneSpace.PositionKey, "Value", target.Position + applied);
                    if (target.Previous is float3 previous) Place(edit, target.Id, SceneSpace.PreviousKey, "Position", previous + applied);
                }
            });
        }

        /// <summary>Turns each entity about its own upright axis, in steps of <paramref name="snap"/> radians when above zero.</summary>
        public void Turn(float radians, float snap)
        {
            if (snap > 0) radians = math.round(radians / snap) * snap;
            document.Change("Turn", edit =>
            {
                foreach (var target in targets)
                {
                    if (radians == 0)
                    {
                        Restore(edit, target.Id, SceneSpace.RotationKey, target.HadRotation, target.Rotation);
                        continue;
                    }

                    SceneValue value;
                    if (target.Rotation == null || SceneSpace.IsAngles(target.Rotation))
                    {
                        // Angles are applied z, x, then y: a turn about the upright axis only adds to the middle one.
                        var angles = target.Rotation == null ? float3.zero : SceneSpace.Vector(target.Rotation);
                        angles.y = math.round((angles.y + math.degrees(radians)) * 1000) / 1000;
                        value = SceneValue.Vector(angles.x, angles.y, angles.z);
                    }
                    else
                    {
                        var turned = math.mul(quaternion.RotateY(radians), target.Turned).value;
                        turned = math.round(turned * 1000000) / 1000000;
                        value = SceneValue.Vector(turned.x, turned.y, turned.z, turned.w);
                    }

                    Write(edit, target.Id, SceneSpace.RotationKey, value);
                }
            });
        }

        /// <summary>Multiplies the sizes.</summary>
        public void Scale(float3 factor)
        {
            document.Change("Scale", edit =>
            {
                foreach (var target in targets)
                {
                    if (math.all(factor == 1))
                    {
                        Restore(edit, target.Id, SceneSpace.ScaleKey, target.HadScale, target.Scale);
                        continue;
                    }

                    var size = Snap(target.Size * factor, 0);
                    Write(edit, target.Id, SceneSpace.ScaleKey, SceneValue.Vector(size.x, size.y, size.z));
                }
            });
        }

        /// <summary>Ends the drag.</summary>
        public void Dispose() => gesture.Dispose();

        private static float3 Snap(float3 value, float step) =>
            step > 0 ? math.round(value / step) * step : math.round(value * 10000) / 10000;

        private void Place(SceneEdit edit, int id, string key, string field, float3 value)
        {
            if (math.any(SceneSpace.Vector(document.Get(id, key, field)) != value))
                edit.Set(id, key, field, SceneValue.Vector(value.x, value.y, value.z));
        }

        private void Write(SceneEdit edit, int id, string key, SceneValue value)
        {
            var component = document.Find(id).Component(key);
            if (component == null) edit.AddComponent(id, key);
            else if (value.Equals(component.Written("Value"))) return;
            edit.Set(id, key, "Value", value);
        }

        // Back to what the drag found.
        private void Restore(SceneEdit edit, int id, string key, bool had, SceneValue written)
        {
            var component = document.Find(id).Component(key);
            if (component == null) return;
            if (!had) edit.RemoveComponent(id, key);
            else if (written == null)
            {
                if (component.Written("Value") != null) edit.Reset(id, key, "Value");
            }
            else if (!written.Equals(component.Written("Value"))) edit.Set(id, key, "Value", written);
        }
    }
}

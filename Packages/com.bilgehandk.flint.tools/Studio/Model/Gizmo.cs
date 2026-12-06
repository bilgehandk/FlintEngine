using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>What dragging a handle does to the selected entities.</summary>
    public enum GizmoMode
    {
        /// <summary>No handles.</summary>
        None,
        /// <summary>Arrows that move along an axis, and a square that moves freely.</summary>
        Move,
        /// <summary>A ring that turns sprites.</summary>
        Rotate,
        /// <summary>Arms that scale sprites along an axis, and a square that scales both.</summary>
        Scale,
    }

    /// <summary>A part of a gizmo.</summary>
    public enum GizmoHandle
    {
        /// <summary>No part.</summary>
        None,
        /// <summary>The horizontal arm.</summary>
        X,
        /// <summary>The vertical arm.</summary>
        Y,
        /// <summary>The square at the origin.</summary>
        Both,
        /// <summary>The ring.</summary>
        Ring,
        /// <summary>The arm into depth, which only 3D has.</summary>
        Z,
    }

    /// <summary>
    /// The shape of the handles, in screen pixels with y growing downwards: they keep their size at any zoom.
    /// </summary>
    public static class Gizmo
    {
        /// <summary>Length of the arms.</summary>
        public const float Arm = 70;
        /// <summary>Radius of the ring.</summary>
        public const float Radius = 60;
        /// <summary>Half the side of the square at the origin.</summary>
        public const float Square = 10;
        internal const float Reach = 8;

        /// <summary>The part of the gizmo at <paramref name="origin"/> that lies under <paramref name="pointer"/>.</summary>
        public static GizmoHandle Hit(GizmoMode mode, float2 origin, float2 pointer)
        {
            if (mode == GizmoMode.None) return GizmoHandle.None;
            var offset = pointer - origin;
            if (mode == GizmoMode.Rotate)
                return math.abs(math.length(offset) - Radius) <= Reach ? GizmoHandle.Ring : GizmoHandle.None;
            if (math.cmax(math.abs(offset)) <= Square) return GizmoHandle.Both;
            if (offset.x > 0 && offset.x <= Arm + Reach && math.abs(offset.y) <= Reach) return GizmoHandle.X;
            if (offset.y < 0 && offset.y >= -Arm - Reach && math.abs(offset.x) <= Reach) return GizmoHandle.Y;
            return GizmoHandle.None;
        }
    }

    /// <summary>
    /// Turning or scaling the sprites of the selected entities with a handle, each around its own position, as one undo
    /// step.
    /// </summary>
    public sealed class TransformSession : IDisposable
    {
        private const string Key = "flint.sprite";
        // Closer to the origin than this the pointer says nothing about a factor.
        private const float Smallest = 4;

        private readonly SceneDocument document;
        private readonly GizmoMode mode;
        private readonly GizmoHandle handle;
        private readonly List<(int id, float rotation, float2 scale)> targets = new List<(int, float, float2)>();
        private readonly IDisposable gesture;

        /// <summary>Starts dragging a handle; entities without a sprite are left out.</summary>
        public TransformSession(SceneDocument document, IEnumerable<int> ids, GizmoMode mode, GizmoHandle handle)
        {
            this.document = document ?? throw new ArgumentNullException(nameof(document));
            this.mode = mode;
            this.handle = handle;
            foreach (var id in ids)
            {
                if (document.Find(id)?.Component(Key) == null) continue;
                var scale = document.Get(id, Key, "Scale").AsVector(2);
                targets.Add((id, (float)document.Get(id, Key, "Rotation").AsNumber(), new float2(scale[0], scale[1])));
            }

            gesture = document.Gesture(mode == GizmoMode.Rotate ? "Rotate" : "Scale");
        }

        /// <summary>
        /// Applies the drag from the screen point <paramref name="from"/> to <paramref name="to"/> for a gizmo at
        /// <paramref name="origin"/>. A turn lands on multiples of <paramref name="snap"/> radians when that is above 0.
        /// </summary>
        public void Update(float2 origin, float2 from, float2 to, float snap)
        {
            if (targets.Count == 0) return;
            var turn = Turn(origin, from, to);
            var factor = Factor(handle, origin, from, to);
            document.Change(mode == GizmoMode.Rotate ? "Rotate" : "Scale", edit =>
            {
                foreach (var (id, rotation, scale) in targets)
                {
                    if (mode == GizmoMode.Rotate)
                    {
                        var angle = rotation + turn;
                        if (snap > 0) angle = math.round(angle / snap) * snap;
                        edit.Set(id, Key, "Rotation", SceneValue.Number(Rounded(angle)));
                    }
                    else
                    {
                        var grown = scale * factor;
                        edit.Set(id, Key, "Scale", SceneValue.Vector(Rounded(grown.x), Rounded(grown.y)));
                    }
                }
            });
        }

        /// <summary>Ends the drag.</summary>
        public void Dispose() => gesture.Dispose();

        // The counter clockwise angle between the two screen points as seen from the origin, the short way round.
        internal static float Turn(float2 origin, float2 from, float2 to)
        {
            var turn = Angle(origin, to) - Angle(origin, from);
            if (turn > math.PI) turn -= 2 * math.PI;
            else if (turn < -math.PI) turn += 2 * math.PI;
            return turn;
        }

        private static float Angle(float2 origin, float2 point) => math.atan2(origin.y - point.y, point.x - origin.x);

        internal static float2 Factor(GizmoHandle handle, float2 origin, float2 from, float2 to)
        {
            if (handle == GizmoHandle.Both)
            {
                var length = math.distance(origin, from);
                return length < Smallest ? 1 : math.distance(origin, to) / length;
            }

            var axis = handle == GizmoHandle.X ? 0 : 1;
            var start = from[axis] - origin[axis];
            var factor = new float2(1, 1);
            if (math.abs(start) >= Smallest) factor[axis] = (to[axis] - origin[axis]) / start;
            return factor;
        }

        // Four places are finer than a pixel and keep the file readable.
        private static float Rounded(float value) => math.round(value * 10000) / 10000;
    }

    /// <summary>
    /// Dragging a handle while recording: instead of changing the scene, it writes keys at the playhead of a clip, as
    /// one undo step.
    /// </summary>
    public sealed class RecordSession : IDisposable
    {
        private readonly TimelineDocument document;
        private readonly int clip;
        private readonly float time;
        private readonly GizmoMode mode;
        private readonly GizmoHandle handle;
        private readonly float2 position, scale;
        private readonly float rotation;
        private readonly IDisposable gesture;
        private readonly Frame2D? parent;

        /// <summary>
        /// Starts dragging a handle at <paramref name="time"/> seconds into a clip. The keys of a child are written
        /// within <paramref name="parent"/>, the frame of its parent.
        /// </summary>
        public RecordSession(TimelineDocument document, int clip, float time, GizmoMode mode, GizmoHandle handle, Frame2D? parent = null)
        {
            this.parent = parent;
            this.document = document ?? throw new ArgumentNullException(nameof(document));
            this.clip = clip;
            this.time = time;
            this.mode = mode;
            this.handle = handle;
            position = new float2(Value(TimelineProperty.PositionX), Value(TimelineProperty.PositionY));
            scale = new float2(Value(TimelineProperty.ScaleX), Value(TimelineProperty.ScaleY));
            rotation = Value(TimelineProperty.RotationZ);
            gesture = document.Gesture("Record");
        }

        /// <summary>
        /// Applies the drag from the screen point <paramref name="from"/> to <paramref name="to"/>, which is
        /// <paramref name="moved"/> in the world, for a gizmo at <paramref name="origin"/>. A move or a turn lands on
        /// multiples of <paramref name="snap"/> world units or radians when that is above 0.
        /// </summary>
        public void Update(float2 origin, float2 from, float2 to, float2 moved, float snap)
        {
            if (mode == GizmoMode.Move)
            {
                if (snap > 0) moved = math.round(moved / snap) * snap;
                var along = new bool2(handle != GizmoHandle.Y, handle != GizmoHandle.X);
                if (parent is Frame2D frame)
                {
                    moved = frame.ToLocal(new Frame2D(frame.Position + moved, 0, 1)).Position;
                    // A turned parent spreads a straight drag over both of the child's axes.
                    along |= math.abs(moved) > 1e-5f;
                }

                if (along.x) Key(TimelineProperty.PositionX, position.x + moved.x);
                if (along.y) Key(TimelineProperty.PositionY, position.y + moved.y);
            }
            else if (mode == GizmoMode.Rotate)
            {
                var turn = TransformSession.Turn(origin, from, to);
                if (snap > 0) turn = math.round(turn / snap) * snap;
                if (parent is Frame2D frame && frame.Scale.x * frame.Scale.y < 0) turn = -turn;
                Key(TimelineProperty.RotationZ, rotation + math.degrees(turn));
            }
            else if (mode == GizmoMode.Scale)
            {
                var grown = scale * TransformSession.Factor(handle, origin, from, to);
                if (handle != GizmoHandle.Y) Key(TimelineProperty.ScaleX, grown.x);
                if (handle != GizmoHandle.X) Key(TimelineProperty.ScaleY, grown.y);
            }
        }

        /// <summary>Ends the drag.</summary>
        public void Dispose() => gesture.Dispose();

        private float Value(TimelineProperty property) => document.ValueAt(clip, property, time);
        private void Key(TimelineProperty property, float value) => document.SetKey(clip, property, time, value);
    }
}

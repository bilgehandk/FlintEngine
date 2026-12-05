using System;
using System.Collections.Generic;
using System.Linq;
using Flint.Core3D;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    // The scene view while it shows space: the right button orbits, the middle one pans, the wheel comes closer, a click
    // selects, dragging an entity moves the selection over the ground (with Shift up and down) and the handles move,
    // turn and scale.
    internal sealed class SpaceView
    {
        private const float DragStart = 4;
        private const float MarkerPixels = 8;
        private const float OrbitSpeed = 0.01f;
        private const float TurnSnap = math.PI / 12;
        private const float SizeSnap = 0.25f;
        private const float SmallestSize = 0.05f;
        private const float StartPitch = 0.6f;
        private const int GridPieces = 20;
        private const int MostLines = 40;

        private enum Mode { Idle, Orbit, Pan, Pressed, Move, Turn, Scale, Area }

        private readonly SceneViewPanel panel;
        private readonly Func<ScenePreview> preview;
        private readonly float3[] corners = new float3[8];
        private ISpaceDrag transform;
        private GizmoHandle handle;
        private float3 origin;
        private GizmoArms arms;
        private float2 pressed;
        private float2 current;
        private Mode mode;
        private bool unframed = true;

        public OrbitView Orbit = new OrbitView { Pitch = StartPitch, Distance = 12 };

        public SpaceView(SceneViewPanel panel, Func<ScenePreview> preview)
        {
            this.panel = panel;
            this.preview = preview;
        }

        private StudioSession Session => panel.Session;
        // The picture of space, showing what the animator shows.
        private SpacePreview Shown
        {
            get
            {
                var space = preview().Space;
                space.Posing = panel.Posing;
                return space;
            }
        }
        private float2 Size => new float2(panel.contentRect.width, panel.contentRect.height);
        private Camera3D Camera => Orbit.Camera;

        public int MeshesShown => preview()?.Space.InstanceCount ?? 0;

        // Looks at the whole of the next scene from the usual side.
        public void Reset()
        {
            Orbit = new OrbitView { Pitch = StartPitch, Distance = 12 };
            unframed = true;
        }

        public RenderTexture Render(int width, int height)
        {
            if (unframed)
            {
                unframed = false;
                Frame(false);
            }

            return Shown.Render(Session.Document, Camera, width, height, Session.IsHidden);
        }

        public void Frame(bool selectionOnly)
        {
            if (Session == null || preview() == null) return;
            var chosen = selectionOnly && Session.Selection.Count > 0
                ? Session.Selection : Session.Document.Entities.Select(e => e.Id).Where(id => !Session.IsHidden(id)).ToList();
            var size = Size;
            if (Shown.TryExtent(Session.Document, chosen, out var min, out var max))
                Orbit.Frame(min, max, size.y > 0 ? size.x / size.y : 1);
        }

        public void Wheel(float delta) => Orbit.Dolly(Mathf.Pow(1.08f, Mathf.Clamp(delta, -6, 6)));

        public void Down(PointerDownEvent e)
        {
            if (mode != Mode.Idle) return;
            pressed = current = (Vector2)e.localPosition;
            if (e.button == 2 || e.button == 1 && e.shiftKey)
            {
                mode = Mode.Pan;
                return;
            }

            if (e.button == 1 || e.altKey)
            {
                mode = Mode.Orbit;
                return;
            }

            if (panel.Tool.IsTile())
            {
                panel.Refuse("Tiles are 2D: switch off 3D to paint them.");
                return;
            }

            if (BeginHandle()) return;
            var hit = Shown.Pick(Session.Document, Camera, Size, pressed, MarkerPixels, Session.IsHidden);
            if (e.shiftKey || e.actionKey)
            {
                if (hit >= 0) Session.Toggle(hit);
                mode = hit >= 0 ? Mode.Idle : Mode.Area;
            }
            else if (hit >= 0)
            {
                if (!Session.Selection.Contains(hit)) Session.Select(hit);
                // The entity under the pointer leads, so it is the one that snaps.
                SceneSpace.TryRead(Session.Document, hit, panel.Posing, out var lead);
                origin = lead.Position;
                handle = GizmoHandle.Both;
                mode = Mode.Pressed;
            }
            else
            {
                Session.Select();
                mode = Mode.Area;
            }
        }

        public void Move(PointerMoveEvent e)
        {
            if (Session == null) return;
            float2 at = (Vector2)e.localPosition;
            Hover(at);
            if (mode == Mode.Idle) return;
            if (mode == Mode.Orbit || mode == Mode.Pan)
            {
                var moved = at - current;
                current = at;
                if (mode == Mode.Orbit) Orbit.Orbit(moved * OrbitSpeed);
                else Orbit.Pan(moved, Size.y);
                panel.Redraw();
                return;
            }

            current = at;
            if (mode == Mode.Pressed && math.distance(at, pressed) > DragStart)
            {
                var leader = Shown.Pick(Session.Document, Camera, Size, pressed, MarkerPixels, Session.IsHidden);
                transform = Begin(Session.Selection.OrderBy(id => id == leader ? 0 : 1));
                mode = Mode.Move;
            }

            var snap = panel.Snapping(e.actionKey);
            if (mode == Mode.Move)
                transform.Move(Gizmo3D.Drag(Camera, Size, origin, handle, pressed, at, e.shiftKey && handle == GizmoHandle.Both), snap);
            else if (mode == Mode.Turn) transform.Turn(Turned(at), snap > 0 ? TurnSnap : 0);
            else if (mode == Mode.Scale) transform.Scale(Factor(at, snap > 0));
            panel.Repaint();
        }

        public void Up(float2 at)
        {
            if (mode != Mode.Area || math.distance(current, pressed) <= DragStart) return;
            var found = SceneSpace.PickArea(Session.Document, Camera, Size, math.min(pressed, current), math.max(pressed, current),
                Session.IsHidden, panel.Posing);
            Session.Select(Session.Selection.Concat(found).Distinct().ToArray());
        }

        public void Finish()
        {
            transform?.Dispose();
            transform = null;
            mode = Mode.Idle;
        }

        // The point of the ground in the middle of the view, which new entities are put on.
        public float3 Looked => new float3(Orbit.Target.x, 0, Orbit.Target.z);

        // The point of the ground under a point of the panel, or the one looked at where the pointer misses the ground.
        public float3 GroundAt(float2 at)
        {
            if (!(Size.x > 0 && Size.y > 0)) return Looked;
            var ray = Gizmo3D.Ray(Camera, Size, at);
            return ray.TryHitPlane(float3.zero, new float3(0, 1, 0), out var distance) ? ray.At(distance) : Looked;
        }

        private void Hover(float2 at)
        {
            var ground = GroundAt(at);
            panel.Hover($"x {ground.x:0.00}   z {ground.z:0.00}");
        }

        // Where the handles sit: on the first selected entity that has a place in space.
        private bool TryGizmo(out float3 at, out GizmoArms found)
        {
            at = default;
            found = default;
            if (Session == null || panel.Tool.Handles() == GizmoMode.None) return false;
            foreach (var id in Session.Selection)
            {
                if (!SceneSpace.TryRead(Session.Document, id, panel.Posing, out var placed)) continue;
                at = placed.Position;
                return Gizmo3D.TryArms(Camera, Size, at, out found);
            }

            return false;
        }

        private bool BeginHandle()
        {
            if (!TryGizmo(out var at, out var shown)) return false;
            var hit = Gizmo3D.Hit(panel.Tool.Handles(), shown, pressed);
            if (hit == GizmoHandle.None) return false;
            origin = at;
            arms = shown;
            handle = hit;
            transform = Begin(Session.Selection);
            mode = panel.Tool == SceneTool.Move ? Mode.Move : panel.Tool == SceneTool.Rotate ? Mode.Turn : Mode.Scale;
            return true;
        }

        // A drag of these entities: keys of the clip when the animator records one of them, else the scene itself.
        private ISpaceDrag Begin(IEnumerable<int> ids)
        {
            foreach (var id in ids)
            {
                var recording = panel.SpaceRecorder?.Invoke(id);
                if (recording != null) return recording;
            }

            return new SpaceTransform(Session.Document, ids);
        }

        // The angle the pointer went round the origin; seen from below, a turn goes the other way on screen.
        private float Turned(float2 at)
        {
            var from = pressed - arms.Center;
            var to = at - arms.Center;
            var angle = math.atan2(from.x * to.y - from.y * to.x, math.dot(from, to));
            return Orbit.Pitch < 0 ? -angle : angle;
        }

        // Dragging an arm by its own length doubles that size; the square scales all of them.
        private float3 Factor(float2 at, bool snap)
        {
            var moved = at - pressed;
            float amount;
            if (handle == GizmoHandle.Both) amount = 1 + (moved.x - moved.y) / (2 * Gizmo.Arm);
            else
            {
                var arm = (handle == GizmoHandle.X ? arms.X : handle == GizmoHandle.Y ? arms.Y : arms.Z) - arms.Center;
                amount = 1 + math.dot(moved, arm) / math.max(math.lengthsq(arm), 1);
            }

            if (snap) amount = math.round(amount / SizeSnap) * SizeSnap;
            amount = math.max(amount, SmallestSize);
            if (handle == GizmoHandle.Both) return amount;
            return new float3(handle == GizmoHandle.X ? amount : 1, handle == GizmoHandle.Y ? amount : 1, handle == GizmoHandle.Z ? amount : 1);
        }

        public void Paint(Painter2D painter)
        {
            if (Session == null || preview() == null) return;
            if (panel.Grid) PaintGrid(painter);
            var space = Shown;
            foreach (var entity in Session.Document.Entities)
            {
                var selected = Session.Selection.Contains(entity.Id);
                if (!selected && Session.IsHidden(entity.Id)) continue;
                if (!SceneSpace.TryRead(Session.Document, entity.Id, panel.Posing, out var placed)) continue;
                var boxed = space.TryCorners(Session.Document, entity.Id, corners);
                if (!selected && boxed) continue;
                painter.strokeColor = selected ? new Color(1, 0.55f, 0.2f) : new Color(0.55f, 0.7f, 1, 0.7f);
                painter.lineWidth = selected ? 2 : 1;
                if (boxed)
                {
                    // Every edge joins two corners that differ in one bit.
                    for (var i = 0; i < 8; i++)
                    for (var bit = 1; bit < 8; bit <<= 1)
                        if ((i & bit) == 0) Segment(painter, corners[i], corners[i | bit]);
                }
                else if (Gizmo3D.TryProject(Camera, Size, placed.Position, out var at))
                {
                    Stroke(painter, at - new float2(MarkerPixels, 0), at + new float2(MarkerPixels, 0));
                    Stroke(painter, at - new float2(0, MarkerPixels), at + new float2(0, MarkerPixels));
                }
            }

            PaintGizmo(painter);
            if (mode != Mode.Area) return;
            painter.strokeColor = new Color(1, 1, 1, 0.8f);
            painter.lineWidth = 1;
            Stroke(painter, pressed, new float2(current.x, pressed.y));
            Stroke(painter, new float2(current.x, pressed.y), current);
            Stroke(painter, current, new float2(pressed.x, current.y));
            Stroke(painter, new float2(pressed.x, current.y), pressed);
        }

        // Lines on the level ground around the middle of the view.
        private void PaintGrid(Painter2D painter)
        {
            var step = panel.SnapStep > 0 ? math.max(panel.SnapStep, 0.25f) : 1;
            var reach = math.clamp(Orbit.Distance, 5, 5000);
            while (2 * reach / step > MostLines) step *= 2;
            var middle = math.round(Orbit.Target.xz / step) * step;
            var count = (int)math.ceil(reach / step);
            painter.lineWidth = 1;
            for (var i = -count; i <= count; i++)
            {
                var x = middle.x + i * step;
                var z = middle.y + i * step;
                painter.strokeColor = new Color(1, 1, 1, math.abs(x) < step / 2 ? 0.3f : 0.07f);
                Ground(painter, new float3(x, 0, middle.y - count * step), new float3(x, 0, middle.y + count * step));
                painter.strokeColor = new Color(1, 1, 1, math.abs(z) < step / 2 ? 0.3f : 0.07f);
                Ground(painter, new float3(middle.x - count * step, 0, z), new float3(middle.x + count * step, 0, z));
            }
        }

        // In pieces, so that the part of a long line in front of the camera shows although the rest is behind it.
        private void Ground(Painter2D painter, float3 from, float3 to)
        {
            for (var i = 0; i < GridPieces; i++)
                Segment(painter, math.lerp(from, to, (float)i / GridPieces), math.lerp(from, to, (float)(i + 1) / GridPieces));
        }

        private void PaintGizmo(Painter2D painter)
        {
            if (!TryGizmo(out _, out var shown)) return;
            var yellow = new Color(1, 0.82f, 0.28f);
            painter.lineWidth = 3;
            if (panel.Tool == SceneTool.Rotate)
            {
                painter.strokeColor = yellow;
                painter.BeginPath();
                painter.Arc((Vector2)shown.Center, Gizmo.Radius, 0, 360);
                painter.Stroke();
                return;
            }

            Arm(painter, shown.Center, shown.X, new Color(0.95f, 0.33f, 0.31f));
            Arm(painter, shown.Center, shown.Y, new Color(0.45f, 0.85f, 0.36f));
            Arm(painter, shown.Center, shown.Z, new Color(0.34f, 0.6f, 0.98f));
            painter.fillColor = new Color(yellow.r, yellow.g, yellow.b, 0.85f);
            Square(painter, shown.Center, Gizmo.Square);
        }

        private void Arm(Painter2D painter, float2 center, float2 end, Color color)
        {
            painter.strokeColor = painter.fillColor = color;
            Stroke(painter, center, end);
            var direction = math.normalizesafe(end - center);
            if (panel.Tool == SceneTool.Scale)
            {
                Square(painter, end, 5);
                return;
            }

            var side = new float2(-direction.y, direction.x) * 6;
            painter.BeginPath();
            painter.MoveTo((Vector2)(end + direction * 9));
            painter.LineTo((Vector2)(end - direction * 3 + side));
            painter.LineTo((Vector2)(end - direction * 3 - side));
            painter.ClosePath();
            painter.Fill();
        }

        private static void Square(Painter2D painter, float2 center, float half)
        {
            painter.BeginPath();
            painter.MoveTo((Vector2)(center + new float2(-half, -half)));
            painter.LineTo((Vector2)(center + new float2(half, -half)));
            painter.LineTo((Vector2)(center + new float2(half, half)));
            painter.LineTo((Vector2)(center + new float2(-half, half)));
            painter.ClosePath();
            painter.Fill();
        }

        private void Segment(Painter2D painter, float3 from, float3 to)
        {
            if (Gizmo3D.TryProject(Camera, Size, from, out var a) && Gizmo3D.TryProject(Camera, Size, to, out var b)) Stroke(painter, a, b);
        }

        private static void Stroke(Painter2D painter, float2 a, float2 b)
        {
            painter.BeginPath();
            painter.MoveTo((Vector2)a);
            painter.LineTo((Vector2)b);
            painter.Stroke();
        }
    }
}

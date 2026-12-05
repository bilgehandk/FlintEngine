using System;
using System.Linq;
using Unity.Mathematics;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>What the left mouse button does in the scene view.</summary>
    internal enum SceneTool
    {
        Select,
        Move,
        Rotate,
        Scale,
        Paint,
        Erase,
        Rectangle,
        Fill,
    }

    internal static class SceneTools
    {
        /// <summary>Whether the tool works on the tiles; the others work on entities.</summary>
        public static bool IsTile(this SceneTool tool) => tool >= SceneTool.Paint;

        /// <summary>The handles the tool shows on the selection.</summary>
        public static GizmoMode Handles(this SceneTool tool) =>
            tool == SceneTool.Move ? GizmoMode.Move : tool == SceneTool.Rotate ? GizmoMode.Rotate
            : tool == SceneTool.Scale ? GizmoMode.Scale : GizmoMode.None;
    }

    /// <summary>
    /// The scene view. Wheel zooms at the pointer, right or middle drag pans, click selects (Shift or ⌘ adds), dragging a
    /// selected entity moves the selection, dragging empty space selects an area.
    /// </summary>
    internal sealed class SceneViewPanel : VisualElement
    {
        private const float DragStart = 4;
        private const float MarkerPixels = 8;
        private const float SmallestFrame = 3;
        // What snapping means for the moment when it is switched off and the action key asks for it.
        private const float MomentarySnap = 0.5f;
        private const float TurnSnap = math.PI / 12;

        private readonly Image image = new Image { scaleMode = ScaleMode.StretchToFill };
        private readonly VisualElement overlay = new VisualElement();
        private readonly Func<ScenePreview> preview;
        private readonly Action<string> hover;
        private StudioSession session;
        private DragSession drag;
        private TransformSession transforming;
        private RecordSession recording;
        private GizmoHandle handle;
        private float2 gizmoOrigin;
        private float2 pressed;
        private float2 current;
        private Mode mode;
        private IDisposable stroke;
        private int2 lastCell;
        private int2 hoverCell;
        private bool erasing;
        private readonly Label screenLabel = new Label { name = "screen-label", pickingMode = PickingMode.Ignore };
        private bool landscape;
        private float viewHeight = 16;
        private bool threeD;
        /// <summary>The half height at which the zoom reads 100%: how a scene opens.</summary>
        public const float DefaultHalfHeight = 16;
        private const float ZoomStep = 1.25f;
        private readonly VisualElement zoomBar = new VisualElement { name = "zoom-bar" };
        private readonly Button zoomReset;

        private enum Mode { Idle, Pan, Pressed, Move, Area, Stroke, Box, Transform, Record }

        public SceneViewPanel(Func<ScenePreview> preview, Action<string> hover)
        {
            this.preview = preview;
            this.hover = hover;
            Space = new SpaceView(this, preview);
            AddToClassList("viewport");
            focusable = true;
            Fill(image);
            Fill(overlay);
            overlay.generateVisualContent += Paint;
            Add(image);
            Add(overlay);
            screenLabel.AddToClassList("screen-label");
            screenLabel.style.display = DisplayStyle.None;
            Add(screenLabel);
            zoomBar.AddToClassList("zoom-bar");
            // A press on the bar is not a press on the scene.
            zoomBar.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            zoomBar.Add(new Button(() => Zoom(ZoomStep)) { name = "zoom-out", text = "−", tooltip = "Zoom out" });
            zoomReset = new Button(() => Zoom(DefaultHalfHeight / Viewport.HalfHeight))
                { name = "zoom-reset", tooltip = "Back to 100%, which shows 32 units from top to bottom" };
            zoomBar.Add(zoomReset);
            zoomBar.Add(new Button(() => Zoom(1 / ZoomStep)) { name = "zoom-in", text = "+", tooltip = "Zoom in" });
            Add(zoomBar);
            RegisterCallback<GeometryChangedEvent>(_ => Redraw());
            RegisterCallback<WheelEvent>(e =>
            {
                if (ThreeD) Space.Wheel(e.delta.y);
                else Viewport.ZoomAt(e.localMousePosition, Mathf.Pow(1.08f, Mathf.Clamp(e.delta.y, -6, 6)));
                Redraw();
                e.StopPropagation();
            });
            RegisterCallback<PointerDownEvent>(Down);
            RegisterCallback<PointerMoveEvent>(Move);
            RegisterCallback<PointerUpEvent>(Up);
            RegisterCallback<PointerCaptureOutEvent>(_ => Finish());
        }

        /// <summary>The right button was clicked, not dragged: at a position of the window and of this view.</summary>
        public event Action<Vector2, Vector2> ContextRequested;

        // Zooms about the middle; a factor below one is closer.
        private void Zoom(float factor)
        {
            Viewport.ZoomAt(Viewport.Size * 0.5f, factor);
            Redraw();
        }

        private void ShowZoom()
        {
            zoomBar.style.display = ThreeD ? DisplayStyle.None : DisplayStyle.Flex;
            zoomReset.text = $"{Mathf.RoundToInt(100 * DefaultHalfHeight / Viewport.HalfHeight)}%";
        }

        /// <summary>Raised after the picture was drawn again, also by panning and zooming.</summary>
        public event Action Redrawn;

        public SceneViewport Viewport { get; } = new SceneViewport();

        /// <summary>The view of space, shown while <see cref="ThreeD"/> is on.</summary>
        public SpaceView Space { get; }

        /// <summary>Whether the view shows the 3D entities from a camera that orbits, instead of the flat scene.</summary>
        public bool ThreeD
        {
            get => threeD;
            set
            {
                if (threeD == value) return;
                Finish();
                threeD = value;
                ShowZoom();
                PlaceScreenLabel();
                Redraw();
            }
        }

        /// <summary>The picture under the overlay.</summary>
        public Texture Picture => image.image;

        internal StudioSession Session => session;
        internal void Refuse(string message) => Refused?.Invoke(message);
        internal void Hover(string text) => hover(text);
        internal void Repaint() => overlay.MarkDirtyRepaint();
        public float SnapStep { get; set; }
        /// <summary>How the animator shows an entity right now, or null.</summary>
        public Func<ScenePose> Pose { get; set; }
        /// <summary>A drag that writes keys instead of moving the entity, or null when it is not being recorded.</summary>
        public Func<int, GizmoMode, GizmoHandle, RecordSession> Recorder { get; set; }
        /// <summary>Like <see cref="Recorder"/> for a drag in space.</summary>
        public Func<int, ISpaceDrag> SpaceRecorder { get; set; }
        internal ScenePose Posing => Pose?.Invoke();
        public bool Grid { get; set; } = true;
        public SceneTool Tool { get; set; }
        /// <summary>The tile kind painted by the tile tools.</summary>
        public int Brush { get; set; }
        /// <summary>A hint or a refusal for the status bar.</summary>
        public event Action<string> Refused;

        /// <summary>The device whose view is framed, or null.</summary>
        public DeviceScreen Screen { get; private set; }

        /// <summary>What <see cref="Screen"/> shows of the world when the game's camera starts, or null.</summary>
        public Core.Rect2D? ScreenView => session == null || Screen == null
            ? (Core.Rect2D?)null : Screen.View(session.CameraCenter, viewHeight / 2, landscape);

        /// <summary>Frames a device screen with a camera <paramref name="height"/> units high; null switches it off.</summary>
        public void ShowScreen(DeviceScreen screen, bool sideways, float height)
        {
            Screen = screen;
            landscape = sideways;
            viewHeight = height;
            PlaceScreenLabel();
            overlay.MarkDirtyRepaint();
            Redraw();
        }

        private void PlaceScreenLabel()
        {
            var view = ThreeD ? null : ScreenView;
            screenLabel.style.display = view.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            if (!view.HasValue) return;
            var size = Screen.Pixels(landscape);
            screenLabel.text = $"{Screen.Title} · {size.x}×{size.y}";
            var corner = Viewport.WorldToScreen(new float2(view.Value.Min.x, view.Value.Max.y));
            screenLabel.style.left = corner.x;
            screenLabel.style.top = corner.y - 18;
        }

        // Everything the device would not show is dimmed; the inner line is the part notches and home bars leave free.
        private void PaintScreen(Painter2D painter)
        {
            var view = ScreenView;
            if (!view.HasValue) return;
            var min = Viewport.WorldToScreen(new float2(view.Value.Min.x, view.Value.Max.y));
            var max = Viewport.WorldToScreen(new float2(view.Value.Max.x, view.Value.Min.y));
            var size = Viewport.Size;
            var low = math.clamp(min, 0, size);
            var high = math.clamp(max, 0, size);
            painter.fillColor = new Color(0, 0, 0, 0.5f);
            Area(painter, 0, new float2(size.x, low.y));
            Area(painter, new float2(0, high.y), size);
            Area(painter, new float2(0, low.y), new float2(low.x, high.y));
            Area(painter, new float2(high.x, low.y), new float2(size.x, high.y));
            painter.lineWidth = 2;
            painter.strokeColor = new Color(1, 1, 1, 0.9f);
            Box(painter, min, max);
            var safe = Screen.SafeView(session.CameraCenter, viewHeight / 2, landscape);
            painter.lineWidth = 1;
            painter.strokeColor = new Color(0.4f, 1, 0.55f, 0.85f);
            Box(painter, Viewport.WorldToScreen(new float2(safe.Min.x, safe.Max.y)), Viewport.WorldToScreen(new float2(safe.Max.x, safe.Min.y)));
        }

        private static void Area(Painter2D painter, float2 min, float2 max)
        {
            if (!math.all(max > min)) return;
            painter.BeginPath();
            painter.MoveTo(new Vector2(min.x, min.y));
            painter.LineTo(new Vector2(max.x, min.y));
            painter.LineTo(new Vector2(max.x, max.y));
            painter.LineTo(new Vector2(min.x, max.y));
            painter.ClosePath();
            painter.Fill();
        }

        public void Show(StudioSession value)
        {
            session = value;
            Redraw();
        }

        public void Frame(bool selectionOnly)
        {
            if (session == null) return;
            if (ThreeD)
            {
                Space.Frame(selectionOnly);
                Redraw();
                return;
            }

            var ids = selectionOnly && session.Selection.Count > 0 ? session.Selection : session.Document.Entities.Select(e => e.Id).ToList();
            var any = false;
            var area = default(Core.Rect2D);
            foreach (var id in ids)
            {
                if (!ScenePicker.TryBounds(session.Document, Info, id, 0.25f, out var bounds, Posing)) continue;
                area = any ? new Core.Rect2D(math.min(area.Min, bounds.Min), math.max(area.Max, bounds.Max)) : bounds;
                any = true;
            }

            var tiles = session.Tiles;
            if (ids.Count != session.Selection.Count && tiles.Size.x > 0)
            {
                // The whole scene includes the tiles.
                var painted = new Core.Rect2D(tiles.CellMin(tiles.Min), tiles.CellMin(tiles.Min + tiles.Size));
                area = any ? new Core.Rect2D(math.min(area.Min, painted.Min), math.max(area.Max, painted.Max)) : painted;
                any = true;
            }

            if (any)
            {
                // A single small sprite still shows its surroundings.
                var center = (area.Min + area.Max) * 0.5f;
                Viewport.Frame(new Core.Rect2D(math.min(area.Min, center - SmallestFrame), math.max(area.Max, center + SmallestFrame)));
            }

            Redraw();
        }

        public void Redraw()
        {
            var size = new float2(contentRect.width, contentRect.height);
            if (session == null || preview() == null || !(size.x > 1 && size.y > 1)) return;
            Viewport.Size = size;
            var scale = StudioShell.PixelsPerPoint;
            int width = Mathf.RoundToInt(size.x * scale), height = Mathf.RoundToInt(size.y * scale);
            image.image = ThreeD ? Space.Render(width, height)
                : preview().Render(session.Document, Viewport, width, height, session.Tiles, Posing, session.IsHidden);
            image.MarkDirtyRepaint();
            overlay.MarkDirtyRepaint();
            PlaceScreenLabel();
            ShowZoom();
            Redrawn?.Invoke();
        }

        private Core.SpriteInfo? Info(string name) => preview()?.Info(name);
        private float MarkerRadius => MarkerPixels / Viewport.PixelsPerUnit;

        private void Down(PointerDownEvent e)
        {
            if (session == null || mode != Mode.Idle) return;
            Focus();
            pressed = current = (Vector2)e.localPosition;
            this.CapturePointer(e.pointerId);
            if (ThreeD)
            {
                Space.Down(e);
                overlay.MarkDirtyRepaint();
                return;
            }

            if (e.button != 0 || e.altKey)
            {
                mode = Mode.Pan;
                return;
            }

            if (Tool.IsTile())
            {
                BeginTiles(Viewport.ScreenToWorld(pressed), e.shiftKey);
                return;
            }

            if (BeginHandle()) return;

            var hit = ScenePicker.Pick(session.Document, Info, Viewport.ScreenToWorld(pressed), MarkerRadius, Posing, session.IsHidden);
            if (e.shiftKey || e.actionKey)
            {
                if (hit >= 0) session.Toggle(hit);
                mode = hit >= 0 ? Mode.Idle : Mode.Area;
            }
            else if (hit >= 0)
            {
                if (!session.Selection.Contains(hit)) session.Select(hit);
                mode = Mode.Pressed;
            }
            else
            {
                session.Select();
                mode = Mode.Area;
            }
        }

        // Where the handles sit: on the first selected entity that has a position.
        private bool TryGizmo(out float2 origin)
        {
            origin = default;
            if (session == null || Tool.Handles() == GizmoMode.None) return false;
            foreach (var id in session.Selection)
            {
                var at = session.Document.Get(id, "flint.position", "Value");
                if (at == null) continue;
                var parts = at.AsVector(2);
                var world = new float2(parts[0], parts[1]);
                if (SceneHierarchy.TryPosedFrame(session.Document, id, Posing, out var posed)) world = posed.Position;
                origin = Viewport.WorldToScreen(world);
                return true;
            }

            return false;
        }

        private bool BeginHandle()
        {
            if (!TryGizmo(out gizmoOrigin)) return false;
            handle = Gizmo.Hit(Tool.Handles(), gizmoOrigin, pressed);
            if (handle == GizmoHandle.None) return false;
            if (BeginRecording(Tool.Handles(), handle)) return true;
            if (Tool == SceneTool.Move)
            {
                drag = new DragSession(session.Document, session.Selection);
                mode = Mode.Move;
            }
            else
            {
                transforming = new TransformSession(session.Document, session.Selection, Tool.Handles(), handle);
                mode = Mode.Transform;
            }

            return true;
        }

        private bool BeginRecording(GizmoMode gizmo, GizmoHandle part)
        {
            foreach (var id in session.Selection)
            {
                recording = Recorder?.Invoke(id, gizmo, part);
                if (recording == null) continue;
                mode = Mode.Record;
                return true;
            }

            return false;
        }

        // The action key switches snapping the other way round for the moment.
        internal float Snapping(bool action) => !action ? SnapStep : SnapStep > 0 ? 0 : MomentarySnap;

        private void Move(PointerMoveEvent e)
        {
            if (ThreeD)
            {
                Space.Move(e);
                return;
            }

            float2 at = (Vector2)e.localPosition;
            var world = Viewport.ScreenToWorld(at);
            hover($"x {world.x:0.00}   y {world.y:0.00}");
            if (Tool.IsTile() && session != null)
            {
                var cell = session.Tiles.CellAt(world);
                if (math.any(cell != hoverCell)) overlay.MarkDirtyRepaint();
                hoverCell = cell;
            }

            if (mode == Mode.Idle) return;
            if (mode == Mode.Pan)
            {
                Viewport.Pan(at - current);
                current = at;
                Redraw();
                return;
            }

            current = at;
            if (mode == Mode.Stroke)
            {
                var cell = session.Tiles.CellAt(world);
                if (math.any(cell != lastCell)) Attempt(() => session.Tiles.Paint(TilemapDocument.Line(lastCell, cell), erasing ? -1 : Brush));
                lastCell = cell;
                return;
            }

            if (mode == Mode.Pressed && math.distance(at, pressed) > DragStart)
            {
                // The entity under the pointer leads, so it is the one that snaps.
                var lead = ScenePicker.Pick(session.Document, Info, Viewport.ScreenToWorld(pressed), MarkerRadius, Posing, session.IsHidden);
                handle = GizmoHandle.Both;
                if (!BeginRecording(GizmoMode.Move, handle))
                {
                    drag = new DragSession(session.Document, session.Selection.OrderBy(id => id == lead ? 0 : 1));
                    mode = Mode.Move;
                }
            }

            if (mode == Mode.Move)
            {
                var delta = world - Viewport.ScreenToWorld(pressed);
                if (handle == GizmoHandle.X) delta.y = 0;
                else if (handle == GizmoHandle.Y) delta.x = 0;
                drag.MoveBy(delta, Snapping(e.actionKey));
            }
            else if (mode == Mode.Record)
            {
                var moved = world - Viewport.ScreenToWorld(pressed);
                if (handle == GizmoHandle.X) moved.y = 0;
                else if (handle == GizmoHandle.Y) moved.x = 0;
                var turning = Tool == SceneTool.Rotate;
                var snap = Snapping(e.actionKey);
                Attempt(() => recording.Update(gizmoOrigin, pressed, at, moved, turning ? snap > 0 ? TurnSnap : 0 : snap));
            }
            else if (mode == Mode.Transform)
                Attempt(() => transforming.Update(gizmoOrigin, pressed, at, Snapping(e.actionKey) > 0 ? TurnSnap : 0));
            overlay.MarkDirtyRepaint();
        }

        private void BeginTiles(float2 world, bool shift)
        {
            var tiles = session.Tiles;
            erasing = Tool == SceneTool.Erase || shift;
            if (!erasing && (uint)Brush >= (uint)tiles.Kinds.Count)
            {
                Refused?.Invoke("Add a tile to the palette first: + Tile, or double click a sprite in Assets.");
                return;
            }

            lastCell = tiles.CellAt(world);
            if (Tool == SceneTool.Fill) Attempt(() => tiles.Flood(lastCell, erasing ? -1 : Brush));
            else if (Tool == SceneTool.Rectangle)
            {
                hoverCell = lastCell;
                mode = Mode.Box;
            }
            else
            {
                // The whole stroke is one undo step.
                stroke = tiles.Gesture(erasing ? "Erase" : "Paint");
                mode = Mode.Stroke;
                Attempt(() => tiles.Paint(new[] { lastCell }, erasing ? -1 : Brush));
            }
        }

        private void Attempt(Action edit)
        {
            try
            {
                edit();
            }
            catch (Core.FlintAssetException exception)
            {
                Refused?.Invoke(exception.Message);
            }
        }

        private void Up(PointerUpEvent e)
        {
            if (ThreeD) Space.Up((Vector2)e.localPosition);
            if (mode == Mode.Box)
            {
                var end = session.Tiles.CellAt(Viewport.ScreenToWorld((Vector2)e.localPosition));
                Attempt(() => session.Tiles.Rectangle(lastCell, end, erasing ? -1 : Brush));
            }

            if (mode == Mode.Area && math.distance(current, pressed) > DragStart)
            {
                var a = Viewport.ScreenToWorld(pressed);
                var b = Viewport.ScreenToWorld(current);
                var found = ScenePicker.PickArea(session.Document, Info, new Core.Rect2D(math.min(a, b), math.max(a, b)), MarkerRadius, Posing, session.IsHidden);
                session.Select(session.Selection.Concat(found).Distinct().ToArray());
            }

            var clicked = e.button == 1 && (ThreeD || mode == Mode.Pan) && math.distance((Vector2)e.localPosition, pressed) <= DragStart;
            this.ReleasePointer(e.pointerId);
            Finish();
            if (!clicked || session == null) return;
            if (!ThreeD)
            {
                var hit = ScenePicker.Pick(session.Document, Info, Viewport.ScreenToWorld((Vector2)e.localPosition), MarkerRadius, Posing, session.IsHidden);
                if (hit >= 0 && !session.Selection.Contains(hit)) session.Select(hit);
            }

            ContextRequested?.Invoke((Vector2)e.position, (Vector2)e.localPosition);
        }

        private void Finish()
        {
            Space.Finish();
            drag?.Dispose();
            drag = null;
            transforming?.Dispose();
            transforming = null;
            recording?.Dispose();
            recording = null;
            stroke?.Dispose();
            stroke = null;
            mode = Mode.Idle;
            overlay.MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext context)
        {
            if (session == null) return;
            var painter = context.painter2D;
            if (ThreeD)
            {
                Space.Paint(painter);
                return;
            }

            var view = Viewport.View;

            if (Grid)
            {
                // Never denser than one line per twelve pixels.
                var step = SnapStep > 0 ? math.max(SnapStep, 0.25f) : 1;
                while (step * Viewport.PixelsPerUnit < 12) step *= 2;
                painter.lineWidth = 1;
                for (var x = math.ceil(view.Min.x / step) * step; x <= view.Max.x; x += step)
                    Line(painter, new float2(x, view.Min.y), new float2(x, view.Max.y), math.abs(x) < step / 2 ? 0.35f : 0.07f);
                for (var y = math.ceil(view.Min.y / step) * step; y <= view.Max.y; y += step)
                    Line(painter, new float2(view.Min.x, y), new float2(view.Max.x, y), math.abs(y) < step / 2 ? 0.35f : 0.07f);
            }

            // Entities without a sprite show as small crosses.
            foreach (var entity in session.Document.Entities)
            {
                var selected = session.Selection.Contains(entity.Id);
                var marker = !ScenePicker.TryReadSprite(session.Document, entity.Id, out var name, out _, out _) || Info(name) == null;
                if (!selected && (!marker || session.IsHidden(entity.Id))) continue;
                if (!ScenePicker.TryBounds(session.Document, Info, entity.Id, MarkerRadius, out var bounds, Posing)) continue;
                painter.strokeColor = selected ? new Color(1, 0.55f, 0.2f) : new Color(0.55f, 0.7f, 1, 0.7f);
                painter.lineWidth = selected ? 2 : 1;
                if (marker)
                {
                    var center = (bounds.Min + bounds.Max) * 0.5f;
                    Segment(painter, center - new float2(MarkerRadius, 0), center + new float2(MarkerRadius, 0));
                    Segment(painter, center - new float2(0, MarkerRadius), center + new float2(0, MarkerRadius));
                }

                if (selected) Box(painter, Viewport.WorldToScreen(bounds.Min), Viewport.WorldToScreen(bounds.Max));
            }

            if (Tool.IsTile())
            {
                var tiles = session.Tiles;
                // Solid tiles are outlined while painting, unless there are too many to read.
                var first = math.max(tiles.CellAt(view.Min), tiles.Min);
                var last = math.min(tiles.CellAt(view.Max), tiles.Min + tiles.Size - 1);
                var count = last - first + 1;
                if (math.all(count > 0) && count.x * count.y <= 4000)
                {
                    painter.strokeColor = new Color(1, 0.35f, 0.3f, 0.7f);
                    painter.lineWidth = 1;
                    for (var y = first.y; y <= last.y; y++)
                    for (var x = first.x; x <= last.x; x++)
                    {
                        var kind = tiles.KindAt(new int2(x, y));
                        if (kind >= 0 && tiles.Kinds[kind].Solid) CellBox(painter, tiles, new int2(x, y), new int2(x, y));
                    }
                }

                painter.strokeColor = new Color(1, 0.8f, 0.3f);
                painter.lineWidth = 2;
                CellBox(painter, tiles, mode == Mode.Box ? lastCell : hoverCell, hoverCell);
            }

            PaintScreen(painter);
            PaintGizmo(painter);

            if (mode == Mode.Area)
            {
                painter.strokeColor = new Color(1, 1, 1, 0.8f);
                painter.lineWidth = 1;
                Box(painter, pressed, current);
            }
        }

        private void PaintGizmo(Painter2D painter)
        {
            if (!TryGizmo(out var origin)) return;
            var red = new Color(0.95f, 0.33f, 0.31f);
            var green = new Color(0.45f, 0.85f, 0.36f);
            var yellow = new Color(1, 0.82f, 0.28f);
            Vector2 center = origin;
            painter.lineWidth = 3;
            if (Tool == SceneTool.Rotate)
            {
                painter.strokeColor = yellow;
                painter.BeginPath();
                painter.Arc(center, Gizmo.Radius, 0, 360);
                painter.Stroke();
                return;
            }

            void Arm(Vector2 direction, Color color)
            {
                var end = center + direction * Gizmo.Arm;
                painter.strokeColor = painter.fillColor = color;
                painter.BeginPath();
                painter.MoveTo(center);
                painter.LineTo(end);
                painter.Stroke();
                var side = new Vector2(-direction.y, direction.x) * 6;
                painter.BeginPath();
                if (Tool == SceneTool.Move)
                {
                    // An arrow head.
                    painter.MoveTo(end + direction * 9);
                    painter.LineTo(end - direction * 3 + side);
                    painter.LineTo(end - direction * 3 - side);
                }
                else
                {
                    painter.MoveTo(end + side + direction * 6);
                    painter.LineTo(end + side - direction * 6);
                    painter.LineTo(end - side - direction * 6);
                    painter.LineTo(end - side + direction * 6);
                }

                painter.ClosePath();
                painter.Fill();
            }

            Arm(new Vector2(1, 0), red);
            Arm(new Vector2(0, -1), green);
            painter.fillColor = new Color(yellow.r, yellow.g, yellow.b, 0.85f);
            Area(painter, origin - Gizmo.Square, origin + Gizmo.Square);
        }

        private void CellBox(Painter2D painter, TilemapDocument tiles, int2 a, int2 b) =>
            Box(painter, Viewport.WorldToScreen(tiles.CellMin(math.min(a, b))), Viewport.WorldToScreen(tiles.CellMin(math.max(a, b) + 1)));

        private void Line(Painter2D painter, float2 a, float2 b, float alpha)
        {
            painter.strokeColor = new Color(1, 1, 1, alpha);
            Segment(painter, a, b);
        }

        private void Segment(Painter2D painter, float2 a, float2 b)
        {
            painter.BeginPath();
            painter.MoveTo((Vector2)Viewport.WorldToScreen(a));
            painter.LineTo((Vector2)Viewport.WorldToScreen(b));
            painter.Stroke();
        }

        private static void Box(Painter2D painter, float2 a, float2 b)
        {
            painter.BeginPath();
            painter.MoveTo(new Vector2(a.x, a.y));
            painter.LineTo(new Vector2(b.x, a.y));
            painter.LineTo(new Vector2(b.x, b.y));
            painter.LineTo(new Vector2(a.x, b.y));
            painter.ClosePath();
            painter.Stroke();
        }

        private static void Fill(VisualElement element)
        {
            element.style.position = Position.Absolute;
            element.style.left = element.style.right = element.style.top = element.style.bottom = 0;
            element.pickingMode = PickingMode.Ignore;
        }
    }
}

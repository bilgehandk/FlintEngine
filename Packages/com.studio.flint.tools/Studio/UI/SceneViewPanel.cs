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
        Paint,
        Erase,
        Rectangle,
        Fill,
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

        private readonly Image image = new Image { scaleMode = ScaleMode.StretchToFill };
        private readonly VisualElement overlay = new VisualElement();
        private readonly Func<ScenePreview> preview;
        private readonly Action<string> hover;
        private StudioSession session;
        private DragSession drag;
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

        private enum Mode { Idle, Pan, Pressed, Move, Area, Stroke, Box }

        public SceneViewPanel(Func<ScenePreview> preview, Action<string> hover)
        {
            this.preview = preview;
            this.hover = hover;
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
            RegisterCallback<GeometryChangedEvent>(_ => Redraw());
            RegisterCallback<WheelEvent>(e =>
            {
                Viewport.ZoomAt(e.localMousePosition, Mathf.Pow(1.08f, Mathf.Clamp(e.delta.y, -6, 6)));
                Redraw();
                e.StopPropagation();
            });
            RegisterCallback<PointerDownEvent>(Down);
            RegisterCallback<PointerMoveEvent>(Move);
            RegisterCallback<PointerUpEvent>(Up);
            RegisterCallback<PointerCaptureOutEvent>(_ => Finish());
        }

        /// <summary>Raised after the picture was drawn again, also by panning and zooming.</summary>
        public event Action Redrawn;

        public SceneViewport Viewport { get; } = new SceneViewport();
        public float SnapStep { get; set; } = 0.5f;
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
            var view = ScreenView;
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
            var ids = selectionOnly && session.Selection.Count > 0 ? session.Selection : session.Document.Entities.Select(e => e.Id).ToList();
            var any = false;
            var area = default(Core.Rect2D);
            foreach (var id in ids)
            {
                if (!ScenePicker.TryBounds(session.Document, Info, id, 0.25f, out var bounds)) continue;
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
            image.image = preview().Render(session.Document, Viewport, Mathf.RoundToInt(size.x * scale), Mathf.RoundToInt(size.y * scale),
                session.Tiles);
            image.MarkDirtyRepaint();
            overlay.MarkDirtyRepaint();
            PlaceScreenLabel();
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
            if (e.button != 0 || e.altKey)
            {
                mode = Mode.Pan;
                return;
            }

            if (Tool != SceneTool.Select)
            {
                BeginTiles(Viewport.ScreenToWorld(pressed), e.shiftKey);
                return;
            }

            var hit = ScenePicker.Pick(session.Document, Info, Viewport.ScreenToWorld(pressed), MarkerRadius);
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

        private void Move(PointerMoveEvent e)
        {
            float2 at = (Vector2)e.localPosition;
            var world = Viewport.ScreenToWorld(at);
            hover($"x {world.x:0.00}   y {world.y:0.00}");
            if (Tool != SceneTool.Select && session != null)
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
                var lead = ScenePicker.Pick(session.Document, Info, Viewport.ScreenToWorld(pressed), MarkerRadius);
                drag = new DragSession(session.Document, session.Selection.OrderBy(id => id == lead ? 0 : 1));
                mode = Mode.Move;
            }

            if (mode == Mode.Move)
                // Holding the action key switches snapping off for the moment.
                drag.MoveBy(world - Viewport.ScreenToWorld(pressed), e.actionKey ? 0 : SnapStep);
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
            if (mode == Mode.Box)
            {
                var end = session.Tiles.CellAt(Viewport.ScreenToWorld((Vector2)e.localPosition));
                Attempt(() => session.Tiles.Rectangle(lastCell, end, erasing ? -1 : Brush));
            }

            if (mode == Mode.Area && math.distance(current, pressed) > DragStart)
            {
                var a = Viewport.ScreenToWorld(pressed);
                var b = Viewport.ScreenToWorld(current);
                var found = ScenePicker.PickArea(session.Document, Info, new Core.Rect2D(math.min(a, b), math.max(a, b)), MarkerRadius);
                session.Select(session.Selection.Concat(found).Distinct().ToArray());
            }

            this.ReleasePointer(e.pointerId);
            Finish();
        }

        private void Finish()
        {
            drag?.Dispose();
            drag = null;
            stroke?.Dispose();
            stroke = null;
            mode = Mode.Idle;
            overlay.MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext context)
        {
            if (session == null) return;
            var painter = context.painter2D;
            var view = Viewport.View;

            if (Grid)
            {
                // Never denser than one line per twelve pixels.
                var step = math.max(SnapStep, 0.25f);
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
                if (!selected && !marker) continue;
                if (!ScenePicker.TryBounds(session.Document, Info, entity.Id, MarkerRadius, out var bounds)) continue;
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

            if (Tool != SceneTool.Select)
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

            if (mode == Mode.Area)
            {
                painter.strokeColor = new Color(1, 1, 1, 0.8f);
                painter.lineWidth = 1;
                Box(painter, pressed, current);
            }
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

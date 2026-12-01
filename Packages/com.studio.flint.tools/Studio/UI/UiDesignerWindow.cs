using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Core;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// Designs the interface layouts (<c>*.ui.json</c>) of the game (menu <c>Flint → UI Designer</c>): elements on a
    /// chosen device screen, moved and resized with the mouse. It shows the places and sizes the game will use; the game
    /// draws them with its own font and widget colors.
    /// </summary>
    public sealed class UiDesignerWindow : EditorWindow
    {
        private const string Suffix = ".ui.json";
        private const string StylePath = "Packages/com.studio.flint.tools/Studio/UI/Studio.uss";
        // Canvas pixels left free around the screen, and the side of the resize corner.
        private const float Margin = 24;
        private const float Handle = 10;

        [SerializeField] private string folder = "Assets/Game/Source";
        // Survive script reloads, including unsaved work.
        [SerializeField] private string path;
        [SerializeField] private string unsaved;
        [SerializeField] private string screenId = "desktop-1080p";
        [SerializeField] private bool landscape;

        private DropdownField files;
        private ToolbarButton save, undo, redo;
        private VisualElement canvas, screenBox, safeBox, properties;
        private ListView list;
        private Label problems, status;
        private readonly List<string> names = new List<string>();
        private IDisposable gesture;
        private float2 pressed;
        private Rect2D start;
        private bool resizing;
        private bool syncing;

        /// <summary>The layout being designed, or null.</summary>
        public UiDocument Document { get; private set; }
        /// <summary>Name of the selected element, or null.</summary>
        public string Selected { get; private set; }
        /// <summary>The screen on show.</summary>
        public DeviceScreen Screen => DeviceScreen.Find(screenId) ?? DeviceScreen.Find("desktop-1080p");

        /// <summary>Opens or focuses the window.</summary>
        [MenuItem("Flint/UI Designer")]
        public static UiDesignerWindow Open()
        {
            var window = GetWindow<UiDesignerWindow>();
            window.titleContent = new GUIContent("Flint UI Designer");
            window.minSize = new Vector2(800, 450);
            return window;
        }

        /// <summary>Opens the window on a layout file.</summary>
        public static void OpenFile(string file)
        {
            var window = Open();
            window.Switch(file);
        }

        /// <summary>Creates an empty layout file and opens it.</summary>
        public void New()
        {
            if (!MayLeave()) return;
            Attempt(() =>
            {
                var file = folder + "/screen" + Suffix;
                for (var i = 2; File.Exists(file); i++) file = folder + "/screen-" + i + Suffix;
                Directory.CreateDirectory(folder);
                UiDocument.Empty().Save(file);
                Load(file, null);
            });
        }

        /// <summary>Adds an element to the open layout and selects it.</summary>
        public void Add(UiElementKind kind)
        {
            if (Document == null) return;
            Attempt(() => Select(Document.Add(kind)));
        }

        /// <inheritdoc />
        public override void SaveChanges()
        {
            Save();
            base.SaveChanges();
        }

        /// <inheritdoc />
        public override void DiscardChanges()
        {
            unsaved = null;
            base.DiscardChanges();
        }

        private void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("studio");
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null) root.styleSheets.Add(style);
            root.Add(Toolbar());

            var body = new VisualElement();
            body.AddToClassList("stage");
            body.Add(Elements());
            canvas = new VisualElement { name = "ui-canvas", focusable = true };
            canvas.AddToClassList("viewport");
            screenBox = new VisualElement { name = "ui-screen", pickingMode = PickingMode.Ignore };
            screenBox.AddToClassList("ui-screen");
            safeBox = new VisualElement { pickingMode = PickingMode.Ignore };
            safeBox.AddToClassList("ui-safe");
            canvas.RegisterCallback<GeometryChangedEvent>(_ => Draw());
            canvas.RegisterCallback<PointerDownEvent>(Down);
            canvas.RegisterCallback<PointerMoveEvent>(Move);
            canvas.RegisterCallback<PointerUpEvent>(e =>
            {
                canvas.ReleasePointer(e.pointerId);
                Finish();
            });
            canvas.RegisterCallback<PointerCaptureOutEvent>(_ => Finish());
            body.Add(canvas);
            properties = new ScrollView();
            properties.AddToClassList("ui-properties");
            body.Add(properties);
            root.Add(body);

            problems = new Label { name = "ui-problems" };
            problems.AddToClassList("advice");
            // A fixed height: a warning that appears while dragging must not move what is being dragged.
            var warnings = new ScrollView();
            warnings.AddToClassList("ui-warnings");
            warnings.Add(problems);
            root.Add(warnings);
            status = new Label();
            status.AddToClassList("status");
            root.Add(status);

            if (string.IsNullOrEmpty(path) || !File.Exists(path)) path = Files().FirstOrDefault();
            if (path != null) Load(path, unsaved);
            else
            {
                Document = null;
                Refresh();
                Report("Press New to make the first layout.");
            }
        }

        private VisualElement Toolbar()
        {
            var bar = new VisualElement();
            bar.AddToClassList("toolbar");
            files = new DropdownField { name = "ui-file", tooltip = "Layout file" };
            files.style.width = 180;
            files.RegisterValueChangedCallback(e => Switch(folder + "/" + e.newValue));
            bar.Add(files);
            bar.Add(new Button(New) { text = "New" });
            save = new ToolbarButton(Save) { text = "Save", tooltip = "⌘S" };
            undo = new ToolbarButton(() => Document?.Undo()) { text = "↶ Undo", tooltip = "⌘Z" };
            redo = new ToolbarButton(() => Document?.Redo()) { text = "↷ Redo", tooltip = "⇧⌘Z" };
            bar.Add(save);
            bar.Add(undo);
            bar.Add(redo);
            var spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            bar.Add(spacer);
            var picker = new DropdownField(DeviceScreen.All.Select(s => s.Title).ToList(), Screen.Title) { name = "screen" };
            var turn = new ToolbarToggle { name = "landscape", text = "Sideways", value = landscape };
            turn.SetEnabled(Screen.CanTurn);
            picker.RegisterValueChangedCallback(e =>
            {
                screenId = DeviceScreen.All.First(s => s.Title == e.newValue).Id;
                turn.SetEnabled(Screen.CanTurn);
                Draw();
            });
            turn.RegisterValueChangedCallback(e =>
            {
                landscape = e.newValue;
                Draw();
            });
            bar.Add(picker);
            bar.Add(turn);
            return bar;
        }

        private VisualElement Elements()
        {
            var panel = new VisualElement();
            panel.AddToClassList("ui-elements");
            var add = new VisualElement();
            add.AddToClassList("ui-add");
            foreach (UiElementKind kind in Enum.GetValues(typeof(UiElementKind)))
            {
                var chosen = kind;
                add.Add(new Button(() => Add(chosen)) { text = "+ " + kind, tooltip = "Add a " + kind.ToString().ToLowerInvariant() });
            }

            panel.Add(add);
            list = new ListView(names, 20, () => new Label(), (element, i) =>
            {
                element.AddToClassList("row");
                ((Label)element).text = names[i];
            });
            list.style.flexGrow = 1;
            list.selectionChanged += _ =>
            {
                if (!syncing && list.selectedIndex >= 0 && list.selectedIndex < names.Count) Select(names[list.selectedIndex]);
            };
            panel.Add(list);
            return panel;
        }

        private List<string> Files() => Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*" + Suffix).Select(p => p.Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal).ToList()
            : new List<string>();

        private void Switch(string file)
        {
            if (file == path && Document != null) return;
            if (!MayLeave())
            {
                files.SetValueWithoutNotify(Path.GetFileName(path));
                return;
            }

            Load(file, null);
        }

        private bool MayLeave() => Document == null || !Document.IsDirty
            || EditorUtility.DisplayDialog("Flint UI Designer", $"Discard the unsaved changes of {Path.GetFileName(path)}?", "Discard", "Cancel");

        private void Load(string file, string restore)
        {
            Attempt(() =>
            {
                var next = string.IsNullOrEmpty(restore) ? UiDocument.Open(file) : UiDocument.Restore(restore, File.ReadAllText(file));
                path = file;
                Document = next;
                Document.Changed += Refresh;
                Selected = null;
                files.choices = Files().Select(Path.GetFileName).ToList();
                files.SetValueWithoutNotify(Path.GetFileName(file));
                Refresh();
                Report("Opened " + file);
            });
        }

        private void Save()
        {
            if (Document == null) return;
            Attempt(() =>
            {
                Document.Save(path);
                Refresh();
                Report("Saved " + path);
            });
        }

        private void Select(string name)
        {
            Selected = name;
            Refresh();
        }

        private void Refresh()
        {
            if (Document != null && Selected != null && Document.IndexOf(Selected) < 0) Selected = null;
            unsaved = Document != null && Document.IsDirty ? Document.ToJson() : null;
            hasUnsavedChanges = unsaved != null;
            saveChangesMessage = $"{Path.GetFileName(path)} has unsaved changes.";
            save.SetEnabled(hasUnsavedChanges);
            undo.SetEnabled(Document?.CanUndo ?? false);
            redo.SetEnabled(Document?.CanRedo ?? false);

            syncing = true;
            names.Clear();
            if (Document != null) names.AddRange(Document.Elements.Select(e => e.Name));
            list.RefreshItems();
            list.SetSelectionWithoutNotify(Selected == null ? new int[0] : new[] { names.IndexOf(Selected) });
            syncing = false;

            problems.text = Document == null ? string.Empty : string.Join("\n", Document.Problems().Select(p => "⚠ " + p));
            ShowProperties();
            Draw();
        }

        // Pixels per layout unit and the canvas position of the screen's upper left corner.
        private bool TryFit(out float scale, out float2 corner, out Rect2D whole)
        {
            whole = UiDocument.ScreenRect(Screen, landscape, out _);
            corner = default;
            scale = 0;
            var area = new float2(canvas.contentRect.width, canvas.contentRect.height) - 2 * Margin;
            if (!math.all(area > 0)) return false;
            var size = whole.Max - whole.Min;
            scale = math.cmin(area / size);
            corner = Margin + (area - size * scale) * 0.5f;
            return true;
        }

        private static void Place(VisualElement box, in Rect2D rect, float scale, float2 corner)
        {
            box.style.left = corner.x + rect.Min.x * scale;
            box.style.top = corner.y + (100 - rect.Max.y) * scale;
            box.style.width = (rect.Max.x - rect.Min.x) * scale;
            box.style.height = (rect.Max.y - rect.Min.y) * scale;
        }

        private void Draw()
        {
            canvas.Clear();
            if (!TryFit(out var scale, out var corner, out var whole)) return;
            UiDocument.ScreenRect(Screen, landscape, out var safe);
            Place(screenBox, whole, scale, corner);
            Place(safeBox, safe, scale, corner);
            canvas.Add(screenBox);
            canvas.Add(safeBox);
            if (Document == null) return;
            var theme = UiColors.Default;
            foreach (var element in Document.Elements)
            {
                var box = new VisualElement { name = element.Name, pickingMode = PickingMode.Ignore };
                box.AddToClassList("ui-element");
                box.EnableInClassList("selected", element.Name == Selected);
                Place(box, Document.RectOn(element.Name, Screen, landscape), scale, corner);
                var text = element.Color ?? theme.Text;
                switch (element.Kind)
                {
                    case UiElementKind.Panel:
                        box.style.backgroundColor = Tint(element.Color ?? theme.Panel);
                        break;
                    case UiElementKind.Button:
                        box.style.backgroundColor = Tint(theme.Button);
                        box.Add(Caption(element.Text, element.Size.y * 0.5f * scale, theme.Text));
                        break;
                    case UiElementKind.Toggle:
                        box.style.backgroundColor = Tint(theme.Button);
                        // The mark and the text beside it, where the game's toggle draws them.
                        var side = element.Size.y * 0.5f * scale;
                        var mark = new VisualElement { name = "ui-mark", pickingMode = PickingMode.Ignore };
                        mark.AddToClassList("ui-mark");
                        mark.style.left = mark.style.top = side * 0.5f;
                        mark.style.width = mark.style.height = side;
                        mark.style.backgroundColor = Tint(element.Value > 0.5f ? theme.Accent : theme.Panel);
                        box.Add(mark);
                        var beside = Caption(element.Text, side, theme.Text);
                        beside.style.marginLeft = side * 1.5f;
                        box.Add(beside);
                        break;
                    case UiElementKind.Label:
                        box.Add(Caption(element.Text, element.TextHeight * scale, text));
                        break;
                    case UiElementKind.Number:
                        box.Add(Caption(math.round(element.Value).ToString("0"), element.TextHeight * scale, text));
                        break;
                    default:
                        box.style.backgroundColor = Tint(theme.Panel);
                        var fill = new VisualElement();
                        fill.style.width = Length.Percent(math.saturate(element.Value) * 100);
                        fill.style.flexGrow = 1;
                        fill.style.backgroundColor = Tint(element.Kind == UiElementKind.Bar ? element.Color ?? theme.Accent : theme.Accent);
                        box.Add(fill);
                        break;
                }

                canvas.Add(box);
            }
        }

        private static Label Caption(string text, float height, uint color)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("ui-caption");
            label.style.fontSize = Mathf.Max(height, 1);
            label.style.color = Tint(color);
            return label;
        }

        private static Color Tint(uint c) => new Color32((byte)c, (byte)(c >> 8), (byte)(c >> 16), (byte)(c >> 24));

        private void ShowProperties()
        {
            properties.Clear();
            if (Selected == null)
            {
                var hint = new Label("Add an element or click one.\nDrag to move, drag the lower right corner to resize, arrows nudge.");
                hint.AddToClassList("hint");
                properties.Add(hint);
                return;
            }

            var element = Document.Elements[Document.IndexOf(Selected)];
            var name = new TextField("Name") { name = "name", value = element.Name, isDelayed = true };
            name.RegisterValueChangedCallback(e => Attempt(() =>
            {
                var old = Selected;
                // Selected follows the rename before the change is announced.
                Selected = e.newValue;
                try
                {
                    Document.Change(old, x => { x.Name = e.newValue; return x; });
                }
                catch (FlintAssetException)
                {
                    Selected = old;
                    throw;
                }
            }));
            properties.Add(name);
            var anchor = new EnumField("Anchor", element.Anchor) { name = "anchor" };
            anchor.RegisterValueChangedCallback(e => Attempt(() =>
                Document.SetAnchor(Selected, (UiAnchor)e.newValue, Screen, landscape)));
            properties.Add(anchor);
            Vector2Property("size", "Size", element.Size, (x, v) => { x.Size = v; return x; });
            Vector2Property("offset", "Offset", element.Offset, (x, v) => { x.Offset = v; return x; });
            if (element.Kind == UiElementKind.Label || element.Kind == UiElementKind.Button || element.Kind == UiElementKind.Toggle)
            {
                var text = new TextField("Text") { name = "text", value = element.Text, isDelayed = true };
                text.RegisterValueChangedCallback(e => Edit(x => { x.Text = e.newValue; return x; }));
                properties.Add(text);
            }

            if (element.Kind == UiElementKind.Label || element.Kind == UiElementKind.Number)
                FloatProperty("textHeight", "Text height", element.TextHeight, (x, v) => { x.TextHeight = v; return x; });
            if (element.Kind == UiElementKind.Panel || element.Kind == UiElementKind.Label || element.Kind == UiElementKind.Number
                || element.Kind == UiElementKind.Bar)
            {
                var color = new TextField("Color") { name = "color", isDelayed = true, tooltip = "#RRGGBB or #RRGGBBAA; empty for the default" };
                color.value = element.Color.HasValue ? UiDocument.Hex(element.Color.Value) : string.Empty;
                color.RegisterValueChangedCallback(e => Attempt(() =>
                {
                    uint? parsed = null;
                    if (e.newValue.Length > 0)
                    {
                        if (e.newValue[0] != '#' || (e.newValue.Length != 7 && e.newValue.Length != 9)
                            || !ColorUtility.TryParseHtmlString(e.newValue, out var read))
                            throw new FlintAssetException($"'{e.newValue}' is not a #RRGGBB or #RRGGBBAA color.");
                        Color32 c = read;
                        parsed = (uint)(c.r | c.g << 8 | c.b << 16 | c.a << 24);
                    }

                    Document.Change(Selected, x => { x.Color = parsed; return x; });
                }));
                properties.Add(color);
            }

            if (element.Kind == UiElementKind.Number || element.Kind == UiElementKind.Toggle || element.Kind == UiElementKind.Slider
                || element.Kind == UiElementKind.Bar)
                FloatProperty("value", "Value", element.Value, (x, v) => { x.Value = v; return x; });
            properties.Add(new Button(() => Attempt(() => Document.Remove(Selected))) { text = "Delete element" });
        }

        private void Vector2Property(string name, string label, float2 value, Func<UiElement, float2, UiElement> write)
        {
            var field = new Vector2Field(label) { name = name, value = new Vector2(value.x, value.y) };
            field.RegisterValueChangedCallback(e => Edit(x => write(x, new float2(e.newValue.x, e.newValue.y))));
            properties.Add(field);
        }

        private void FloatProperty(string name, string label, float value, Func<UiElement, float, UiElement> write)
        {
            var field = new FloatField(label) { name = name, value = value, isDelayed = true };
            field.RegisterValueChangedCallback(e => Edit(x => write(x, e.newValue)));
            properties.Add(field);
        }

        private void Edit(Func<UiElement, UiElement> change) => Attempt(() => Document.Change(Selected, change));

        // A refused change says why, and the fields show what the document holds again.
        private void Attempt(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception) when (exception is FlintAssetException || exception is IOException)
            {
                Report(exception.Message, true);
                if (Document != null) ShowProperties();
            }
        }

        private void Report(string message, bool error = false)
        {
            status.text = message;
            status.EnableInClassList("error", error);
        }

        private float2 ToLayout(Vector2 local, float scale, float2 corner)
        {
            var at = ((float2)local - corner) / scale;
            return new float2(at.x, 100 - at.y);
        }

        private void Down(PointerDownEvent e)
        {
            if (Document == null || e.button != 0 || gesture != null || !TryFit(out var scale, out var corner, out _)) return;
            canvas.Focus();
            pressed = ToLayout((Vector2)e.localPosition, scale, corner);
            var hit = Document.HitTest(pressed, Screen, landscape);
            if (hit != Selected) Select(hit);
            if (hit == null) return;
            start = Document.RectOn(hit, Screen, landscape);
            // The lower right corner resizes.
            resizing = math.all(math.abs(pressed - new float2(start.Max.x, start.Min.y)) * scale <= Handle);
            gesture = Document.Gesture(resizing ? "Resize" : "Move");
            canvas.CapturePointer(e.pointerId);
        }

        private void Move(PointerMoveEvent e)
        {
            if (gesture == null || !TryFit(out var scale, out var corner, out _)) return;
            // Whole units keep layouts tidy.
            var delta = math.round(ToLayout((Vector2)e.localPosition, scale, corner) - pressed);
            var rect = start;
            if (resizing)
            {
                rect.Max.x = math.max(start.Max.x + delta.x, start.Min.x + 1);
                rect.Min.y = math.min(start.Min.y + delta.y, start.Max.y - 1);
            }
            else
            {
                rect.Min += delta;
                rect.Max += delta;
            }

            Attempt(() => Document.SetRect(Selected, rect, Screen, landscape));
        }

        private void Finish()
        {
            if (gesture == null) return;
            var ending = gesture;
            gesture = null;
            ending.Dispose();
        }

        private void OnKey(KeyDownEvent e)
        {
            // Typing into a field is not a command.
            if (Document == null || e.target is TextElement) return;
            if (e.actionKey && e.keyCode == KeyCode.S) Save();
            else if (e.actionKey && e.keyCode == KeyCode.Z && e.shiftKey) Document.Redo();
            else if (e.actionKey && e.keyCode == KeyCode.Z) Document.Undo();
            else if (Selected == null || e.target != canvas) return;
            else if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) Attempt(() => Document.Remove(Selected));
            else if (e.keyCode == KeyCode.LeftArrow) Attempt(() => Document.MoveBy(Selected, new float2(-1, 0)));
            else if (e.keyCode == KeyCode.RightArrow) Attempt(() => Document.MoveBy(Selected, new float2(1, 0)));
            else if (e.keyCode == KeyCode.UpArrow) Attempt(() => Document.MoveBy(Selected, new float2(0, 1)));
            else if (e.keyCode == KeyCode.DownArrow) Attempt(() => Document.MoveBy(Selected, new float2(0, -1)));
            else return;
            e.StopPropagation();
        }

        private void OnEnable() => rootVisualElement.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
    }
}

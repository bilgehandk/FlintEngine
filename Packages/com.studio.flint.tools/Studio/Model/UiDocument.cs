using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>
    /// The interface layout being designed. Positions on a screen are in the units of the layout: the screen is 100 high,
    /// y upwards. Every change is validated; a refused one leaves nothing behind.
    /// </summary>
    public sealed class UiDocument : IEditedDocument
    {
        private const float Edge = 0.01f;

        private readonly History<UiLayout> history;

        private UiDocument(UiLayout layout)
        {
            history = new History<UiLayout>(layout, Write(layout), () => Changed?.Invoke());
        }

        /// <summary>The document was changed, undone or redone.</summary>
        public event Action Changed;

        /// <summary>The elements in drawing order.</summary>
        public IReadOnlyList<UiElement> Elements => history.State.Elements;
        /// <summary>Whether there are unsaved changes.</summary>
        public bool IsDirty => history.IsDirty;
        /// <summary>Whether <see cref="Undo"/> would do something.</summary>
        public bool CanUndo => history.Depth > 0;
        /// <summary>Whether <see cref="Redo"/> would do something.</summary>
        public bool CanRedo => history.CanRedo;
        /// <summary>Name of the change to undo, or null.</summary>
        public string UndoName => history.UndoName;

        /// <summary>A layout without elements.</summary>
        public static UiDocument Empty() => new UiDocument(new UiLayout(Array.Empty<UiElement>()));

        /// <summary>Reads the text of a layout file.</summary>
        public static UiDocument Parse(string json) => new UiDocument(UiJson.Parse(json));

        /// <summary>Reads a layout file.</summary>
        public static UiDocument Open(string path) => Parse(File.ReadAllText(path));

        /// <summary>Unsaved work against the text its file holds now.</summary>
        public static UiDocument Restore(string unsaved, string saved)
        {
            var document = Parse(unsaved);
            document.history.SetSaved(Write(UiJson.Parse(saved)));
            return document;
        }

        /// <summary>The screen and the part of it nothing covers, in layout units.</summary>
        public static Rect2D ScreenRect(DeviceScreen screen, bool landscape, out Rect2D safe)
        {
            if (screen == null) throw new ArgumentNullException(nameof(screen));
            var pixels = screen.Pixels(landscape);
            var whole = new Rect2D(0, new float2(100f * pixels.x / pixels.y, 100));
            safe = SafeArea.ToWorld(whole, screen.SafeArea(landscape));
            return whole;
        }

        /// <summary>The position of the element with this name, or -1.</summary>
        public int IndexOf(string name) => history.State.IndexOf(name);

        /// <summary>Adds an element in the middle of the screen and returns its name.</summary>
        public string Add(UiElementKind kind)
        {
            var stem = kind.ToString().ToLowerInvariant();
            var name = stem;
            for (var i = 2; IndexOf(name) >= 0; i++) name = stem + "-" + i.ToString(CultureInfo.InvariantCulture);
            var element = new UiElement { Name = name, Kind = kind, Anchor = UiAnchor.Center, TextHeight = UiElement.DefaultTextHeight };
            switch (kind)
            {
                case UiElementKind.Panel: element.Size = new float2(40, 40); break;
                case UiElementKind.Label: element.Size = new float2(40, 8); element.Text = "TEXT"; break;
                case UiElementKind.Number: element.Size = new float2(20, 8); break;
                case UiElementKind.Button: element.Size = new float2(30, 10); element.Text = "PLAY"; break;
                case UiElementKind.Toggle: element.Size = new float2(30, 8); element.Text = "SOUND"; element.Value = 1; break;
                case UiElementKind.Slider: element.Size = new float2(40, 6); element.Value = 0.5f; break;
                default: element.Size = new float2(40, 4); element.Value = 1; break;
            }

            Apply("Add " + stem, Elements.Append(element).ToArray());
            return name;
        }

        /// <summary>Removes an element.</summary>
        public void Remove(string name)
        {
            var at = Require(name);
            Apply("Remove " + name, Elements.Where((_, i) => i != at).ToArray());
        }

        /// <summary>Replaces an element by what <paramref name="edit"/> makes of it; renaming is allowed.</summary>
        public void Change(string name, Func<UiElement, UiElement> edit)
        {
            if (edit == null) throw new ArgumentNullException(nameof(edit));
            var at = Require(name);
            var elements = Elements.ToArray();
            elements[at] = edit(elements[at]);
            Apply("Change " + name, elements);
        }

        /// <summary>Moves an element.</summary>
        public void MoveBy(string name, float2 delta) => Change(name, e =>
        {
            e.Offset += delta;
            return e;
        });

        /// <summary>Where an element lies on a screen.</summary>
        public Rect2D RectOn(string name, DeviceScreen screen, bool landscape)
        {
            var element = Elements[Require(name)];
            ScreenRect(screen, landscape, out var safe);
            return Ui.Place(element.Anchor, element.Size, element.Offset, safe, 1);
        }

        /// <summary>Gives an element the size and offset with which it covers <paramref name="rect"/> on this screen.</summary>
        public void SetRect(string name, in Rect2D rect, DeviceScreen screen, bool landscape)
        {
            var wanted = rect;
            ScreenRect(screen, landscape, out var safe);
            Change(name, e =>
            {
                e.Size = Tidy(wanted.Max - wanted.Min);
                e.Offset = Tidy(wanted.Min - Ui.Place(e.Anchor, e.Size, 0, safe, 1).Min);
                return e;
            });
        }

        /// <summary>Attaches an element to another place while it stays where it is on this screen.</summary>
        public void SetAnchor(string name, UiAnchor anchor, DeviceScreen screen, bool landscape)
        {
            var rect = RectOn(name, screen, landscape);
            ScreenRect(screen, landscape, out var safe);
            Change(name, e =>
            {
                e.Anchor = anchor;
                e.Offset = Tidy(rect.Min - Ui.Place(anchor, e.Size, 0, safe, 1).Min);
                return e;
            });
        }

        /// <summary>The element drawn on top at a point, or null.</summary>
        public string HitTest(float2 point, DeviceScreen screen, bool landscape)
        {
            for (var i = Elements.Count - 1; i >= 0; i--)
            {
                var rect = RectOn(Elements[i].Name, screen, landscape);
                if (math.all(point >= rect.Min & point < rect.Max)) return Elements[i].Name;
            }

            return null;
        }

        /// <summary>For every element that leaves the safe area on some of the screens, one line saying where.</summary>
        public IReadOnlyList<string> Problems()
        {
            var problems = new List<string>();
            foreach (var element in Elements)
            {
                var places = new List<string>();
                foreach (var screen in DeviceScreen.All)
                foreach (var landscape in screen.CanTurn ? new[] { false, true } : new[] { false })
                {
                    ScreenRect(screen, landscape, out var safe);
                    var rect = RectOn(element.Name, screen, landscape);
                    if (math.any(rect.Min < safe.Min - Edge) || math.any(rect.Max > safe.Max + Edge))
                        places.Add(landscape ? screen.Title + " sideways" : screen.Title);
                }

                if (places.Count == 0) continue;
                var more = places.Count > 1 ? $" and {places.Count - 1} more" : string.Empty;
                problems.Add($"{element.Name} leaves the safe area on {places[0]}{more}.");
            }

            return problems;
        }

        /// <summary>Groups the changes until disposal into one undo step.</summary>
        public IDisposable Gesture(string name) => history.Gesture(name);

        /// <summary>Takes back the latest change.</summary>
        public void Undo() => history.Undo();

        /// <summary>Repeats the change taken back last.</summary>
        public void Redo() => history.Redo();

        /// <summary>Marks the current state as the saved one.</summary>
        public void MarkSaved() => history.MarkSaved();

        /// <summary>The file text.</summary>
        public string ToJson() => history.Text;

        /// <summary>Writes the file and marks the state as saved.</summary>
        public void Save(string path)
        {
            File.WriteAllText(path, ToJson());
            MarkSaved();
        }

        // Placing and measuring again leaves float noise; a thousandth of a unit is far below a pixel.
        private static float2 Tidy(float2 value) => (float2)(math.round((double2)value * 1000) / 1000);

        private int Require(string name)
        {
            var at = IndexOf(name);
            return at >= 0 ? at : throw new FlintAssetException($"There is no element '{name}'.");
        }

        private void Apply(string step, UiElement[] elements)
        {
            UiLayout next;
            try
            {
                next = new UiLayout(elements);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }

            var text = Write(next);
            if (text != history.Text) history.Apply(step, next, text);
        }

        private static string Write(UiLayout layout)
        {
            var json = new StringBuilder("{\n  \"format\": \"flint.ui\",\n  \"version\": 1,\n  \"elements\": [");
            for (var i = 0; i < layout.Count; i++)
            {
                var element = layout.Elements[i];
                json.Append(i == 0 ? "\n    {" : ",\n    {");
                void Member(string key, SceneValue value, bool first = false)
                {
                    if (!first) json.Append(", ");
                    SceneValue.Quote(json, key);
                    json.Append(": ");
                    value.Write(json);
                }

                Member("name", SceneValue.Text(element.Name), true);
                Member("kind", Word(element.Kind.ToString()));
                if (element.Anchor != UiAnchor.Center) Member("anchor", Word(element.Anchor.ToString()));
                Member("size", SceneValue.Vector(element.Size.x, element.Size.y));
                if (math.any(element.Offset != 0)) Member("offset", SceneValue.Vector(element.Offset.x, element.Offset.y));
                if (element.Text.Length > 0) Member("text", SceneValue.Text(element.Text));
                if (element.TextHeight != UiElement.DefaultTextHeight) Member("textHeight", SceneValue.Number(element.TextHeight));
                if (element.Color.HasValue) Member("color", SceneValue.Text(Hex(element.Color.Value)));
                if (element.Value != 0) Member("value", SceneValue.Number(element.Value));
                json.Append('}');
            }

            return json.Append(layout.Count == 0 ? "]\n}\n" : "\n  ]\n}\n").ToString();
        }

        private static SceneValue Word(string name) => SceneValue.Text(char.ToLowerInvariant(name[0]) + name.Substring(1));

        /// <summary>A packed color as the files write it.</summary>
        public static string Hex(uint color) => "#" + (((color & 0xFF) << 24) | ((color & 0xFF00) << 8)
            | ((color >> 8) & 0xFF00) | (color >> 24)).ToString("X8", CultureInfo.InvariantCulture);
    }
}

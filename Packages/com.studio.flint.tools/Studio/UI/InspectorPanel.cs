using System;
using System.Collections.Generic;
using System.Linq;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.UIElements;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The components of the selection. With several entities it shows what they share, marks differing values and edits
    /// them together. Written values are highlighted and can be reset to their default one by one.
    /// </summary>
    internal sealed class InspectorPanel : VisualElement
    {
        private readonly ScrollView content = new ScrollView();
        private readonly List<Action> refreshers = new List<Action>();
        private readonly Func<IReadOnlyList<string>> sprites;
        private readonly Action<Action> attempt;
        private StudioSession session;
        private string shape;

        public InspectorPanel(Func<IReadOnlyList<string>> sprites, Action<Action> attempt)
        {
            this.sprites = sprites;
            this.attempt = attempt;
            AddToClassList("panel");
            var header = new VisualElement();
            header.AddToClassList("panel-header");
            header.Add(new Label("Inspector"));
            Add(header);
            content.style.flexGrow = 1;
            Add(content);
        }

        public void Show(StudioSession value)
        {
            session = value;
            shape = null;
            Refresh();
        }

        /// <summary>Rebuilds only when the set of rows differs, so that typing is not interrupted.</summary>
        public void Refresh()
        {
            var next = Shape();
            if (next != shape)
            {
                shape = next;
                Build();
            }

            foreach (var refresh in refreshers) refresh();
        }

        private string Shape() => session == null ? string.Empty
            : string.Join(",", session.Selection) + "|" + string.Join(",", session.SharedComponents())
              + "|" + string.Join(",", session.Document.Entities.Select(e => e.Name));

        private void Build()
        {
            content.Clear();
            refreshers.Clear();
            if (session == null || session.Selection.Count == 0)
            {
                var hint = new Label("Select an entity in the scene or the hierarchy.\n\n⌘K  every command\nF  frame the selection\nwheel  zoom · right drag  pan");
                hint.AddToClassList("hint");
                content.Add(hint);
                return;
            }

            if (session.Selection.Count == 1) content.Add(NameField(session.Selection[0]));
            else
            {
                var many = new Label($"{session.Selection.Count} entities. Only shared components are shown.");
                many.AddToClassList("hint");
                content.Add(many);
            }

            foreach (var key in session.SharedComponents()) content.Add(Component(session.Document.Description(key)));

            var add = new Button { text = "Add Component" };
            add.AddToClassList("add-component");
            add.clicked += () =>
            {
                var menu = new GenericMenu();
                foreach (var description in session.Document.Components)
                {
                    var key = description.Key;
                    var everywhere = session.Selection.All(id => session.Document.Find(id).Component(key) != null);
                    var title = new GUIContent($"{description.Title}  ({key})");
                    if (everywhere) menu.AddDisabledItem(title);
                    else menu.AddItem(title, false, () => attempt(() => session.AddComponentToSelection(key)));
                }

                menu.DropDown(add.worldBound);
            };
            content.Add(add);
        }

        private VisualElement NameField(int id)
        {
            var field = new TextField("Name") { isDelayed = true };
            field.AddToClassList("component");
            field.RegisterValueChangedCallback(e =>
                attempt(() => session.Document.Change("Rename", edit => edit.Rename(id, e.newValue.Trim()))));
            refreshers.Add(() => field.SetValueWithoutNotify(session.Document.Find(id)?.Name ?? string.Empty));
            return field;
        }

        private VisualElement Component(ComponentDescription component)
        {
            var box = new VisualElement();
            box.AddToClassList("component");
            var header = new VisualElement();
            header.AddToClassList("component-header");
            header.Add(new Label(component.Title) { tooltip = component.Key });
            var spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            header.Add(spacer);
            header.Add(new Button(() => attempt(() => session.RemoveComponentFromSelection(component.Key)))
                { text = "✕", tooltip = "Remove component" });
            box.Add(header);
            foreach (var field in component.Fields) box.Add(Field(component.Key, field));
            return box;
        }

        private VisualElement Field(string key, FieldDescription description)
        {
            var row = new VisualElement();
            row.AddToClassList("field");
            var name = description.Name;
            var title = ObjectNames.NicifyVariableName(name);
            void Write(SceneValue value) => attempt(() => session.SetOnSelection(key, name, value));
            SceneValue Shared() => session.SharedValue(key, name);

            VisualElement editor;
            switch (description.Kind)
            {
                case FieldKind.Number:
                    editor = Bound(new FloatField(title) { isDelayed = true }, () => (float)(Shared()?.AsNumber() ?? 0),
                        v => Write(SceneValue.Number(v)), Shared);
                    break;
                case FieldKind.Integer:
                    editor = Bound(new LongField(title) { isDelayed = true }, () => (long)(Shared()?.AsNumber() ?? 0),
                        v => Write(SceneValue.Number(v)), Shared);
                    break;
                case FieldKind.Boolean:
                    editor = Bound(new Toggle(title), () => Shared()?.AsBool() ?? false, v => Write(SceneValue.Bool(v)), Shared);
                    break;
                case FieldKind.Vector:
                case FieldKind.IntegerVector:
                    editor = VectorField(key, description);
                    break;
                case FieldKind.Color:
                    editor = Bound(new ColorField(title) { showAlpha = true }, () => ToColor(Shared()?.AsColor() ?? uint.MaxValue),
                        v => Write(FromColor(v)), Shared);
                    break;
                case FieldKind.Enum:
                    editor = Choice(title, () => description.Options.ToList(), Shared, v => Write(SceneValue.Text(v)));
                    break;
                case FieldKind.Flags:
                    editor = Flags(description, Shared, Write);
                    break;
                case FieldKind.Sprite:
                    editor = Choice(title, () => Optional(sprites()), Shared, v => Write(v == None ? SceneValue.Null : SceneValue.Text(v)));
                    break;
                case FieldKind.Entity:
                    editor = Choice(title, () => Optional(session.Document.Entities.Select(e => e.Name).Where(n => n.Length > 0)),
                        Shared, v => Write(v == None ? SceneValue.Null : SceneValue.Text(v)));
                    break;
                default:
                    editor = new Label($"{title}: edit in the file");
                    break;
            }

            row.Add(editor);
            var reset = new Button(() => attempt(() => session.ResetOnSelection(key, name)))
                { text = "↺", tooltip = $"Reset to {description.Default}" };
            reset.AddToClassList("reset");
            row.Add(reset);
            refreshers.Add(() => row.EnableInClassList("written", session.IsWritten(key, name)));
            return row;
        }

        private const string None = "(none)";

        private static List<string> Optional(IEnumerable<string> values) => new[] { None }.Concat(values).ToList();

        // The mixed mark goes on after the value: setting a value would draw over it.
        private static void Show<T>(BaseField<T> field, T value, bool mixed)
        {
            field.showMixedValue = false;
            field.SetValueWithoutNotify(value);
            field.showMixedValue = mixed;
        }

        private VisualElement Bound<T>(BaseField<T> field, Func<T> read, Action<T> write, Func<SceneValue> shared)
        {
            field.RegisterValueChangedCallback(e => write(e.newValue));
            refreshers.Add(() => Show(field, read(), shared() == null));
            return field;
        }

        private VisualElement Choice(string label, Func<List<string>> options, Func<SceneValue> shared, Action<string> write)
        {
            var field = new DropdownField(label);
            field.RegisterValueChangedCallback(e => write(e.newValue));
            refreshers.Add(() =>
            {
                field.choices = options();
                var value = shared();
                Show(field, value == null ? string.Empty : value.IsNull ? None : value.AsText() ?? value.ToString(), value == null);
            });
            return field;
        }

        private VisualElement Flags(FieldDescription description, Func<SceneValue> shared, Action<SceneValue> write)
        {
            var names = description.Options.Where(o => o != "None").ToList();
            var field = new MaskField(ObjectNames.NicifyVariableName(description.Name), names, 0);
            field.RegisterValueChangedCallback(e =>
            {
                var chosen = names.Where((_, i) => (e.newValue & (1 << i)) != 0).ToArray();
                write(chosen.Length == 0 ? SceneValue.Number(0) : SceneValue.Text(string.Join("|", chosen)));
            });
            refreshers.Add(() =>
            {
                var value = shared();
                var parts = (value?.AsText() ?? string.Empty).Split('|').Select(p => p.Trim()).ToList();
                var mask = 0;
                for (var i = 0; i < names.Count; i++)
                    if (parts.Contains(names[i])) mask |= 1 << i;
                Show(field, mask, value == null);
            });
            return field;
        }

        // One number per part. Editing a part keeps the other parts of every selected entity.
        private VisualElement VectorField(string key, FieldDescription description)
        {
            var row = new VisualElement();
            row.AddToClassList("unity-base-field");
            row.style.flexDirection = FlexDirection.Row;
            var label = new Label(ObjectNames.NicifyVariableName(description.Name));
            label.AddToClassList("unity-base-field__label");
            row.Add(label);
            for (var p = 0; p < description.Size; p++)
            {
                var part = p;
                var field = new FloatField { isDelayed = true };
                field.style.flexGrow = 1;
                field.style.flexBasis = 0;
                field.tooltip = "xyzw".Substring(part, 1);
                field.RegisterValueChangedCallback(e => attempt(() => session.Document.Change($"Set {description.Name}", edit =>
                {
                    foreach (var id in session.Selection)
                    {
                        var values = session.Document.Get(id, key, description.Name)?.AsVector(description.Size);
                        if (values == null) continue;
                        values[part] = description.Kind == FieldKind.IntegerVector ? Mathf.Round(e.newValue) : e.newValue;
                        edit.Set(id, key, description.Name, SceneValue.Vector(values));
                    }
                })));
                refreshers.Add(() =>
                {
                    var values = session.Selection.Select(id => session.Document.Get(id, key, description.Name))
                        .Where(v => v != null).Select(v => v.AsVector(description.Size)[part]).Distinct().ToList();
                    Show(field, values.Count > 0 ? values[0] : 0, values.Count > 1);
                });
                row.Add(field);
            }

            return row;
        }

        private static Color ToColor(uint packed) =>
            new Color32((byte)packed, (byte)(packed >> 8), (byte)(packed >> 16), (byte)(packed >> 24));

        private static SceneValue FromColor(Color color)
        {
            Color32 c = color;
            return SceneValue.Text($"#{c.r:X2}{c.g:X2}{c.b:X2}{c.a:X2}");
        }
    }
}

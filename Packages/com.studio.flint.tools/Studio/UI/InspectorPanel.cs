using System;
using System.Collections.Generic;
using System.Linq;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.UIElements;
#endif
using Unity.Mathematics;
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
        private readonly Func<IReadOnlyList<string>> meshes;
        private readonly Func<IReadOnlyList<string>> materials;
        private const string Place = SceneSpace.PositionKey;
        private const string TurnKey = SceneSpace.RotationKey;
        private const string SizeKey = SceneSpace.ScaleKey;
        private readonly Action<Action> attempt;
        private const string Position = "flint.position";
        private const string SpriteKey = "flint.sprite";
        private const string TiltKey = "flint.tilt";
        private const string LayerKey = "Layer";
        private const string Unnamed = "(number)";
        private const string FoldKey = "Flint.Studio.Closed.";
        private readonly Func<string, (Texture texture, Rect uv)?> picture;
        private StudioSession session;
        private string shape;

        public InspectorPanel(Func<IReadOnlyList<string>> sprites, Action<Action> attempt,
            Func<string, (Texture texture, Rect uv)?> picture = null, Func<IReadOnlyList<string>> meshes = null,
            Func<IReadOnlyList<string>> materials = null)
        {
            this.meshes = meshes ?? (() => Array.Empty<string>());
            this.materials = materials ?? (() => Array.Empty<string>());
            this.sprites = sprites;
            this.attempt = attempt;
            this.picture = picture;
            AddToClassList("panel");
            var header = new VisualElement();
            header.AddToClassList("panel-header");
            // The header holds nothing but the name, which a tab already says.
            header.AddToClassList("title-only");
            header.Add(new Label("Inspector"));
            Add(header);
            content.style.flexGrow = 1;
            Add(content);
        }

        /// <summary>A component is to be chosen and added.</summary>
        public event Action AddRequested;

        /// <summary>Every component, as something that adds it to the selection; those all of it has cannot be taken.</summary>
        public IReadOnlyList<StudioCommand> ComponentChoices() => session == null ? new List<StudioCommand>()
            : session.Document.Components.Select(description =>
            {
                var key = description.Key;
                return new StudioCommand($"{description.Title}  ({key})", string.Empty, () => attempt(() => session.AddComponentToSelection(key)),
                    () => session.Selection.Any(id => session.Document.Find(id).Component(key) == null));
            }).ToList();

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
              + "|" + string.Join(",", session.Document.Entities.Select(e => e.Name))
              + "|" + string.Join(",", session.Document.Layers.Items.Select(l => l.Name))
              + "|" + string.Join(",", session.Selection.Select(id =>
                  session.Document.Find(id)?.Prefab + ":" + string.Join(" ", session.Document.RemovedFromPrefab(id))));

        private void Build()
        {
            content.Clear();
            refreshers.Clear();
            if (session == null || session.Selection.Count == 0)
            {
                var hint = new Label("Select an entity in the scene or the hierarchy.\n\n⌘K  every command\n⌘/  keyboard shortcuts\nF  frame the selection\nwheel  zoom · right drag  pan (3D: orbit)");
                hint.AddToClassList("hint");
                content.Add(hint);
                return;
            }

            if (session.Selection.Count == 1)
            {
                content.Add(NameField(session.Selection[0]));
                if (session.Document.Find(session.Selection[0]).Prefab != null) content.Add(PrefabHeader(session.Selection[0]));
            }
            else
            {
                var many = new Label($"{session.Selection.Count} entities. Only shared components are shown.");
                many.AddToClassList("hint");
                content.Add(many);
            }

            var shared = session.SharedComponents();
            if (shared.Contains(Position) || shared.Contains(SpriteKey)) content.Add(Transform(shared));
            if (shared.Contains(SpriteKey)) content.Add(SpriteRenderer(session.Document.Description(SpriteKey)));
            var placed = shared.Contains(Place);
            if (placed) content.Add(SpaceTransformSection());
            foreach (var key in shared)
                if (key != Position && key != SpriteKey && key != TiltKey && !(placed && (key == Place || key == TurnKey || key == SizeKey)))
                    content.Add(Component(session.Document.Description(key)));

            var add = new Button(() => AddRequested?.Invoke()) { name = "add-component", text = "Add Component" };
            add.AddToClassList("add-component");
            content.Add(add);
        }

        private VisualElement NameField(int id)
        {
            var field = new TextField("Name") { isDelayed = true };
            field.AddToClassList("component");
            field.RegisterValueChangedCallback(e =>
                attempt(() => session.Rename(id, e.newValue.Trim())));
            refreshers.Add(() => field.SetValueWithoutNotify(session.Document.Find(id)?.Name ?? string.Empty));
            return field;
        }

        // Which prefab the entity follows, what can be done about its differences, and what it has taken out.
        private VisualElement PrefabHeader(int id)
        {
            var box = new VisualElement { name = "prefab-header" };
            box.AddToClassList("prefab-header");
            box.Add(new Label($"Prefab: {session.Document.Find(id).Prefab}") { name = "prefab-name" });
            var buttons = new VisualElement();
            buttons.AddToClassList("prefab-buttons");
            void Offer(VisualElement into, string name, string text, string tooltip, Action run) =>
                into.Add(new Button(() => attempt(run)) { name = name, text = text, tooltip = tooltip });
            Offer(buttons, "prefab-apply", "Apply", "Write this copy's differences into the prefab", () => session.ApplyToPrefab(id));
            Offer(buttons, "prefab-revert", "Revert", "Drop every difference but the place", session.RevertSelectionToPrefab);
            Offer(buttons, "prefab-unpack", "Unpack", "End the link and keep everything", session.UnpackSelection);
            box.Add(buttons);
            foreach (var removed in session.Document.RemovedFromPrefab(id))
            {
                var key = removed;
                Offer(box, "restore-" + key, $"Restore {session.Document.Description(key).Title}", "Removed from this copy",
                    () => session.AddComponentToSelection(key));
            }

            return box;
        }

        private VisualElement Component(ComponentDescription component)
        {
            var box = Section(component.Title, component.Key, component.Key);
            foreach (var field in component.Fields) box.Add(Field(component.Key, field));
            return box;
        }

        // A part of the inspector that folds away; which ones are closed is remembered.
        private Foldout Section(string title, string tooltip, string removes)
        {
            var box = new Foldout { text = title, tooltip = tooltip, value = PlayerPrefs.GetInt(FoldKey + title, 0) == 0 };
            box.AddToClassList("component");
            box.RegisterValueChangedCallback(e =>
            {
                if (e.target == box) PlayerPrefs.SetInt(FoldKey + title, e.newValue ? 0 : 1);
            });
            if (removes != null)
            {
                var remove = new Button(() => attempt(() => session.RemoveComponentFromSelection(removes)))
                    { text = "✕", tooltip = "Remove component" };
                remove.AddToClassList("component-remove");
                box.hierarchy.Add(remove);
            }

            return box;
        }

        // Where the entity is, how it is turned and how large it is, whichever components hold that.
        private VisualElement Transform(IReadOnlyList<string> shared)
        {
            var positioned = shared.Contains(Position);
            var box = Section("Transform", positioned ? Position : SpriteKey, positioned ? Position : null);
            if (positioned) box.Add(Parts("Position", new[] { "x", "y" }, new[] { "x", "y" },
                (id, part) => session.Document.Get(id, Position, "Value")?.AsVector(2)[part],
                (edit, id, part, value) => SetPart(edit, id, Position, "Value", part, value)));
            if (!shared.Contains(SpriteKey)) return box;
            // The z turn lives in the sprite; the turns about x and y in a tilt, which is added when first needed.
            box.Add(Parts("Rotation °", new[] { "X", "Y", "Z" }, new[] { "rotation x", "rotation y", "rotation z" },
                (id, part) => Degrees(part == 2
                    ? (float)session.Document.Get(id, SpriteKey, "Rotation").AsNumber()
                    : session.Document.Get(id, TiltKey, "Angles")?.AsVector(2)[part] ?? 0),
                (edit, id, part, value) =>
                {
                    var radians = Mathf.Round(value * Mathf.Deg2Rad * 10000) / 10000;
                    if (part == 2)
                    {
                        edit.Set(id, SpriteKey, "Rotation", SceneValue.Number(radians));
                        return;
                    }

                    var angles = session.Document.Get(id, TiltKey, "Angles")?.AsVector(2);
                    if (angles == null)
                    {
                        if (radians == 0) return;
                        edit.AddComponent(id, TiltKey);
                        angles = new float[2];
                    }

                    angles[part] = radians;
                    edit.Set(id, TiltKey, "Angles", SceneValue.Vector(angles));
                }));
            // The sign of the scale is the flip, which the sprite renderer shows.
            box.Add(Parts("Scale", new[] { "X", "Y" }, new[] { "scale x", "scale y" },
                (id, part) => Mathf.Abs(session.Document.Get(id, SpriteKey, "Scale").AsVector(2)[part]),
                (edit, id, part, value) =>
                {
                    var flipped = session.Document.Get(id, SpriteKey, "Scale").AsVector(2)[part] < 0;
                    SetPart(edit, id, SpriteKey, "Scale", part, flipped ? -value : value);
                }));
            return box;
        }

        // Place, turn and size of 3D entities. A turn or size is added when first typed.
        private VisualElement SpaceTransformSection()
        {
            var box = Section("Transform 3D", Place, Place);
            var axes = new[] { "x", "y", "z" };
            VisualElement Row(string title, string name, Func<SpaceEntity, float3> read, Action<SceneEdit, int, float3> write) =>
                Parts(title, axes, new[] { name + " x", name + " y", name + " z" },
                    (id, part) => SceneSpace.TryRead(session.Document, id, out var entity) ? read(entity)[part] : (float?)null,
                    (edit, id, part, value) =>
                    {
                        if (!SceneSpace.TryRead(session.Document, id, out var entity)) return;
                        var values = read(entity);
                        values[part] = value;
                        write(edit, id, values);
                    });
            box.Add(Row("Position", "position", e => e.Position, (edit, id, v) => WriteSpace(edit, id, Place, v)));
            box.Add(Parts("Rotation °", axes, new[] { "turn x", "turn y", "turn z" },
                (id, part) => Angles(id)?[part],
                (edit, id, part, value) =>
                {
                    if (!(Angles(id) is float3 angles)) return;
                    angles[part] = value;
                    WriteSpace(edit, id, TurnKey, angles);
                }));
            box.Add(Row("Scale", "size", e => e.Scale, (edit, id, v) => WriteSpace(edit, id, SizeKey, v)));
            return box;
        }

        // The turn as three angles in degrees: those of the file where it writes angles.
        private float3? Angles(int id)
        {
            if (!SceneSpace.TryRead(session.Document, id, out var entity)) return null;
            var written = session.Document.Find(id).Component(TurnKey)?.Written("Value");
            if (written != null && written.Kind == SceneValueKind.Array && written.Items.Count == 3)
            {
                var parts = written.AsVector(3);
                return new float3(parts[0], parts[1], parts[2]);
            }

            var turn = entity.Rotation.value;
            var euler = new Quaternion(turn.x, turn.y, turn.z, turn.w).eulerAngles;
            var angles = new float3(euler.x, euler.y, euler.z);
            return math.round(math.select(angles, angles - 360, angles > 180) * 100) / 100;
        }

        private void WriteSpace(SceneEdit edit, int id, string key, float3 value)
        {
            if (session.Document.Find(id).Component(key) == null) edit.AddComponent(id, key);
            edit.Set(id, key, "Value", SceneValue.Vector(value.x, value.y, value.z));
        }

        private static float Degrees(float radians) => Mathf.Round(radians * Mathf.Rad2Deg * 100) / 100;

        private void SetPart(SceneEdit edit, int id, string key, string field, int part, float value)
        {
            var values = session.Document.Get(id, key, field)?.AsVector(2);
            if (values == null) return;
            values[part] = value;
            edit.Set(id, key, field, SceneValue.Vector(values));
        }

        // Numbers side by side, each editing one part of every selected entity.
        private VisualElement Parts(string title, string[] captions, string[] tooltips, Func<int, int, float?> read,
            Action<SceneEdit, int, int, float> write)
        {
            var row = new VisualElement();
            row.AddToClassList("unity-base-field");
            row.AddToClassList("transform-row");
            var label = new Label(title);
            label.AddToClassList("unity-base-field__label");
            row.Add(label);
            for (var p = 0; p < captions.Length; p++)
            {
                var part = p;
                var caption = new Label(captions[part].ToUpperInvariant());
                caption.AddToClassList("axis");
                caption.AddToClassList("axis-" + captions[part].ToLowerInvariant());
                row.Add(caption);
                var field = new FloatField { isDelayed = true, tooltip = tooltips[part] };
                field.AddToClassList("axis-value");
                field.RegisterValueChangedCallback(e => attempt(() => session.Document.Change($"Set {title}", edit =>
                {
                    foreach (var id in session.Selection) write(edit, id, part, e.newValue);
                })));
                refreshers.Add(() =>
                {
                    var values = session.Selection.Select(id => read(id, part)).Where(v => v.HasValue).Select(v => v.Value).Distinct().ToList();
                    Show(field, values.Count > 0 ? values[0] : 0, values.Count > 1);
                });
                row.Add(field);
            }

            return row;
        }

        private VisualElement SpriteRenderer(ComponentDescription component)
        {
            var box = Section("Sprite Renderer", component.Key, component.Key);
            var preview = new Image { name = "sprite-preview", scaleMode = ScaleMode.ScaleToFit };
            preview.AddToClassList("sprite-preview");
            box.Add(preview);
            refreshers.Add(() =>
            {
                var name = session.SharedValue(SpriteKey, "Sprite")?.AsText();
                var found = name == null || picture == null ? null : picture(name);
                preview.image = found?.texture;
                if (found != null) preview.uv = found.Value.uv;
                preview.style.display = picture == null ? DisplayStyle.None : DisplayStyle.Flex;
            });
            foreach (var field in component.Fields)
                if (field.Name == LayerKey && NamesLayers()) box.Add(LayerRow());
                else if (field.Name != "Scale" && field.Name != "Rotation")
                    box.Add(Field(component.Key, field));
            var flips = new VisualElement();
            flips.AddToClassList("flips");
            for (var a = 0; a < 2; a++)
            {
                var axis = a;
                var flip = new Toggle(axis == 0 ? "Flip X" : "Flip Y") { name = axis == 0 ? "flip-x" : "flip-y" };
                flip.RegisterValueChangedCallback(e => attempt(() => session.Document.Change("Flip", edit =>
                {
                    foreach (var id in session.Selection)
                    {
                        var scale = session.Document.Get(id, SpriteKey, "Scale").AsVector(2);
                        SetPart(edit, id, SpriteKey, "Scale", axis, e.newValue ? -Mathf.Abs(scale[axis]) : Mathf.Abs(scale[axis]));
                    }
                })));
                refreshers.Add(() =>
                {
                    var values = session.Selection.Select(id => session.Document.Get(id, SpriteKey, "Scale").AsVector(2)[axis] < 0)
                        .Distinct().ToList();
                    Show(flip, values.Count > 0 && values[0], values.Count > 1);
                });
                flips.Add(flip);
            }

            box.Add(flips);
            return box;
        }

        private bool NamesLayers() =>
            session.Document.Layers.Items.Count > 0 || session.SharedValue(SpriteKey, LayerKey)?.AsText() != null;

        // The layer by name and the order inside it; without a name the order is the layer value itself.
        private VisualElement LayerRow()
        {
            var row = new VisualElement();
            row.AddToClassList("field");
            var editor = new VisualElement();
            editor.style.flexGrow = 1;
            var names = new DropdownField("Layer") { name = "layer-name" };
            var order = new IntegerField("Order") { name = "layer-order", isDelayed = true };
            editor.Add(names);
            editor.Add(order);
            row.Add(editor);
            row.Add(Reset(SpriteKey, LayerKey, session.Document.Description(SpriteKey).Field(LayerKey)));
            names.RegisterValueChangedCallback(e => SetLayers("Layer", written =>
            {
                var (name, within) = SceneLayer.Read(written);
                if (e.newValue == Unnamed) return SceneValue.Number(SceneLayer.Value(session.Document.Layers, written));
                return SceneLayer.Write(e.newValue, name == null ? 0 : within);
            }));
            order.RegisterValueChangedCallback(e => SetLayers("Order in layer",
                written => SceneLayer.Write(SceneLayer.Read(written).name, e.newValue)));
            refreshers.Add(() =>
            {
                var values = session.Selection.Select(id => SceneLayer.Read(session.Document.Get(id, SpriteKey, LayerKey))).ToList();
                var chosen = values.Select(v => v.name).Distinct().ToList();
                var within = values.Select(v => v.order).Distinct().ToList();
                names.choices = new[] { Unnamed }.Concat(session.Document.Layers.Items.Select(l => l.Name)).ToList();
                Show(names, chosen.Count > 0 ? chosen[0] ?? Unnamed : Unnamed, chosen.Count > 1);
                Show(order, within.Count > 0 ? within[0] : 0, within.Count > 1);
                row.EnableInClassList("written", session.IsWritten(SpriteKey, LayerKey));
            });
            return row;
        }

        private void SetLayers(string change, Func<SceneValue, SceneValue> next) => attempt(() => session.Document.Change(change, edit =>
        {
            foreach (var id in session.Selection)
                edit.Set(id, SpriteKey, LayerKey, next(session.Document.Get(id, SpriteKey, LayerKey)));
        }));

        private Button Reset(string key, string name, FieldDescription description)
        {
            var reset = new Button(() => attempt(() => session.ResetOnSelection(key, name)))
                { text = "↺", tooltip = $"Reset to {description.Default}" };
            reset.AddToClassList("reset");
            return reset;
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
                case FieldKind.Mesh:
                case FieldKind.Material:
                    var known = description.Kind == FieldKind.Mesh ? meshes : materials;
                    editor = Choice(title, () => Optional(known()), Shared, v => Write(v == None ? SceneValue.Null : SceneValue.Text(v)));
                    editor.name = description.Kind == FieldKind.Mesh ? "mesh-name" : "material-name";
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
            row.Add(Reset(key, name, description));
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

using System;
using System.Collections.Generic;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>
    /// A scene being edited. The file text is the truth: loading and saving an untouched scene gives the same text, only
    /// written fields are saved, and every accepted change compiles. All changes can be undone.
    /// </summary>
    public sealed class SceneDocument
    {
        private readonly ComponentSchema schema;
        private readonly Dictionary<string, ComponentDescription> descriptions = new Dictionary<string, ComponentDescription>(StringComparer.Ordinal);
        private History<IReadOnlyList<SceneEntity>> history;
        private int nextId = 1;

        private SceneDocument(ComponentSchema schema)
        {
            this.schema = schema ?? throw new ArgumentNullException(nameof(schema));
            Components = ComponentDescription.Of(schema);
            foreach (var component in Components) descriptions.Add(component.Key, component);
            Reset(new SceneEntity[0]);
        }

        /// <summary>A new scene without entities.</summary>
        public static SceneDocument Empty(ComponentSchema schema) => new SceneDocument(schema);

        /// <summary>Reads scene text. Throws <see cref="FlintAssetException"/> when it would not compile.</summary>
        public static SceneDocument Parse(string json, ComponentSchema schema)
        {
            var document = new SceneDocument(schema);
            // The compiler validates everything; what follows can rely on the shape.
            SceneJson.Compile(json, schema);
            var loaded = new List<SceneEntity>();
            foreach (var item in JsonParser.Parse(json).Member("entities").Items)
            {
                var components = new List<SceneComponent>();
                var written = item.Member("components");
                if (written != null)
                {
                    foreach (var component in written.Members)
                    {
                        var fields = new List<KeyValuePair<string, SceneValue>>();
                        foreach (var field in component.Value.Members)
                            fields.Add(new KeyValuePair<string, SceneValue>(field.Key, SceneValue.From(field.Value)));
                        components.Add(new SceneComponent(component.Key, fields));
                    }
                }

                loaded.Add(new SceneEntity(document.TakeId(), item.Member("name")?.Text ?? string.Empty, components));
            }

            document.Reset(loaded);
            document.PutChildrenInPlace();
            return document;
        }

        /// <summary>A document holding <paramref name="current"/> while the file still holds <paramref name="saved"/>.</summary>
        public static SceneDocument Restore(string current, string saved, ComponentSchema schema)
        {
            var document = Parse(current, schema);
            document.history.SetSaved(saved);
            return document;
        }

        /// <summary>Raised after every change, undo and redo.</summary>
        public event Action Changed;

        /// <summary>The component types this scene may use.</summary>
        public IReadOnlyList<ComponentDescription> Components { get; }
        /// <summary>The entities in file order.</summary>
        public IReadOnlyList<SceneEntity> Entities => history.State;
        /// <summary>Whether <see cref="Undo"/> would do something.</summary>
        public bool CanUndo => history.Depth > 0;
        /// <summary>Whether <see cref="Redo"/> would do something.</summary>
        public bool CanRedo => history.CanRedo;
        /// <summary>Name of the change <see cref="Undo"/> would revert, or null.</summary>
        public string UndoName => history.UndoName;
        /// <summary>Name of the change <see cref="Redo"/> would apply again, or null.</summary>
        public string RedoName => history.RedoName;
        /// <summary>Whether the text differs from what was loaded or last marked as saved.</summary>
        public bool IsDirty => history.IsDirty;
        internal int UndoDepth => history.Depth;

        /// <summary>The entity with this id, or null.</summary>
        public SceneEntity Find(int id)
        {
            foreach (var entity in Entities)
                if (entity.Id == id) return entity;
            return null;
        }

        /// <summary>The description of a component key, or null.</summary>
        public ComponentDescription Description(string key) =>
            key != null && descriptions.TryGetValue(key, out var found) ? found : null;

        /// <summary>The effective value of a field: the written one, otherwise the default. Null when there is no such field.</summary>
        public SceneValue Get(int id, string key, string field)
        {
            var described = Description(key)?.Field(field);
            var component = Find(id)?.Component(key);
            if (described == null || component == null) return null;
            var written = component.Written(field);
            if (written == null) return described.Default;
            // Show vectors in one form, however the file writes them.
            return described.Kind == FieldKind.Vector || described.Kind == FieldKind.IntegerVector
                ? SceneValue.Vector(written.AsVector(described.Size, described.Default.AsVector(described.Size)))
                : written;
        }

        /// <summary>
        /// Applies the operations of <paramref name="edit"/> as one change called <paramref name="name"/>. Returns false
        /// when nothing differs. When an operation fails or the result would not compile, nothing changes and the
        /// <see cref="FlintAssetException"/> is passed on.
        /// </summary>
        public bool Change(string name, Action<SceneEdit> edit)
        {
            if (edit == null) throw new ArgumentNullException(nameof(edit));
            var working = new SceneEdit(this, Entities);
            edit(working);
            SceneHierarchy.Settle(this, Entities, working.Entities);
            var changed = Write(working.Entities);
            if (changed == history.Text) return false;
            SceneJson.Compile(changed, schema);
            history.Apply(name, working.Entities, changed);
            return true;
        }

        /// <summary>Makes every change until the result is disposed a single undo step, for drags and sliders.</summary>
        public IDisposable Gesture(string name) => history.Gesture(name);

        /// <summary>Reverts the latest change.</summary>
        public void Undo() => history.Undo();

        /// <summary>Applies the latest reverted change again.</summary>
        public void Redo() => history.Redo();

        /// <summary>Remembers the current text as saved.</summary>
        public void MarkSaved() => history.MarkSaved();

        /// <summary>The scene file text.</summary>
        public string ToJson() => history.Text;

        /// <summary>The binary scene.</summary>
        public byte[] Compile() => SceneJson.Compile(history.Text, schema);

        /// <summary>
        /// Finds what compiles but will probably surprise: missing sprites, things that cannot be seen or touched.
        /// <paramref name="spriteExists"/> tells whether the project has a sprite of that name.
        /// </summary>
        public IReadOnlyList<SceneProblem> Validate(Func<string, bool> spriteExists)
        {
            var problems = new List<SceneProblem>();
            foreach (var entity in Entities)
            {
                var positioned = entity.Component("flint.position") != null;
                void Report(string message) => problems.Add(new SceneProblem(entity.Id, message));

                if (entity.Component("flint.sprite") != null)
                {
                    var sprite = Get(entity.Id, "flint.sprite", "Sprite")?.AsText();
                    if (sprite == null) Report("The sprite component has no sprite chosen.");
                    else if (!spriteExists(sprite)) Report($"There is no sprite called '{sprite}'.");
                    if (!positioned) Report("It has a sprite but no position, so it is not drawn.");
                }

                if (entity.Component("flint.collider") != null)
                {
                    var half = Get(entity.Id, "flint.collider", "HalfSize").AsVector(2);
                    var circle = Get(entity.Id, "flint.collider", "Shape").AsText() == "Circle";
                    if (!(half[0] > 0) || !circle && !(half[1] > 0)) Report("The collider has no size, so it touches nothing.");
                    if (!positioned) Report("It has a collider but no position.");
                }
            }

            return problems;
        }

        internal int TakeId() => nextId++;

        // The text of a scene that holds only this entity, without references to the others.
        internal string Only(int id)
        {
            var entity = Find(id) ?? throw new FlintAssetException("There is no such entity.");
            return Write(new[] { entity.WithComponents(Referring(entity.Components, entity.Name, entity.Name)) });
        }

        // The entity of a prefab file, read with the component types of this scene.
        internal SceneEntity ReadPrefab(string json)
        {
            var prefab = Parse(json, schema);
            if (prefab.Entities.Count != 1)
                throw new FlintAssetException($"A prefab holds one entity; this file has {prefab.Entities.Count}.");
            return prefab.Entities[0];
        }

        // Entity fields that name `from` get `to`; those that name anything else become empty.
        internal IReadOnlyList<SceneComponent> Referring(IReadOnlyList<SceneComponent> components, string from, string to)
        {
            var result = new List<SceneComponent>(components);
            for (var c = 0; c < result.Count; c++)
            {
                foreach (var field in components[c].Fields)
                {
                    if (Description(result[c].Key).Field(field.Key).Kind != FieldKind.Entity || field.Value.AsText() == null) continue;
                    var self = from.Length > 0 && field.Value.AsText() == from;
                    result[c] = result[c].With(field.Key, self ? SceneValue.Text(to) : SceneValue.Null);
                }
            }

            return result;
        }

        // A file written by hand may leave children where their parents do not put them; putting them there is a change
        // that still has to be saved.
        private void PutChildrenInPlace()
        {
            var settled = new List<SceneEntity>(Entities);
            SceneHierarchy.Settle(this, null, settled);
            var written = history.Text;
            if (Write(settled) == written) return;
            Reset(settled);
            history.SetSaved(written);
        }

        private void Reset(IReadOnlyList<SceneEntity> entities) =>
            history = new History<IReadOnlyList<SceneEntity>>(entities, Write(entities), () => Changed?.Invoke());

        // One entity per line, so that version control shows exactly which entities changed.
        private static string Write(IReadOnlyList<SceneEntity> entities)
        {
            var to = new StringBuilder("{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": [");
            for (var i = 0; i < entities.Count; i++)
            {
                var entity = entities[i];
                to.Append(i == 0 ? "\n    {" : ",\n    {");
                if (entity.Name.Length > 0)
                {
                    to.Append("\"name\": ");
                    SceneValue.Quote(to, entity.Name);
                }

                if (entity.Components.Count > 0)
                {
                    if (entity.Name.Length > 0) to.Append(", ");
                    to.Append("\"components\": {");
                    for (var c = 0; c < entity.Components.Count; c++)
                    {
                        if (c > 0) to.Append(", ");
                        SceneValue.Quote(to, entity.Components[c].Key);
                        to.Append(": ");
                        SceneValue.WriteMembers(to, entity.Components[c].Fields);
                    }

                    to.Append('}');
                }

                to.Append('}');
            }

            return to.Append(entities.Count == 0 ? "]\n}\n" : "\n  ]\n}\n").ToString();
        }
    }
}

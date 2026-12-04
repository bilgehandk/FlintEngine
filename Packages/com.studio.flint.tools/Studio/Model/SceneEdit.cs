using System.Collections.Generic;
using System.Globalization;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>
    /// The operations of one change to a <see cref="SceneDocument"/>. Everything done through one instance is applied
    /// together or, when any of it fails, not at all. Failures are <see cref="FlintAssetException"/>.
    /// </summary>
    public sealed class SceneEdit
    {
        private readonly SceneDocument document;
        internal readonly List<SceneEntity> Entities;

        internal SceneEdit(SceneDocument document, IReadOnlyList<SceneEntity> entities)
        {
            this.document = document;
            Entities = new List<SceneEntity>(entities);
        }

        /// <summary>Adds an entity at the end, or at <paramref name="index"/>, and returns its id.</summary>
        public int Add(string name = null, int index = -1)
        {
            name = name ?? string.Empty;
            RequireFreeName(name, -1);
            var entity = new SceneEntity(document.TakeId(), name, new SceneComponent[0]);
            Entities.Insert(index < 0 || index > Entities.Count ? Entities.Count : index, entity);
            return entity.Id;
        }

        /// <summary>Removes an entity; references to it become empty.</summary>
        public void Remove(int id)
        {
            var at = IndexOf(id);
            var name = Entities[at].Name;
            Entities.RemoveAt(at);
            if (name.Length > 0) Retarget(name, SceneValue.Null);
        }

        // An entity of another document at the end, under its own name or the next free numbered one.
        internal int Insert(SceneEntity source)
        {
            var name = source.Name.Length == 0 || !Entities.Exists(e => e.Name == source.Name) ? source.Name : NextName(source.Name);
            var copy = new SceneEntity(document.TakeId(), name, document.Referring(source.Components, source.Name, name));
            Entities.Add(copy);
            return copy.Id;
        }

        /// <summary>Copies an entity behind the original, under the next free numbered name, and returns the copy's id.</summary>
        public int Duplicate(int id)
        {
            var at = IndexOf(id);
            var source = Entities[at];
            var copy = new SceneEntity(document.TakeId(), source.Name.Length == 0 ? string.Empty : NextName(source.Name), source.Components);
            Entities.Insert(at + 1, copy);
            return copy.Id;
        }

        /// <summary>Renames an entity; references follow. A referenced entity cannot lose its name.</summary>
        public void Rename(int id, string name)
        {
            name = name ?? string.Empty;
            var at = IndexOf(id);
            var old = Entities[at].Name;
            if (old == name) return;
            RequireFreeName(name, id);
            if (name.Length == 0 && IsReferred(old))
                throw new FlintAssetException($"'{old}' is referred to by other entities, so it needs a name.");
            Entities[at] = Entities[at].WithName(name);
            if (old.Length > 0) Retarget(old, SceneValue.Text(name));
        }

        /// <summary>Moves an entity to a position in the list, which is also its draw order within a layer.</summary>
        public void Reorder(int id, int index)
        {
            var at = IndexOf(id);
            var entity = Entities[at];
            Entities.RemoveAt(at);
            Entities.Insert(index < 0 ? 0 : index > Entities.Count ? Entities.Count : index, entity);
        }

        /// <summary>Adds a component with all fields at their defaults.</summary>
        public void AddComponent(int id, string key)
        {
            Describe(key);
            var at = IndexOf(id);
            if (Entities[at].Component(key) != null) throw new FlintAssetException($"The entity already has '{key}'.");
            var components = new List<SceneComponent>(Entities[at].Components)
                { new SceneComponent(key, new KeyValuePair<string, SceneValue>[0]) };
            Entities[at] = Entities[at].WithComponents(components);
        }

        /// <summary>Removes a component.</summary>
        public void RemoveComponent(int id, string key)
        {
            var at = IndexOf(id);
            var components = new List<SceneComponent>(Entities[at].Components);
            if (components.RemoveAll(c => c.Key == key) == 0) throw new FlintAssetException($"The entity has no '{key}'.");
            Entities[at] = Entities[at].WithComponents(components);
        }

        /// <summary>Writes a field.</summary>
        public void Set(int id, string key, string field, SceneValue value) =>
            Replace(id, key, field, value ?? SceneValue.Null);

        /// <summary>Removes a written field, so that the default applies again.</summary>
        public void Reset(int id, string key, string field) => Replace(id, key, field, null);

        private void Replace(int id, string key, string field, SceneValue value)
        {
            if (Describe(key).Field(field) == null) throw new FlintAssetException($"'{key}' has no field '{field}'.");
            var at = IndexOf(id);
            var components = new List<SceneComponent>(Entities[at].Components);
            var index = components.FindIndex(c => c.Key == key);
            if (index < 0) throw new FlintAssetException($"The entity has no '{key}'.");
            components[index] = components[index].With(field, value);
            Entities[at] = Entities[at].WithComponents(components);
        }

        private ComponentDescription Describe(string key) =>
            document.Description(key) ?? throw new FlintAssetException($"There is no component '{key}'.");

        private int IndexOf(int id)
        {
            var at = Entities.FindIndex(e => e.Id == id);
            return at >= 0 ? at : throw new FlintAssetException($"There is no entity with id {id}.");
        }

        private void RequireFreeName(string name, int except)
        {
            if (name.Length > 0 && Entities.Exists(e => e.Id != except && e.Name == name))
                throw new FlintAssetException($"The name '{name}' is already used.");
        }

        // "hero" and "hero 2" are followed by the first free "hero N".
        private string NextName(string name)
        {
            var space = name.LastIndexOf(' ');
            var stem = space > 0 && int.TryParse(name.Substring(space + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _)
                ? name.Substring(0, space)
                : name;
            for (var number = 2; ; number++)
            {
                var candidate = $"{stem} {number}";
                if (!Entities.Exists(e => e.Name == candidate)) return candidate;
            }
        }

        private bool IsReferred(string name)
        {
            foreach (var entity in Entities)
            foreach (var component in entity.Components)
            foreach (var field in component.Fields)
                if (document.Description(component.Key).Field(field.Key).Kind == FieldKind.Entity && field.Value.AsText() == name)
                    return true;
            return false;
        }

        // Entity fields that name `name` get the new value.
        private void Retarget(string name, SceneValue value)
        {
            for (var e = 0; e < Entities.Count; e++)
            {
                var components = new List<SceneComponent>(Entities[e].Components);
                var changed = false;
                for (var c = 0; c < components.Count; c++)
                {
                    var description = document.Description(components[c].Key);
                    foreach (var field in components[c].Fields)
                    {
                        if (description.Field(field.Key).Kind != FieldKind.Entity || field.Value.AsText() != name) continue;
                        components[c] = components[c].With(field.Key, value);
                        changed = true;
                    }
                }

                if (changed) Entities[e] = Entities[e].WithComponents(components);
            }
        }
    }
}

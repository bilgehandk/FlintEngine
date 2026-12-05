using Unity.Mathematics;
using System;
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

        /// <summary>Removes an entity and its children; references to them become empty.</summary>
        public void Remove(int id)
        {
            IndexOf(id);
            var gone = new List<SceneEntity>(SceneHierarchy.Descendants(Entities, id)) { Entities[IndexOf(id)] };
            foreach (var entity in gone) Entities.RemoveAt(IndexOf(entity.Id));
            foreach (var entity in gone)
                if (entity.Name.Length > 0) Retarget(entity.Name, SceneValue.Null);
        }

        /// <summary>Whether the scene, as this change has left it, still has the entity.</summary>
        public bool Contains(int id) => Entities.Exists(e => e.Id == id);

        /// <summary>
        /// Makes an entity the child of another, which keeps its place in the world; -1 sets it free. An unnamed parent
        /// is given a name, as children find their parent by name.
        /// </summary>
        public void SetParent(int id, int parent)
        {
            var child = Entities[IndexOf(id)];
            if (parent < 0)
            {
                if (child.Component(SceneHierarchy.Child) != null) RemoveComponent(id, SceneHierarchy.Child);
                return;
            }

            if (parent == id || SceneHierarchy.IsBelow(Entities, parent, id))
                throw new FlintAssetException("An entity cannot be its own parent, nor the parent of its own parent.");
            var above = Entities[IndexOf(parent)];
            if (above.Component("flint.position") == null)
                throw new FlintAssetException("A parent needs a position for its children to follow.");
            var name = above.Name;
            if (name.Length == 0) Rename(parent, name = FreeName("entity"));
            if (child.Component("flint.position") == null) AddComponent(id, "flint.position");
            if (child.Component(SceneHierarchy.Child) == null) AddComponent(id, SceneHierarchy.Child);
            Set(id, SceneHierarchy.Child, "Parent", SceneValue.Text(name));
        }

        // The name itself when no entity has it, else the first free "name-N".
        internal string FreeName(string name)
        {
            var candidate = name;
            for (var number = 2; Entities.Exists(e => e.Name == candidate); number++)
                candidate = name + "-" + number.ToString(CultureInfo.InvariantCulture);
            return candidate;
        }

        // A new entity linked to a prefab, at the end, under the prefab entity's name or the next free numbered one.
        internal int Place(string prefab, float x, float y)
        {
            var id = Link(prefab);
            if (Find(id).Component("flint.position") == null) AddComponent(id, "flint.position");
            Set(id, "flint.position", "Value", SceneValue.Vector(x, y));
            return id;
        }

        // The same in space; the transform before a step starts at the place too.
        internal int Place(string prefab, float3 at)
        {
            var id = Link(prefab);
            if (Find(id).Component(SceneSpace.PositionKey) == null) AddComponent(id, SceneSpace.PositionKey);
            Set(id, SceneSpace.PositionKey, "Value", SceneValue.Vector(at.x, at.y, at.z));
            if (Find(id).Component(SceneSpace.PreviousKey) != null)
                Set(id, SceneSpace.PreviousKey, "Position", SceneValue.Vector(at.x, at.y, at.z));
            return id;
        }

        private SceneEntity Find(int id) => Entities[IndexOf(id)];

        // A new entity that is a copy of a prefab, under a free name.
        private int Link(string prefab)
        {
            var source = document.Prefabs.Find(prefab);
            var name = source.Name.Length == 0 || !Entities.Exists(e => e.Name == source.Name) ? source.Name : NextName(source.Name);
            var link = new PrefabLink(document.Prefabs, prefab, new SceneComponent[0], new string[0]);
            var entity = new SceneEntity(document.TakeId(), name, link);
            Entities.Add(entity);
            return entity.Id;
        }

        // Links an entity to a prefab, keeping its components: what equals the prefab is no longer its own.
        internal void Link(int id, string prefab)
        {
            var at = IndexOf(id);
            var entity = Entities[at];
            var link = new PrefabLink(document.Prefabs, prefab, new SceneComponent[0], new string[0]);
            Entities[at] = entity.WithLink(link.Holding(entity.Name, entity.Components));
        }

        /// <summary>Drops everything a linked entity has of its own, but where it is. Others are left alone.</summary>
        public void RevertToPrefab(int id)
        {
            var at = IndexOf(id);
            var entity = Entities[at];
            if (entity.Link != null) Entities[at] = entity.WithLink(entity.Link.Reverted(entity.Name));
        }

        /// <summary>Gives a linked entity all of its components as its own and ends the link.</summary>
        public void Unpack(int id)
        {
            var at = IndexOf(id);
            if (Entities[at].Link != null) Entities[at] = Entities[at].Unlinked();
        }

        // Works out anew what differs, after the prefab has changed.
        internal void Rebase(int id)
        {
            var at = IndexOf(id);
            Entities[at] = Entities[at].WithComponents(Entities[at].Components);
        }

        /// <summary>
        /// Copies an entity and its children behind the originals, under the next free numbered names; references among
        /// them point at the copies. Returns the id of the copy of the entity.
        /// </summary>
        public int Duplicate(int id)
        {
            var originals = new List<SceneEntity> { Entities[IndexOf(id)] };
            originals.AddRange(SceneHierarchy.Descendants(Entities, id));
            var at = 0;
            foreach (var original in originals) at = Math.Max(at, IndexOf(original.Id));
            var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
            var copies = new List<SceneEntity>(originals.Count);
            foreach (var original in originals)
            {
                var name = original.Name.Length == 0 ? string.Empty : NextName(original.Name);
                if (name.Length > 0) renamed.Add(original.Name, name);
                var copy = original.As(document.TakeId(), name);
                copies.Add(copy);
                // In the list at once, so that the next name is chosen around it.
                Entities.Insert(++at, copy);
            }

            foreach (var copy in copies)
            {
                var index = IndexOf(copy.Id);
                Entities[index] = Entities[index].WithComponents(Renamed(copy.Components, renamed));
            }

            return copies[0].Id;
        }

        // Adds copied entities under free names and returns the ids of those that are not children of another of them.
        internal IReadOnlyList<int> Paste(IReadOnlyList<SceneEntity> copied, float3? at)
        {
            var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
            var ids = new List<int>(copied.Count);
            foreach (var entity in copied)
            {
                var name = entity.Name;
                if (name.Length > 0 && Entities.Exists(e => e.Name == name)) name = NextName(name);
                if (entity.Name.Length > 0 && !renamed.ContainsKey(entity.Name)) renamed.Add(entity.Name, name);
                var copy = entity.WithName(name);
                ids.Add(copy.Id);
                Entities.Add(copy);
            }

            var roots = new List<int>();
            foreach (var id in ids)
            {
                var index = IndexOf(id);
                var components = new List<SceneComponent>(Entities[index].Components);
                var root = true;
                for (var c = components.Count - 1; c >= 0; c--)
                {
                    var description = Describe(components[c].Key);
                    var orphaned = false;
                    foreach (var field in new List<KeyValuePair<string, SceneValue>>(components[c].Fields))
                    {
                        var to = field.Value.AsText();
                        if (description.Field(field.Key).Kind != FieldKind.Entity || to == null) continue;
                        var link = components[c].Key == SceneHierarchy.Child && field.Key == "Parent";
                        if (renamed.TryGetValue(to, out var copy))
                        {
                            components[c] = components[c].With(field.Key, SceneValue.Text(copy));
                            if (link) root = false;
                        }
                        else if (!Entities.Exists(e => e.Name == to))
                        {
                            components[c] = components[c].With(field.Key, SceneValue.Null);
                            orphaned |= link;
                        }
                    }

                    // A child without its parent is an entity of its own, where it was.
                    if (orphaned) components.RemoveAt(c);
                }

                Entities[index] = Entities[index].WithComponents(components);
                if (root) roots.Add(id);
            }

            if (at.HasValue) MoveTo(ids, roots[0], at.Value);
            return roots;
        }

        // Moves entities together so that `anchor` lands on a point; a point without a depth is one of the plane.
        private void MoveTo(IReadOnlyList<int> ids, int anchor, float3 to)
        {
            var space = !float.IsNaN(to.z);
            var key = space ? SceneSpace.PositionKey : "flint.position";
            var size = space ? 3 : 2;
            var from = Vector(anchor, key, size);
            if (from == null) return;
            foreach (var id in ids)
            {
                var value = Vector(id, key, size);
                if (value == null) continue;
                for (var i = 0; i < size; i++) value[i] += to[i] - from[i];
                Set(id, key, "Value", space ? SceneValue.Vector(value[0], value[1], value[2]) : SceneValue.Vector(value[0], value[1]));
                if (space && Find(id).Component(SceneSpace.PreviousKey) != null)
                    Set(id, SceneSpace.PreviousKey, "Position", SceneValue.Vector(value[0], value[1], value[2]));
            }
        }

        private float[] Vector(int id, string key, int size)
        {
            var component = Find(id).Component(key);
            if (component == null) return null;
            return (component.Written("Value") ?? document.Description(key).Field("Value").Default).AsVector(size);
        }

        private IReadOnlyList<SceneComponent> Renamed(IReadOnlyList<SceneComponent> components, Dictionary<string, string> names)
        {
            var result = new List<SceneComponent>(components);
            for (var c = 0; c < result.Count; c++)
            {
                var description = document.Description(components[c].Key);
                foreach (var field in components[c].Fields)
                    if (description.Field(field.Key).Kind == FieldKind.Entity && field.Value.AsText() != null
                        && names.TryGetValue(field.Value.AsText(), out var next))
                        result[c] = result[c].With(field.Key, SceneValue.Text(next));
            }

            return result;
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

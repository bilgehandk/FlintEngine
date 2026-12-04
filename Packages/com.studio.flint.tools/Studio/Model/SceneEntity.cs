using System.Collections.Generic;

namespace Flint.Studio
{
    /// <summary>A component of an entity: only the fields the file writes. Immutable.</summary>
    public sealed class SceneComponent
    {
        internal SceneComponent(string key, IReadOnlyList<KeyValuePair<string, SceneValue>> fields)
        {
            Key = key;
            Fields = fields;
        }

        /// <summary>Component key.</summary>
        public string Key { get; }
        /// <summary>Written fields in file order.</summary>
        public IReadOnlyList<KeyValuePair<string, SceneValue>> Fields { get; }

        /// <summary>Whether the file writes this field.</summary>
        public bool Has(string field) => Written(field) != null;

        /// <summary>The written value, or null when the default applies.</summary>
        public SceneValue Written(string field)
        {
            foreach (var pair in Fields)
                if (pair.Key == field) return pair.Value;
            return null;
        }

        // Replaces a field in place, appends it, or removes it when the value is null.
        internal SceneComponent With(string field, SceneValue value)
        {
            var fields = new List<KeyValuePair<string, SceneValue>>(Fields);
            var at = fields.FindIndex(pair => pair.Key == field);
            if (value == null)
            {
                if (at >= 0) fields.RemoveAt(at);
            }
            else if (at >= 0) fields[at] = new KeyValuePair<string, SceneValue>(field, value);
            else fields.Add(new KeyValuePair<string, SceneValue>(field, value));

            return new SceneComponent(Key, fields);
        }
    }

    /// <summary>An entity of a scene document. Immutable; the document holds a new one after each change.</summary>
    public sealed class SceneEntity
    {
        private readonly IReadOnlyList<SceneComponent> written;

        internal SceneEntity(int id, string name, IReadOnlyList<SceneComponent> components)
        {
            Id = id;
            Name = name;
            written = components;
        }

        internal SceneEntity(int id, string name, PrefabLink link)
        {
            Id = id;
            Name = name;
            Link = link;
        }

        /// <summary>Stable handle for the editor; it is not saved.</summary>
        public int Id { get; }
        /// <summary>Name, empty when unnamed.</summary>
        public string Name { get; }
        /// <summary>The prefab the entity is linked to, or null.</summary>
        public string Prefab => Link?.Prefab;
        /// <summary>
        /// Components in file order. Those of a linked entity are its prefab's with its own differences laid over them.
        /// </summary>
        public IReadOnlyList<SceneComponent> Components => Link == null ? written : Link.Components(Name);
        internal PrefabLink Link { get; }

        /// <summary>The component with this key, or null.</summary>
        public SceneComponent Component(string key)
        {
            foreach (var component in Components)
                if (component.Key == key) return component;
            return null;
        }

        internal SceneEntity As(int id, string name) => Link == null ? new SceneEntity(id, name, written) : new SceneEntity(id, name, Link);
        internal SceneEntity WithName(string name) => As(Id, name);
        internal SceneEntity WithLink(PrefabLink link) => new SceneEntity(Id, Name, link);
        internal SceneEntity Unlinked() => new SceneEntity(Id, Name, Components);

        // A linked entity keeps only what differs from its prefab.
        internal SceneEntity WithComponents(IReadOnlyList<SceneComponent> components) =>
            Link == null ? new SceneEntity(Id, Name, components) : WithLink(Link.Holding(Name, components));
    }

    /// <summary>Something in a scene that will probably not look or behave as intended.</summary>
    public readonly struct SceneProblem
    {
        internal SceneProblem(int entityId, string message)
        {
            EntityId = entityId;
            Message = message;
        }

        /// <summary>The entity concerned.</summary>
        public int EntityId { get; }
        /// <summary>What is wrong.</summary>
        public string Message { get; }
    }
}

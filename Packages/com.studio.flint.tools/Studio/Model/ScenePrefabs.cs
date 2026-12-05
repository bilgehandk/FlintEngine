using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Core;

namespace Flint.Studio
{
    // What a document reads from its source folder: the prefabs its entities are linked to and the named sorting layers.
    // A prefab is read when first asked for and again on Refresh; what can no longer be read keeps its last form, so that
    // nothing shown depends on the state of the disk.
    internal sealed class PrefabLibrary
    {
        private readonly Dictionary<string, SceneEntity> read = new Dictionary<string, SceneEntity>(StringComparer.Ordinal);

        public PrefabLibrary(SceneDocument document) => Document = document;

        public SceneDocument Document { get; }
        /// <summary>Where the prefab files are, or null while nothing has asked for one.</summary>
        public string Folder { get; private set; }
        /// <summary>Grows with every Refresh, so that what was derived from a prefab is derived again.</summary>
        public int Version { get; private set; }
        public bool IsUsed => read.Count > 0;
        public Func<string, string> Files => Folder == null ? null : SceneJson.PrefabsIn(Folder);
        public SortingLayers Layers { get; set; } = SortingLayers.None;

        public void Use(string folder)
        {
            var full = Path.GetFullPath(folder);
            if (Folder != null && Folder != full)
                throw new FlintAssetException($"The prefabs of this scene are read from {Folder}.");
            if (Folder == null) Layers = SortingLayers.In(full);
            Folder = full;
        }

        public SceneEntity Find(string name)
        {
            if (read.TryGetValue(name, out var found)) return found;
            found = Document.ReadPrefab(Files?.Invoke(name) ?? throw new FlintAssetException($"There is no prefab '{name}'."));
            read.Add(name, found);
            return found;
        }

        // Whether the layers are other ones than before.
        public bool Refresh()
        {
            var before = Layers;
            try
            {
                Layers = SortingLayers.In(Folder);
            }
            catch (FlintAssetException)
            {
                // As with prefabs: the last readable list stays.
            }

            foreach (var name in read.Keys.ToList())
            {
                try
                {
                    var json = Files(name);
                    if (json != null) read[name] = Document.ReadPrefab(json);
                }
                catch (FlintAssetException)
                {
                    // The last readable form stays; compiling the scene names what is wrong with the file.
                }
            }

            Version++;
            return !before.Items.SequenceEqual(Layers.Items);
        }
    }

    // What an entity linked to a prefab keeps of its own: fields that differ and components that are added or removed.
    internal sealed class PrefabLink
    {
        private readonly PrefabLibrary library;
        private IReadOnlyList<SceneComponent> merged;
        private string mergedName;
        private int mergedVersion;

        public PrefabLink(PrefabLibrary library, string prefab, IReadOnlyList<SceneComponent> own, IReadOnlyList<string> removed)
        {
            this.library = library;
            Prefab = prefab;
            Own = own;
            Removed = removed;
        }

        public string Prefab { get; }
        public IReadOnlyList<SceneComponent> Own { get; }
        public IReadOnlyList<string> Removed { get; }
        public SceneEntity Source => library.Find(Prefab);

        // Whether a field says where this entity is among the others, which a prefab cannot know.
        public static bool IsPlace(string key, string field) =>
            key == SceneHierarchy.Child || key == "flint.position" && field == "Value"
            || key == SceneSpace.PositionKey && field == "Value" || key == SceneSpace.PreviousKey && field == "Position";

        // The prefab's components as an entity of this name inherits them: what the prefab calls itself means the entity.
        public IReadOnlyList<SceneComponent> Inherited(string entityName)
        {
            var source = Source;
            return library.Document.Referring(source.Components, source.Name, entityName);
        }

        // The components of the entity: the inherited ones with its own laid over them.
        public IReadOnlyList<SceneComponent> Components(string entityName)
        {
            if (merged != null && mergedName == entityName && mergedVersion == library.Version) return merged;
            var result = new List<SceneComponent>();
            var inherited = Inherited(entityName);
            foreach (var component in inherited)
            {
                if (Removed.Contains(component.Key)) continue;
                var mine = Find(Own, component.Key);
                var combined = component;
                if (mine != null)
                    foreach (var field in mine.Fields) combined = combined.With(field.Key, field.Value);
                result.Add(combined);
            }

            result.AddRange(Own.Where(c => Find(inherited, c.Key) == null));
            mergedName = entityName;
            mergedVersion = library.Version;
            return merged = result;
        }

        // The link that gives an entity of this name exactly these components.
        public PrefabLink Holding(string entityName, IReadOnlyList<SceneComponent> components)
        {
            var inherited = Inherited(entityName);
            var own = new List<SceneComponent>();
            foreach (var component in components)
            {
                var from = Find(inherited, component.Key);
                if (from == null)
                {
                    own.Add(component);
                    continue;
                }

                var kept = component.Fields.Where(f => IsPlace(component.Key, f.Key) || !Same(from, f.Key, f.Value)).ToList();
                if (kept.Count > 0) own.Add(new SceneComponent(component.Key, kept));
            }

            var removed = inherited.Where(c => Find(components, c.Key) == null).Select(c => c.Key).ToList();
            return new PrefabLink(library, Prefab, own, removed);
        }

        // The link without any difference but the place of the entity.
        public PrefabLink Reverted(string entityName)
        {
            var place = new List<SceneComponent>();
            foreach (var component in Components(entityName))
            {
                var fields = component.Fields.Where(f => IsPlace(component.Key, f.Key)).ToList();
                if (fields.Count > 0) place.Add(new SceneComponent(component.Key, fields));
            }

            return new PrefabLink(library, Prefab, place, new string[0]);
        }

        public static SceneComponent Find(IReadOnlyList<SceneComponent> components, string key)
        {
            foreach (var component in components)
                if (component.Key == key) return component;
            return null;
        }

        private bool Same(SceneComponent inherited, string field, SceneValue value)
        {
            var described = library.Document.Description(inherited.Key).Field(field);
            return Canonical(described, inherited.Written(field) ?? described.Default).Equals(Canonical(described, value));
        }

        // One spelling per value: files may write the same number or vector in several ways.
        private static SceneValue Canonical(FieldDescription field, SceneValue value)
        {
            if (field.Kind == FieldKind.Vector || field.Kind == FieldKind.IntegerVector)
                return SceneValue.Vector(value.AsVector(field.Size, field.Default.AsVector(field.Size)));
            return value.Kind == SceneValueKind.Number ? SceneValue.Number(value.AsNumber()) : value;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>The sorting layers of a source folder being edited. All changes can be undone.</summary>
    public sealed class LayerDocument : IEditedDocument
    {
        private readonly History<IReadOnlyList<SortingLayer>> history;

        private LayerDocument(string folder, IReadOnlyList<SortingLayer> layers)
        {
            Folder = folder;
            history = new History<IReadOnlyList<SortingLayer>>(layers, Write(layers), () => Changed?.Invoke());
        }

        /// <summary>The layers of a source folder; empty when it has no layer file yet.</summary>
        public static LayerDocument Load(string folder) => new LayerDocument(folder, SortingLayers.In(folder).Items);

        /// <summary>Raised after every change, undo and redo.</summary>
        public event Action Changed;

        /// <summary>An empty list for a folder that has no layer file.</summary>
        public static LayerDocument Empty(string folder) => new LayerDocument(folder, new SortingLayer[0]);

        /// <summary>Unsaved work against the text the file holds now.</summary>
        public static LayerDocument Restore(string folder, string unsaved, string saved)
        {
            var document = new LayerDocument(folder, SortingLayers.Parse(unsaved).Items);
            document.history.SetSaved(Write(SortingLayers.Parse(saved).Items));
            return document;
        }

        /// <summary>The source folder the layers belong to.</summary>
        public string Folder { get; }
        /// <summary>The layers, in file order.</summary>
        public IReadOnlyList<SortingLayer> Items => history.State;
        /// <summary>Whether there are changes that were not saved.</summary>
        public bool IsDirty => history.IsDirty;

        /// <inheritdoc />
        public bool CanUndo => history.Depth > 0;
        /// <inheritdoc />
        public bool CanRedo => history.CanRedo;
        /// <inheritdoc />
        public string ToJson() => history.Text;

        /// <summary>Adds a layer.</summary>
        public void Add(string name, short value) => Apply("Add layer", Items.Append(new SortingLayer(name, value)).ToArray());

        /// <summary>Renames the layer at an index; refused while a scene or prefab names it.</summary>
        public void Rename(int index, string name)
        {
            var layer = Items[index];
            if (layer.Name == name) return;
            RefuseWhileUsed(layer.Name);
            Replace("Rename layer", index, new SortingLayer(name, layer.Value));
        }

        /// <summary>Gives the layer at an index another value.</summary>
        public void SetValue(int index, short value) => Replace("Layer value", index, new SortingLayer(Items[index].Name, value));

        /// <summary>Removes the layer at an index; refused while a scene or prefab names it.</summary>
        public void Remove(int index)
        {
            RefuseWhileUsed(Items[index].Name);
            Apply("Remove layer", Items.Where((_, i) => i != index).ToArray());
        }

        /// <summary>Reverts the latest change.</summary>
        public void Undo() => history.Undo();

        /// <summary>Applies the latest reverted change again.</summary>
        public void Redo() => history.Redo();

        /// <summary>Writes the layer file.</summary>
        public void Save(string path)
        {
            File.WriteAllText(path, history.Text);
            history.MarkSaved();
        }

        private void Replace(string name, int index, SortingLayer layer)
        {
            var next = Items.ToArray();
            next[index] = layer;
            Apply(name, next);
        }

        private void Apply(string name, IReadOnlyList<SortingLayer> next)
        {
            var text = Write(next);
            if (text == history.Text) return;
            // The reader of the file decides what a list may hold.
            SortingLayers.Parse(text);
            history.Apply(name, next, text);
        }

        private static string Write(IReadOnlyList<SortingLayer> layers)
        {
            var text = new StringBuilder("{\n  \"format\": \"flint.layers\",\n  \"version\": 1,\n  \"layers\": [");
            for (var i = 0; i < layers.Count; i++)
            {
                text.Append(i == 0 ? "\n    {\"name\": " : ",\n    {\"name\": ");
                SceneValue.Quote(text, layers[i].Name);
                text.Append(", \"value\": ").Append(SceneValue.Number(layers[i].Value)).Append('}');
            }

            return text.Append(layers.Count == 0 ? "]\n}\n" : "\n  ]\n}\n").ToString();
        }

        // Scenes and prefabs refer to layers by name, so a name in use may not go away.
        private void RefuseWhileUsed(string name)
        {
            var users = Directory.GetFiles(Folder, "*.scene.json").Concat(Directory.GetFiles(Folder, "*.prefab.json"))
                .Where(file => Names(file, name)).Select(Path.GetFileName).OrderBy(file => file, StringComparer.Ordinal).ToList();
            if (users.Count > 0) throw new FlintAssetException($"Layer '{name}' is used by {string.Join(", ", users)}.");
        }

        private static bool Names(string file, string layer)
        {
            JsonValue root;
            try
            {
                root = JsonParser.Parse(File.ReadAllText(file));
            }
            catch (FlintAssetException)
            {
                return false;
            }

            var entities = root.Member("entities");
            if (entities?.Kind != JsonKind.Array) return false;
            return entities.Items.Any(entity =>
            {
                var written = entity.Member("components")?.Member("flint.sprite")?.Member("Layer");
                return written?.Kind == JsonKind.String && written.Text.Split('+', '-')[0] == layer;
            });
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>
    /// What an editor window works with: the open document, the selection and the operations on it. Every operation on
    /// the selection is a single undo step.
    /// </summary>
    public sealed class StudioSession
    {
        private const string Position = "flint.position";
        private const string Sprite = "flint.sprite";

        private readonly List<int> selection = new List<int>();

        /// <summary>Works on a document, saved to <paramref name="path"/> when given.</summary>
        public StudioSession(SceneDocument document, string path = null)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Path = path;
            document.Changed += OnDocumentChanged;
        }

        /// <summary>Opens a scene file.</summary>
        public static StudioSession Open(string path, ComponentSchema schema) =>
            new StudioSession(SceneDocument.Parse(File.ReadAllText(path), schema), path);

        /// <summary>Raised when the document or the selection changed.</summary>
        public event Action Changed;

        /// <summary>The scene.</summary>
        public SceneDocument Document { get; }
        /// <summary>The scene file, or null.</summary>
        public string Path { get; }
        /// <summary>Selected entity ids in the order they were selected.</summary>
        public IReadOnlyList<int> Selection => selection;

        /// <summary>Writes the file; a failure leaves the old file in place.</summary>
        public void Save()
        {
            if (Path == null) throw new InvalidOperationException("The scene has no file.");
            var temporary = Path + ".tmp";
            File.WriteAllText(temporary, Document.ToJson());
            if (File.Exists(Path)) File.Replace(temporary, Path, null);
            else File.Move(temporary, Path);
            Document.MarkSaved();
            Changed?.Invoke();
        }

        /// <summary>Replaces the selection.</summary>
        public void Select(params int[] ids)
        {
            var next = new List<int>();
            foreach (var id in ids)
                if (Document.Find(id) != null && !next.Contains(id)) next.Add(id);
            if (Same(next, selection)) return;
            selection.Clear();
            selection.AddRange(next);
            Changed?.Invoke();
        }

        /// <summary>Adds an entity to the selection, or takes it out.</summary>
        public void Toggle(int id)
        {
            if (!selection.Remove(id))
            {
                if (Document.Find(id) == null) return;
                selection.Add(id);
            }

            Changed?.Invoke();
        }

        /// <summary>Selects every entity.</summary>
        public void SelectAll()
        {
            var ids = new int[Document.Entities.Count];
            for (var i = 0; i < ids.Length; i++) ids[i] = Document.Entities[i].Id;
            Select(ids);
        }

        /// <summary>Adds an entity at a world position, with a sprite when one is named, and selects it.</summary>
        public void AddEntity(float x, float y, string sprite = null)
        {
            var id = 0;
            Document.Change("Add entity", edit =>
            {
                id = edit.Add();
                edit.AddComponent(id, Position);
                edit.Set(id, Position, "Value", SceneValue.Vector(x, y));
                if (sprite == null) return;
                edit.AddComponent(id, Sprite);
                edit.Set(id, Sprite, "Sprite", SceneValue.Text(sprite));
            });
            Select(id);
        }

        /// <summary>Copies the selected entities and selects the copies.</summary>
        public void DuplicateSelection()
        {
            var copies = new List<int>();
            Document.Change("Duplicate", edit =>
            {
                foreach (var id in selection) copies.Add(edit.Duplicate(id));
            });
            Select(copies.ToArray());
        }

        /// <summary>Removes the selected entities.</summary>
        public void DeleteSelection()
        {
            var ids = selection.ToArray();
            Document.Change("Delete", edit =>
            {
                foreach (var id in ids) edit.Remove(id);
            });
        }

        /// <summary>Moves the selected entities by a world offset.</summary>
        public void Nudge(float x, float y)
        {
            using var drag = new DragSession(Document, selection);
            drag.MoveBy(new float2(x, y), 0);
        }

        /// <summary>Component keys that every selected entity has, in the order of the first.</summary>
        public IReadOnlyList<string> SharedComponents()
        {
            var shared = new List<string>();
            if (selection.Count == 0) return shared;
            foreach (var component in Document.Find(selection[0]).Components)
                if (selection.TrueForAll(id => Document.Find(id).Component(component.Key) != null)) shared.Add(component.Key);
            return shared;
        }

        /// <summary>The value a field has on every selected entity, or null when they differ.</summary>
        public SceneValue SharedValue(string key, string field)
        {
            SceneValue shared = null;
            foreach (var id in selection)
            {
                var value = Document.Get(id, key, field);
                if (value == null || shared != null && !shared.Equals(value)) return null;
                shared = value;
            }

            return shared;
        }

        /// <summary>Whether any selected entity writes the field instead of using the default.</summary>
        public bool IsWritten(string key, string field) =>
            selection.Exists(id => Document.Find(id).Component(key)?.Has(field) == true);

        /// <summary>Writes a field on every selected entity that has the component.</summary>
        public void SetOnSelection(string key, string field, SceneValue value) =>
            OnSelected($"Set {field}", key, present: true, (edit, id) => edit.Set(id, key, field, value));

        /// <summary>Returns a field to its default on every selected entity that has the component.</summary>
        public void ResetOnSelection(string key, string field) =>
            OnSelected($"Reset {field}", key, present: true, (edit, id) => edit.Reset(id, key, field));

        /// <summary>Adds a component to the selected entities that lack it.</summary>
        public void AddComponentToSelection(string key) =>
            OnSelected("Add component", key, present: false, (edit, id) => edit.AddComponent(id, key));

        /// <summary>Removes a component from the selected entities that have it.</summary>
        public void RemoveComponentFromSelection(string key) =>
            OnSelected("Remove component", key, present: true, (edit, id) => edit.RemoveComponent(id, key));

        private void OnSelected(string name, string key, bool present, Action<SceneEdit, int> change) =>
            Document.Change(name, edit =>
            {
                foreach (var id in selection)
                    if (Document.Find(id).Component(key) != null == present) change(edit, id);
            });

        private void OnDocumentChanged()
        {
            selection.RemoveAll(id => Document.Find(id) == null);
            Changed?.Invoke();
        }

        private static bool Same(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++)
                if (a[i] != b[i]) return false;
            return true;
        }
    }
}

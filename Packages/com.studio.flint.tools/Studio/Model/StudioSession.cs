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

        // Which document each step of the shared history belongs to: true for the tiles.
        private readonly Stack<bool> done = new Stack<bool>();
        private readonly Stack<bool> undone = new Stack<bool>();
        private int sceneDepth;
        private int tileDepth;
        private bool travelling;

        /// <summary>
        /// Works on a scene, saved to <paramref name="path"/> when given, and on its tilemap (empty when not given).
        /// </summary>
        public StudioSession(SceneDocument document, string path = null, TilemapDocument tiles = null)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Path = path;
            Tiles = tiles ?? TilemapDocument.Empty();
            sceneDepth = document.UndoDepth;
            tileDepth = Tiles.UndoDepth;
            document.Changed += OnDocumentChanged;
            Tiles.Changed += OnTilesChanged;
        }

        /// <summary>Opens a scene file and the tilemap of the same name, if there is one.</summary>
        public static StudioSession Open(string path, ComponentSchema schema)
        {
            var tiles = TilesPathOf(path);
            return new StudioSession(SceneDocument.Parse(File.ReadAllText(path), schema), path,
                File.Exists(tiles) ? TilemapDocument.Parse(File.ReadAllText(tiles)) : null);
        }

        /// <summary>The tilemap file that belongs to a scene file.</summary>
        public static string TilesPathOf(string scenePath)
        {
            const string suffix = ".scene.json";
            var stem = scenePath.EndsWith(suffix, StringComparison.Ordinal) ? scenePath.Substring(0, scenePath.Length - suffix.Length) : scenePath;
            return stem + ".tilemap.json";
        }

        /// <summary>What <see cref="SceneDocument.Validate"/> finds, and tiles whose sprite is missing (entity id -1).</summary>
        public IReadOnlyList<SceneProblem> Problems(Func<string, bool> spriteExists)
        {
            var problems = new List<SceneProblem>(Document.Validate(spriteExists));
            foreach (var kind in Tiles.Kinds)
                if (!spriteExists(kind.Sprite)) problems.Add(new SceneProblem(-1, $"A tile uses the missing sprite '{kind.Sprite}'."));
            return problems;
        }

        /// <summary>
        /// Where the game's camera starts: on the entity called <c>player</c>, else in the middle of the positioned
        /// entities, else at the origin.
        /// </summary>
        public float2 CameraCenter
        {
            get
            {
                var any = false;
                float2 min = default, max = default;
                foreach (var entity in Document.Entities)
                {
                    var value = Document.Get(entity.Id, Position, "Value")?.AsVector(2);
                    if (value == null) continue;
                    var at = new float2(value[0], value[1]);
                    if (entity.Name == "player") return at;
                    min = any ? math.min(min, at) : at;
                    max = any ? math.max(max, at) : at;
                    any = true;
                }

                return (min + max) * 0.5f;
            }
        }

        /// <summary>The tilemap painted behind the scene.</summary>
        public TilemapDocument Tiles { get; }
        /// <summary>The tilemap file, or null.</summary>
        public string TilesPath => Path == null ? null : TilesPathOf(Path);
        /// <summary>Whether the scene or the tilemap has unsaved changes.</summary>
        public bool IsDirty => Document.IsDirty || Tiles.IsDirty;
        /// <summary>Whether <see cref="Undo"/> would do something.</summary>
        public bool CanUndo => done.Count > 0;
        /// <summary>Whether <see cref="Redo"/> would do something.</summary>
        public bool CanRedo => undone.Count > 0;
        /// <summary>Name of the latest change of either document, or null.</summary>
        public string UndoName => done.Count == 0 ? null : done.Peek() ? Tiles.UndoName : Document.UndoName;
        /// <summary>Name of the change to redo, or null.</summary>
        public string RedoName => undone.Count == 0 ? null : undone.Peek() ? Tiles.RedoName : Document.RedoName;

        /// <summary>Reverts the latest change, whether it was made to the scene or to the tiles.</summary>
        public void Undo() => Travel(done, undone, tiles =>
        {
            if (tiles) Tiles.Undo();
            else Document.Undo();
        });

        /// <summary>Applies the latest reverted change again.</summary>
        public void Redo() => Travel(undone, done, tiles =>
        {
            if (tiles) Tiles.Redo();
            else Document.Redo();
        });

        /// <summary>Raised when the document or the selection changed.</summary>
        public event Action Changed;

        /// <summary>The scene.</summary>
        public SceneDocument Document { get; }
        /// <summary>The scene file, or null.</summary>
        public string Path { get; }
        /// <summary>Selected entity ids in the order they were selected.</summary>
        public IReadOnlyList<int> Selection => selection;

        /// <summary>
        /// Writes the scene file and, when there are tiles or already was a file, the tilemap. A failure leaves the old
        /// files in place.
        /// </summary>
        public void Save()
        {
            if (Path == null) throw new InvalidOperationException("The scene has no file.");
            Write(Path, Document.ToJson());
            Document.MarkSaved();
            if (!Tiles.IsEmpty || File.Exists(TilesPath)) Write(TilesPath, Tiles.ToJson());
            Tiles.MarkSaved();
            Changed?.Invoke();
        }

        private static void Write(string path, string text)
        {
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, text);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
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
            Record(Document.UndoDepth, ref sceneDepth, false);
            selection.RemoveAll(id => Document.Find(id) == null);
            Changed?.Invoke();
        }

        private void OnTilesChanged()
        {
            Record(Tiles.UndoDepth, ref tileDepth, true);
            Changed?.Invoke();
        }

        // A deeper history of one document means it gained a step of its own.
        private void Record(int depth, ref int known, bool tiles)
        {
            if (!travelling && depth > known)
            {
                done.Push(tiles);
                undone.Clear();
            }

            known = depth;
        }

        private void Travel(Stack<bool> from, Stack<bool> to, Action<bool> move)
        {
            if (from.Count == 0) return;
            var tiles = from.Peek();
            travelling = true;
            try
            {
                move(tiles);
            }
            finally
            {
                travelling = false;
            }

            to.Push(from.Pop());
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

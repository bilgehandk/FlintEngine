using System;
using System.Collections.Generic;
using System.Globalization;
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

        // Which documents each step of the shared history belongs to; a step of several is undone together.
        private readonly Stack<Part> done = new Stack<Part>();
        private readonly Stack<Part> undone = new Stack<Part>();
        private int sceneDepth;
        private int tileDepth;
        private int timelineDepth;
        private readonly HashSet<int> hidden = new HashSet<int>();
        private bool travelling;

        [Flags]
        private enum Part
        {
            Scene = 1,
            Tiles = 2,
            Timeline = 4,
        }

        /// <summary>
        /// Works on a scene, saved to <paramref name="path"/> when given, and on its tilemap and timelines (empty when
        /// not given).
        /// </summary>
        public StudioSession(SceneDocument document, string path = null, TilemapDocument tiles = null, TimelineDocument timeline = null)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Path = path;
            Tiles = tiles ?? TilemapDocument.Empty();
            sceneDepth = document.UndoDepth;
            tileDepth = Tiles.UndoDepth;
            Timeline = timeline ?? TimelineDocument.Empty();
            timelineDepth = Timeline.UndoDepth;
            document.Changed += OnDocumentChanged;
            Tiles.Changed += OnTilesChanged;
            Timeline.Changed += OnTimelineChanged;
        }

        /// <summary>
        /// Opens a scene file with the tilemap and timelines of the same name, if there are any. Linked prefabs are read
        /// from <paramref name="prefabFolder"/>, by default the folder of the scene.
        /// </summary>
        public static StudioSession Open(string path, ComponentSchema schema, string prefabFolder = null)
        {
            var tiles = TilesPathOf(path);
            var timeline = TimelinePathOf(path);
            return new StudioSession(SceneDocument.Parse(File.ReadAllText(path), schema, prefabFolder ?? FolderOf(path)), path,
                File.Exists(tiles) ? TilemapDocument.Parse(File.ReadAllText(tiles)) : null,
                File.Exists(timeline) ? TimelineDocument.Parse(File.ReadAllText(timeline)) : null);
        }

        /// <summary>The folder of a file, where a scene looks for its prefabs.</summary>
        public static string FolderOf(string path) => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));

        /// <summary>The tilemap file that belongs to a scene file.</summary>
        public static string TilesPathOf(string scenePath) => Beside(scenePath, ".tilemap.json");

        /// <summary>The timeline file that belongs to a scene file.</summary>
        public static string TimelinePathOf(string scenePath) => Beside(scenePath, ".timeline.json");

        private static string Beside(string scenePath, string ending)
        {
            const string suffix = ".scene.json";
            var stem = scenePath.EndsWith(suffix, StringComparison.Ordinal) ? scenePath.Substring(0, scenePath.Length - suffix.Length) : scenePath;
            return stem + ending;
        }

        /// <summary>What <see cref="SceneDocument.Validate"/> finds, and tiles whose sprite is missing (entity id -1).</summary>
        public IReadOnlyList<SceneProblem> Problems(Func<string, bool> spriteExists, Func<string, bool> meshExists = null,
            Func<string, bool> materialExists = null)
        {
            var problems = new List<SceneProblem>(Document.Validate(spriteExists, meshExists, materialExists));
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
        /// <summary>The keyframe clips of the scene.</summary>
        public TimelineDocument Timeline { get; }
        /// <summary>The timeline file, or null.</summary>
        public string TimelinePath => Path == null ? null : TimelinePathOf(Path);
        /// <summary>Whether the scene, the tilemap or the timelines have unsaved changes.</summary>
        public bool IsDirty => Document.IsDirty || Tiles.IsDirty || Timeline.IsDirty;
        /// <summary>Whether <see cref="Undo"/> would do something.</summary>
        public bool CanUndo => done.Count > 0;
        /// <summary>Whether <see cref="Redo"/> would do something.</summary>
        public bool CanRedo => undone.Count > 0;
        /// <summary>Name of the latest change of any of the documents, or null.</summary>
        public string UndoName => done.Count == 0 ? null
            : (done.Peek() & Part.Scene) != 0 ? Document.UndoName : done.Peek() == Part.Tiles ? Tiles.UndoName : Timeline.UndoName;
        /// <summary>Name of the change to redo, or null.</summary>
        public string RedoName => undone.Count == 0 ? null
            : (undone.Peek() & Part.Scene) != 0 ? Document.RedoName : undone.Peek() == Part.Tiles ? Tiles.RedoName : Timeline.RedoName;

        /// <summary>Reverts the latest change, whether it was made to the scene, the tiles or the timelines.</summary>
        public void Undo() => Travel(done, undone, part =>
        {
            if ((part & Part.Timeline) != 0) Timeline.Undo();
            if ((part & Part.Tiles) != 0) Tiles.Undo();
            if ((part & Part.Scene) != 0) Document.Undo();
        });

        /// <summary>Applies the latest reverted change again.</summary>
        public void Redo() => Travel(undone, done, part =>
        {
            if ((part & Part.Scene) != 0) Document.Redo();
            if ((part & Part.Tiles) != 0) Tiles.Redo();
            if ((part & Part.Timeline) != 0) Timeline.Redo();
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
        /// Writes the scene file and, when there are tiles or clips or already was a file, the tilemap and the
        /// timelines. A failure leaves the old files in place.
        /// </summary>
        public void Save()
        {
            if (Path == null) throw new InvalidOperationException("The scene has no file.");
            Write(Path, Document.ToJson());
            Document.MarkSaved();
            if (!Tiles.IsEmpty || File.Exists(TilesPath)) Write(TilesPath, Tiles.ToJson());
            Tiles.MarkSaved();
            if (!Timeline.IsEmpty || File.Exists(TimelinePath)) Write(TimelinePath, Timeline.ToJson());
            Timeline.MarkSaved();
            Changed?.Invoke();
        }

        internal static void Write(string path, string text)
        {
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, text);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }

        /// <summary>The prefab file <see cref="SavePrefab"/> would write for an entity.</summary>
        public string PrefabPath(int id, string folder)
        {
            var entity = Document.Find(id) ?? throw new FlintAssetException("There is no such entity.");
            var stem = AssetCatalog.Clean(entity.Name);
            return System.IO.Path.Combine(folder, (stem.Length == 0 ? "prefab" : stem) + ".prefab.json").Replace('\\', '/');
        }

        /// <summary>
        /// Writes an entity into a prefab file of its own, <c>name.prefab.json</c>, and returns its path. References to
        /// other entities are left empty. An existing file is only written over when <paramref name="replace"/> is set.
        /// </summary>
        public string SavePrefab(int id, string folder, bool replace = false)
        {
            var path = PrefabPath(id, folder);
            if (!replace && File.Exists(path)) throw new FlintAssetException($"There already is {path}.");
            Write(path, Document.Only(id));
            if (Document.PrefabFolder == System.IO.Path.GetFullPath(folder)) Document.RefreshPrefabs();
            return path;
        }

        /// <summary>Places an entity linked to a prefab file at a world position and selects it.</summary>
        public void AddPrefab(string path, float x, float y)
        {
            var prefab = Use(path);
            var id = 0;
            Document.Change("Place prefab", edit => id = edit.Place(prefab, x, y));
            Select(id);
        }

        /// <summary>Places an entity linked to a prefab file at a place in space and selects it.</summary>
        public void AddPrefab(string path, float3 at)
        {
            var prefab = Use(path);
            var id = 0;
            Document.Change("Place prefab", edit => id = edit.Place(prefab, at));
            Select(id);
        }

        /// <summary>Whether the entity of a prefab file has a place in space.</summary>
        public bool IsSpacePrefab(string path) =>
            Document.ReadPrefab(File.ReadAllText(path)).Component(SceneSpace.PositionKey) != null;

        /// <summary>Links an entity to a prefab file, so that it follows the file from now on.</summary>
        public void LinkToPrefab(int id, string path)
        {
            var prefab = Use(path);
            Document.Change("Link to prefab", edit => edit.Link(id, prefab));
        }

        /// <summary>
        /// Writes what a linked entity has of its own, except its place, into its prefab file, which is returned. Every
        /// other copy follows.
        /// </summary>
        public string ApplyToPrefab(int id)
        {
            var name = Document.Find(id)?.Prefab ?? throw new FlintAssetException("The entity is not linked to a prefab.");
            var path = System.IO.Path.Combine(Document.PrefabFolder, name + ".prefab.json");
            Write(path, Document.Applied(id));
            Document.RefreshPrefabs();
            Document.Change("Apply to prefab", edit => edit.Rebase(id));
            return path;
        }

        /// <summary>Makes the selected linked entities like their prefabs again, where they are.</summary>
        public void RevertSelectionToPrefab() => Document.Change("Revert to prefab", edit =>
        {
            foreach (var id in selection) edit.RevertToPrefab(id);
        });

        /// <summary>Ends the link of the selected entities; they keep what they have.</summary>
        public void UnpackSelection() => Document.Change("Unpack prefab", edit =>
        {
            foreach (var id in selection) edit.Unpack(id);
        });

        // The name of a prefab file, once the document reads prefabs from its folder and has seen what it holds now.
        private string Use(string path)
        {
            const string suffix = ".prefab.json";
            var file = System.IO.Path.GetFileName(path);
            if (!file.EndsWith(suffix, StringComparison.Ordinal)) throw new FlintAssetException($"{file} is not a prefab file.");
            var name = file.Substring(0, file.Length - suffix.Length);
            Document.Prefabs.Use(FolderOf(path));
            Document.Prefabs.Refresh();
            Document.Prefabs.Find(name);
            return name;
        }

        /// <summary>Whether the editor keeps an entity out of sight. The scene file knows nothing of it.</summary>
        public bool IsHidden(int id) => hidden.Contains(id);

        /// <summary>Whether any entity is hidden.</summary>
        public bool AnyHidden => hidden.Count > 0;

        /// <summary>Hides an entity from the editor's view, or shows it again.</summary>
        public void ToggleHidden(int id)
        {
            if (!hidden.Remove(id))
            {
                if (Document.Find(id) == null) return;
                hidden.Add(id);
            }

            Changed?.Invoke();
        }

        /// <summary>Shows every hidden entity again.</summary>
        public void ShowAll()
        {
            if (hidden.Count == 0) return;
            hidden.Clear();
            Changed?.Invoke();
        }

        /// <summary>Renames an entity; references and its timelines follow, as one step.</summary>
        public void Rename(int id, string name)
        {
            var old = Document.Find(id)?.Name ?? string.Empty;
            var animated = old.Length > 0 && Timeline.ClipsOf(old).Count > 0;
            if (animated && string.IsNullOrEmpty(name))
                throw new FlintAssetException($"'{old}' has timelines, so it needs a name.");
            Together(() =>
            {
                if (Document.Change("Rename", edit => edit.Rename(id, name)) && animated) Timeline.RenameEntity(old, name);
            });
        }

        /// <summary>
        /// Adds a clip for an entity and returns its index; an entity without a name is given one first, as clips find
        /// their entity by name.
        /// </summary>
        public int AddTimeline(int id)
        {
            var entity = Document.Find(id) ?? throw new FlintAssetException("There is no such entity.");
            var name = entity.Name;
            var clip = 0;
            Together(() =>
            {
                if (name.Length == 0)
                {
                    name = "entity";
                    for (var i = 2; NameTaken(name); i++) name = "entity-" + i.ToString(CultureInfo.InvariantCulture);
                    Document.Change("Rename", edit => edit.Rename(id, name));
                }

                clip = Timeline.Add(name);
            });
            return clip;
        }

        private bool NameTaken(string name)
        {
            foreach (var entity in Document.Entities)
                if (entity.Name == name) return true;
            return false;
        }

        // Everything the action changes becomes one step of the shared history.
        private void Together(Action action)
        {
            var before = done.Count;
            action();
            var joined = default(Part);
            var count = done.Count - before;
            for (var i = 0; i < count; i++) joined |= done.Pop();
            if (count > 0) done.Push(joined);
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

        /// <summary>Adds an entity at a place in space, with a mesh when one is named, and selects it.</summary>
        public void AddSpaceEntity(float3 at, string mesh = null, string material = null)
        {
            var id = 0;
            Document.Change("Add entity", edit =>
            {
                id = edit.Add();
                edit.AddComponent(id, SceneSpace.PositionKey);
                edit.Set(id, SceneSpace.PositionKey, "Value", SceneValue.Vector(at.x, at.y, at.z));
                if (mesh == null) return;
                edit.AddComponent(id, SceneSpace.MeshKey);
                edit.Set(id, SceneSpace.MeshKey, "Mesh", SceneValue.Text(mesh));
                if (material != null) edit.Set(id, SceneSpace.MeshKey, "Material", SceneValue.Text(material));
            });
            Select(id);
        }

        /// <summary>Moves the selected 3D entities by a distance, as one step.</summary>
        public void NudgeSpace(float3 delta)
        {
            using var drag = new SpaceTransform(Document, selection);
            drag.Move(delta, 0);
        }

        /// <summary>
        /// Makes an entity the child of another, keeping its place in the world; -1 sets it free, as one step.
        /// </summary>
        public void SetParent(int id, int parent) =>
            Document.Change(parent < 0 ? "Unparent" : "Parent", edit => edit.SetParent(id, parent));

        /// <summary>Makes the entities selected before the last one its children.</summary>
        public void ParentSelection()
        {
            if (selection.Count < 2) return;
            var parent = selection[selection.Count - 1];
            Document.Change("Parent", edit =>
            {
                foreach (var id in selection)
                    if (id != parent) edit.SetParent(id, parent);
            });
        }

        /// <summary>Sets the selected entities free of their parents, where they are.</summary>
        public void UnparentSelection() =>
            Document.Change("Unparent", edit =>
            {
                foreach (var id in selection) edit.SetParent(id, -1);
            });

        /// <summary>Copies the selected entities, with their children, and selects the copies.</summary>
        public void DuplicateSelection()
        {
            var copies = new List<int>();
            Document.Change("Duplicate", edit =>
            {
                // A selected child of a selected entity is copied with it.
                foreach (var id in selection)
                    if (!selection.Exists(other => other != id && SceneHierarchy.IsBelow(Document.Entities, id, other)))
                        copies.Add(edit.Duplicate(id));
            });
            Select(copies.ToArray());
        }

        /// <summary>
        /// The selected entities and their children as scene text, for a clipboard; null when nothing is selected.
        /// </summary>
        public string CopySelection() => selection.Count == 0 ? null : Document.TextOf(selection);

        /// <summary>Copies the selection and removes it. Null, and nothing removed, when nothing is selected.</summary>
        public string CutSelection()
        {
            var text = CopySelection();
            if (text != null) DeleteSelection();
            return text;
        }

        /// <summary>
        /// Adds the entities of copied text, under free names, and selects those that are not children of another pasted
        /// one. A reference to an entity that was not copied is kept when this scene has the name. Text that is not a
        /// scene with entities is refused with a <see cref="FlintAssetException"/>.
        /// </summary>
        public void Paste(string text) => Paste(text, null);

        /// <summary>Pastes so that the first pasted entity lies at <paramref name="at"/> and the others as they were to it.</summary>
        public void PasteAt(string text, float2 at) => Paste(text, new float3(at, float.NaN));

        /// <summary>The same in space.</summary>
        public void PasteAt(string text, float3 at) => Paste(text, (float3?)at);

        private void Paste(string text, float3? at)
        {
            var copied = Document.Read(text);
            var roots = new List<int>();
            Document.Change("Paste", edit => roots.AddRange(edit.Paste(copied, at)));
            Select(roots.ToArray());
        }

        /// <summary>Removes the selected entities and their children.</summary>
        public void DeleteSelection()
        {
            var ids = selection.ToArray();
            Document.Change("Delete", edit =>
            {
                // A child may be gone already, with its parent.
                foreach (var id in ids)
                    if (edit.Contains(id)) edit.Remove(id);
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
            selection.Exists(id => Document.Find(id).Prefab == null
                ? Document.Find(id).Component(key)?.Has(field) == true
                : Document.IsOverridden(id, key, field));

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
            Record(Document.UndoDepth, ref sceneDepth, Part.Scene);
            selection.RemoveAll(id => Document.Find(id) == null);
            Changed?.Invoke();
        }

        private void OnTilesChanged()
        {
            Record(Tiles.UndoDepth, ref tileDepth, Part.Tiles);
            Changed?.Invoke();
        }

        private void OnTimelineChanged()
        {
            Record(Timeline.UndoDepth, ref timelineDepth, Part.Timeline);
            Changed?.Invoke();
        }

        // A deeper history of one document means it gained a step of its own.
        private void Record(int depth, ref int known, Part part)
        {
            if (!travelling && depth > known)
            {
                done.Push(part);
                undone.Clear();
            }

            known = depth;
        }

        private void Travel(Stack<Part> from, Stack<Part> to, Action<Part> move)
        {
            if (from.Count == 0) return;
            var part = from.Peek();
            travelling = true;
            try
            {
                move(part);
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

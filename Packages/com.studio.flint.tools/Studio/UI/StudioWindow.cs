using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Host;
using Flint.Tools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;
using UnityEditor.UIElements;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>One line of the menu that opens in the scene view; a null title stands for a dividing line.</summary>
    internal readonly struct SceneMenuItem
    {
        public SceneMenuItem(string title, bool enabled, Action run)
        {
            Title = title;
            Enabled = enabled;
            Run = run;
        }

        public string Title { get; }
        public bool Enabled { get; }
        public Action Run { get; }
    }

    /// <summary>
    /// Flint Studio: hierarchy, scene view, inspector and problems for the scene files of the game
    /// (menu <c>Flint → Studio</c>). It edits the JSON sources, so what you see is what version control sees.
    /// </summary>
    public sealed class StudioWindow : EditorWindow
    {
        private const string SourceFolder = "Assets/Game/Source";
        // How tall the lower panel is when only its tabs are left.
        private const float TabBarHeight = 27;
        private static readonly (string label, float step)[] Snaps = { ("Snap off", 0), ("Snap 0.25", 0.25f), ("Snap 0.5", 0.5f), ("Snap 1", 1) };

        // Survive script reloads and entering play mode, including unsaved work.
        [SerializeField] private string scenePath;
        [SerializeField] private string unsavedText;
        [SerializeField] private string unsavedTiles;
        [SerializeField] private string unsavedTimeline;
        [SerializeField] private Vector2 viewCenter;
        [SerializeField] private float viewHalfHeight;
        [SerializeField] private string screenId;
        [SerializeField] private bool screenLandscape;
        [SerializeField] private float screenHeight = 2 * ScenePlayApp.FollowHalfHeight;

        private StudioSession session;
        private ScenePreview preview;
        private HierarchyPanel hierarchy;
        private SceneViewPanel scene;
        private InspectorPanel inspector;
        private CommandPalette palette;
        private ToastStack toasts;
        private CommandPalette shortcuts;
        private Label unsaved;
        private ListView problemList;
        private AssetsPanel assets;
        private TabPanel tabs;
        private AtlasPanel atlas;
        private PerfPanel performance;
        private TilePalette tilePalette;
        private TabPanel lower;
        private TimelinePanel timeline;
        private ConsolePanel console;
        private readonly ConsoleLog log = new ConsoleLog();
        private readonly Dictionary<SceneTool, ToolbarToggle> toolButtons = new Dictionary<SceneTool, ToolbarToggle>();
        private static readonly (SceneTool tool, string key)[] Tools =
        {
            (SceneTool.Select, "V"), (SceneTool.Move, "W"), (SceneTool.Rotate, "E"), (SceneTool.Scale, "R"),
            (SceneTool.Paint, "B"), (SceneTool.Erase, "X"), (SceneTool.Rectangle, "U"), (SceneTool.Fill, "G"),
        };
        private static readonly string[] ShortNames = { "Select", "Move", "Rotate", "Scale", "Paint", "Erase", "Rect", "Fill" };
        private DropdownField sceneChoice;
        private ToolbarButton undo, redo, save;
        private Label status, pointer, statistics;
        private readonly List<SceneProblem> problems = new List<SceneProblem>();
        private List<StudioCommand> commands;

        /// <summary>The open session, or null.</summary>
        public StudioSession Session => session;

        /// <summary>Opens or focuses the window.</summary>
#if UNITY_EDITOR
        [MenuItem("Flint/Studio %#f")]
#endif
        public static StudioWindow Open()
        {
            var window = GetWindow<StudioWindow>();
            window.titleContent = new GUIContent("Flint Studio");
            window.minSize = new Vector2(900, 500);
            return window;
        }

        private void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("studio");
            var style = StudioShell.Style;
            if (style != null) root.styleSheets.Add(style);
            commands = CreateCommands();

            root.Add(MenuBar());
            root.Add(Toolbar());
            hierarchy = new HierarchyPanel(() => Run("Add entity"), id =>
            {
                session.Select(id);
                scene.Frame(true);
            }, name => preview?.Picture(name));
            hierarchy.Menu += at => OpenMenu(StudioMenus.Entity, new Rect(at, Vector2.zero));
            hierarchy.Reparent += (child, parent) => Attempt(() => session.SetParent(child, parent));
            hierarchy.Renamed += (id, name) => Attempt(() => session.Rename(id, name));
            scene = new SceneViewPanel(() => preview, text => pointer.text = text);
            scene.Redrawn += ShowStatistics;
            if (ShowSceneMenu == null) ShowSceneMenu = DropDown;
            scene.ContextRequested += (at, local) =>
            {
                if (session != null) OpenSceneMenu(at, local);
            };
            scene.Refused += message => Report(message, true);
            tilePalette = new TilePalette(name => preview?.Picture(name), () => preview?.SpriteNames ?? (IReadOnlyList<string>)new string[0]);
            tilePalette.Chosen += kind =>
            {
                scene.Brush = kind;
                ShowPalette();
            };
            tilePalette.Solidity += (kind, solid) => Attempt(() => session.Tiles.SetSolid(kind, solid));
            tilePalette.Added += AddTile;
            var column = new VisualElement();
            column.AddToClassList("scene-column");
            column.Add(ViewBar());
            column.Add(tilePalette);
            var stage = new VisualElement();
            stage.AddToClassList("stage");
            stage.Add(ToolRail());
            stage.Add(scene);
            column.Add(stage);
            inspector = new InspectorPanel(() => preview?.SpriteNames ?? (IReadOnlyList<string>)new string[0], Attempt,
                name => preview?.Picture(name), () => preview?.Space.MeshNames ?? Array.Empty<string>(),
                () => preview?.Space.MaterialNames ?? Array.Empty<string>());
            atlas = new AtlasPanel(SourceFolder, () => preview, () =>
            {
                LoadPreview(true);
                ShowAssets();
                Refresh();
            }, (message, error) => Report(message, error));
            tabs = new TabPanel();
            tabs.Add("Inspector", inspector);
            tabs.Add("Atlas", atlas);
            performance = new PerfPanel(() => (session, preview, scene.Screen, scene.ScreenView));
            tabs.Add("Performance", performance);
            // Measuring costs time, so it happens only while the panel is on show.
            tabs.Shown += _ => MeasureIfShown();
            var right = new Dock("dock-right", 1, 320, TwoPaneSplitViewOrientation.Horizontal, column, tabs);
            var split = new Dock("dock-left", 0, 220, TwoPaneSplitViewOrientation.Horizontal, hierarchy, right);

            problemList = new ListView(problems, 18, () => new Label(), (element, i) =>
            {
                var label = (Label)element;
                label.AddToClassList("row");
                var entity = session.Document.Find(problems[i].EntityId);
                var about = problems[i].EntityId < 0 ? "tilemap" : string.IsNullOrEmpty(entity?.Name) ? "entity" : entity.Name;
                label.text = $"⚠  {about}: {problems[i].Message}";
            });
            problemList.AddToClassList("problems");
            problemList.selectionChanged += _ =>
            {
                if (problemList.selectedIndex < 0 || problemList.selectedIndex >= problems.Count) return;
                session.Select(problems[problemList.selectedIndex].EntityId);
                scene.Frame(true);
            };
            assets = new AssetsPanel(name => preview?.Picture(name));
            assets.Dropped += (entry, at) =>
            {
                if (!scene.worldBound.Contains(at)) return;
                var local = at - scene.worldBound.position;
                if (entry.Kind == AssetKind.Model)
                {
                    PlaceModel(entry.Name, scene.Space.GroundAt(new Unity.Mathematics.float2(local.x, local.y)));
                    return;
                }

                var world = scene.Viewport.ScreenToWorld(new Unity.Mathematics.float2(local.x, local.y));
                if (entry.Kind == AssetKind.Prefab)
                    PlacePrefab(entry.Path.Replace('\\', '/'), world,
                        scene.ThreeD ? scene.Space.GroundAt(new Unity.Mathematics.float2(local.x, local.y)) : (Unity.Mathematics.float3?)null);
                else PlaceSprite(entry.Name, world);
            };
            assets.Chosen += entry =>
            {
                if (entry.Kind == AssetKind.Sprite && scene.Tool.IsTile()) AddTile(entry.Name);
                else if (entry.Kind == AssetKind.Sprite) PlaceSprite(entry.Name, scene.Viewport.Center);
                else if (entry.Kind == AssetKind.Prefab) PlacePrefab(entry.Path.Replace('\\', '/'), scene.Viewport.Center);
                else if (entry.Kind == AssetKind.Scene) Switch(entry.Path.Replace('\\', '/'));
                else if (entry.Kind == AssetKind.Animation) AnimationEditorWindow.OpenFile(entry.Path.Replace('\\', '/'), entry.Name);
                else if (entry.Kind == AssetKind.Effect) EffectEditorWindow.OpenFile(entry.Path.Replace('\\', '/'), entry.Name);
                else if (entry.Kind == AssetKind.Interface) UiDesignerWindow.OpenFile(entry.Path.Replace('\\', '/'));
                else if (entry.Kind == AssetKind.Table) TableEditorWindow.OpenFile(entry.Path.Replace('\\', '/'));
                else if (entry.Kind == AssetKind.Model) PlaceModel(entry.Name, null);
            };
            assets.Import += Import;
            assets.Renamed += RenameAsset;
            assets.ContextRequested += (entry, at) => ShowSceneMenu(AssetItems(entry), at);
            assets.Slice += () => Run("Slice sprite sheet…");
            timeline = new TimelinePanel(Attempt);
            timeline.Posed += () => scene.Redraw();
            scene.Pose = () => timeline.Pose;
            scene.Recorder = (id, mode, handle) =>
                timeline.Recording && session.Document.Find(id).Name == session.Timeline.Clips[timeline.Clip].Entity
                    ? new RecordSession(session.Timeline, timeline.Clip, timeline.Shown, mode, handle,
                        SceneHierarchy.ParentFrame(session.Document, id)) : null;
            scene.SpaceRecorder = id =>
                timeline.Recording && session.Document.Find(id).Name == session.Timeline.Clips[timeline.Clip].Entity
                    ? new RecordSession3D(session.Timeline, timeline.Clip, timeline.Shown) : null;
            console = new ConsolePanel(log);
            lower = new TabPanel();
            lower.Add("Assets", assets);
            lower.Add("Animation", timeline);
            lower.Add("Console", console);
            lower.Shown += panel => timeline.Active = panel == timeline;
            var bottom = new Dock("dock-problems", 1, 320, TwoPaneSplitViewOrientation.Horizontal, lower, problemList);
            bottom.AddToClassList("bottom");
            var whole = new Dock("dock-bottom", 1, 240, TwoPaneSplitViewOrientation.Vertical, split, bottom);
            lower.Foldable = true;
            lower.FoldChanged += folded => whole.Fold(folded, TabBarHeight);
            root.Add(whole);

            var bar = new VisualElement();
            bar.AddToClassList("status");
            status = new Label();
            var spacer = new VisualElement { style = { flexGrow = 1 } };
            statistics = new Label();
            pointer = new Label();
            bar.Add(status);
            bar.Add(spacer);
            bar.Add(statistics);
            bar.Add(pointer);
            root.Add(bar);

            palette = new CommandPalette(() => commands);
            root.Add(palette);
            var picker = new CommandPalette(() => inspector.ComponentChoices(), "Search components") { name = "component-picker" };
            inspector.AddRequested += picker.Open;
            root.Add(picker);
            shortcuts = new CommandPalette(Shortcuts, "Search shortcuts") { name = "shortcut-list" };
            root.Add(shortcuts);
            toasts = new ToastStack();
            root.Add(toasts);

            LoadPreview();
            ShowAssets();
            var scenes = Scenes();
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) scenePath = scenes.FirstOrDefault();
            if (scenePath != null) Load(scenePath, unsavedText, unsavedTiles, unsavedTimeline);
            else Report("There is no .scene.json file in " + SourceFolder + ".");
        }

        // Prefab files may have changed while another window or program was in front.
        private void OnFocus() => Attempt(() => session?.Document.RefreshPrefabs());

        private void OnDisable()
        {
            Application.logMessageReceived -= Logged;
            if (timeline != null) timeline.Playing = false;
            if (scene != null)
            {
                viewCenter = scene.Viewport.Center;
                viewHalfHeight = scene.Viewport.HalfHeight;
            }

            preview?.Dispose();
            preview = null;
        }

        /// <inheritdoc />
        public override void SaveChanges()
        {
            Run("Save");
            if (session == null || !session.IsDirty) base.SaveChanges();
        }

        /// <inheritdoc />
        public override void DiscardChanges()
        {
            unsavedText = null;
            unsavedTiles = null;
            unsavedTimeline = null;
            base.DiscardChanges();
        }

        /// <summary>Puts a sprite into the tile palette, solid, and paints with it.</summary>
        public void AddTile(string sprite)
        {
            if (session == null) return;
            Attempt(() =>
            {
                scene.Brush = session.Tiles.AddKind(sprite, true);
                if (!scene.Tool.IsTile()) UseTool(SceneTool.Paint);
                else ShowPalette();
            });
        }

        private void UseTool(SceneTool tool)
        {
            scene.Tool = tool;
            foreach (var pair in toolButtons) pair.Value.SetValueWithoutNotify(pair.Key == tool);
            ShowPalette();
            scene.Redraw();
        }

        private ToolbarToggle spaceToggle;

        private void ShowSpace(bool shown)
        {
            spaceToggle?.SetValueWithoutNotify(shown);
            scene.ThreeD = shown;
            ShowStatistics();
        }

        private void ShowPalette() => tilePalette.Show(session?.Tiles, scene.Brush, scene.Tool.IsTile());

        // A mesh is placed in space, so the view goes there; without a point it lands where the view looks.
        private void PlaceModel(string name, Unity.Mathematics.float3? at)
        {
            if (session == null) return;
            ShowSpace(true);
            var to = Snapped(at ?? scene.Space.Looked);
            Attempt(() => session.AddSpaceEntity(to, name, preview?.Space.MaterialNames.Contains(name) == true ? name : null));
        }

        // On the grid of the ground, when snapping is on.
        private Unity.Mathematics.float3 Snapped(Unity.Mathematics.float3 at)
        {
            var ground = SceneViewport.Snap(at.xz, scene.SnapStep);
            return new Unity.Mathematics.float3(ground.x, at.y, ground.y);
        }

        private void PlaceSprite(string sprite, Unity.Mathematics.float2 world)
        {
            if (session == null) return;
            if (scene.ThreeD)
            {
                Report("Sprites are 2D: switch off 3D to place one.", true);
                return;
            }

            var at = SceneViewport.Snap(world, scene.SnapStep);
            Attempt(() => session.AddEntity(at.x, at.y, sprite));
        }

        private void ShowAssets() => assets.Show(AssetCatalog.Scan(SourceFolder));

        // ---- renaming and deleting assets

        private const string CodeFolder = "Assets";

        /// <summary>Where deleted assets wait to be restored.</summary>
        internal string TrashFolder = "Library/FlintStudio/Trash";

        /// <summary>How a question is put to whoever uses the window.</summary>
        internal Action<string, string, string, Action> Ask = StudioShell.Confirm;

        private void RenameAsset(AssetEntry entry, string name) => Attempt(() =>
        {
            RequireSaved();
            void Rename() => Attempt(() =>
            {
                var schema = ContentSchemas.Create();
                var uses = AssetOperations.Uses(SourceFolder, entry, schema);
                var path = AssetOperations.Rename(SourceFolder, entry, name, schema).Replace('\\', '/');
                FilesChanged(entry, uses, entry.Path.Replace('\\', '/'), path);
                Report(uses.Count == 0 ? $"Renamed {entry.Name} to {name}."
                    : $"Renamed {entry.Name} to {name} and changed {Count(uses.Count, "file")} that refer to it.");
            });

            var mentions = AssetOperations.CodeMentions(CodeFolder, entry);
            if (mentions.Count == 0) Rename();
            else Ask("Rename " + entry.Name, $"These C# files write '{entry.Name}' and are not changed:\n{Listed(mentions)}", "Rename", Rename);
        });

        private void DeleteAsset(AssetEntry entry) => Attempt(() =>
        {
            RequireSaved();
            var open = entry.Kind == AssetKind.Scene && scenePath != null && SameFile(entry.Path, scenePath);
            var next = Scenes().FirstOrDefault(s => !SameFile(s, entry.Path));
            if (open && next == null) throw new FlintAssetException("This is the only scene: make another one before deleting it.");
            var uses = AssetOperations.Uses(SourceFolder, entry, ContentSchemas.Create());
            var mentions = AssetOperations.CodeMentions(CodeFolder, entry);
            var message = $"Delete the {entry.Kind.ToString().ToLowerInvariant()} '{entry.Name}'?";
            if (uses.Count > 0) message += $"\n\nThese files use it and will miss it:\n{Listed(uses)}";
            if (mentions.Count > 0) message += $"\n\nThese C# files write its name:\n{Listed(mentions)}";
            message += "\n\nEdit ▸ Restore deleted asset brings it back.";
            Ask("Delete " + entry.Name, message, "Delete", () => Attempt(() =>
            {
                AssetOperations.Delete(SourceFolder, entry, TrashFolder);
                if (open) scenePath = next;
                FilesChanged(entry, uses, entry.Path.Replace('\\', '/'), null, open);
                Report($"Deleted {entry.Name}. Edit ▸ Restore deleted asset brings it back.");
            }));
        });

        private void RestoreAsset() => Attempt(() =>
        {
            RequireSaved();
            var name = AssetOperations.Restore(SourceFolder, TrashFolder);
            FilesChanged(null, null, null, null, true);
            Report($"Brought back {name}.");
        });

        // Other windows hold copies of files, and an unsaved one would be written over the change.
        private static void RequireSaved()
        {
            var unsaved = StudioShell.Windows.Where(w => w.hasUnsavedChanges).Select(w => w.saveChangesMessage).ToList();
            if (unsaved.Count > 0)
                throw new FlintAssetException("Save or undo unsaved work first. " + string.Join(" ", unsaved));
        }

        // The scene is read again only when it may show something that changed, for that forgets what could be undone.
        private void FilesChanged(AssetEntry entry, IReadOnlyList<string> uses, string from, string to, bool read = false)
        {
            if (from != null && to != null && scenePath != null && SameFile(scenePath, from))
            {
                scenePath = to;
                read = true;
            }

            read |= entry != null && entry.Kind == AssetKind.Prefab
                    || session != null && uses != null && uses.Any(u => u.EndsWith(".prefab.json", StringComparison.Ordinal)
                        || SameFile(u, scenePath) || SameFile(u, session.TilesPath));
            LoadPreview();
            if (read && scenePath != null) Load(scenePath, null);
            ShowAssets();
            sceneChoice.choices = Scenes().Select(Path.GetFileName).ToList();
            Refresh();
            foreach (var view in StudioShell.Windows.OfType<IFileView>().ToList()) view.ReadAgain(from, to);
#if UNITY_EDITOR
            AssetDatabase.Refresh();
#endif
        }

        private static bool SameFile(string a, string b) => Path.GetFullPath(a) == Path.GetFullPath(b);

        private static string Count(int count, string what) => count == 1 ? $"1 {what}" : $"{count} {what}s";

        private static string Listed(IReadOnlyList<string> files)
        {
            const int most = 8;
            var lines = string.Join("\n", files.Take(most).Select(f => "• " + f.Replace('\\', '/')));
            return files.Count > most ? $"{lines}\n… and {files.Count - most} more" : lines;
        }

        private void Import(string[] files)
        {
            var imported = 0;
            Attempt(() =>
            {
                foreach (var file in files)
                {
                    AssetCatalog.Import(SourceFolder, "sprites", file);
                    imported++;
                }
            });
            if (imported == 0) return;
            Reload();
            Report($"Imported {imported} picture(s) into the sprites atlas.");
        }

        /// <summary>Cuts a sheet into the sprites atlas, with the cell size of the asset panel.</summary>
        internal void SliceSheet(string file) => Attempt(() =>
        {
            var names = SpriteSheet.Slice(SourceFolder, "sprites", file, assets.CellWidth.value, assets.CellHeight.value);
            Reload();
            Report($"Cut {Path.GetFileName(file)} into {names.Count} sprites.");
        });

        // After pictures were added or changed.
        private void Reload()
        {
            LoadPreview();
            ShowAssets();
            Refresh();
        }

        private void NewScene(string template)
        {
            LeavingScene(() => Attempt(() =>
            {
                if (StarterArt.Ensure(SourceFolder)) LoadPreview();
                var path = SceneTemplates.Create(SourceFolder, template, ContentSchemas.Create()).Replace('\\', '/');
                ShowAssets();
                viewHalfHeight = 0;
                Load(path, null);
            }));
        }

        // Runs at once when nothing would be lost, and otherwise once the question is answered with Discard.
        private void LeavingScene(Action leave)
        {
            if (session == null || !session.IsDirty) leave();
            else StudioShell.Confirm("Flint Studio", $"Discard the unsaved changes of {Path.GetFileName(scenePath)}?", "Discard", leave);
        }

        private void ToggleDock(string dock) => rootVisualElement.Q<Dock>(dock).Toggle();

        /// <summary>
        /// Adds the entity of a prefab file to the scene at a world position. One of space goes to
        /// <paramref name="ground"/>, without it to where the 3D view looks, and the view shows space.
        /// </summary>
        internal void PlacePrefab(string path, Unity.Mathematics.float2 at, Unity.Mathematics.float3? ground = null)
        {
            if (session == null) return;
            Attempt(() =>
            {
                if (session.IsSpacePrefab(path))
                {
                    ShowSpace(true);
                    session.AddPrefab(path, Snapped(ground ?? scene.Space.Looked));
                }
                else if (scene.ThreeD)
                {
                    Report("This prefab is 2D: switch off 3D to place it.", true);
                    return;
                }
                else
                {
                    var to = SceneViewport.Snap(at, scene.SnapStep);
                    session.AddPrefab(path, to.x, to.y);
                }

                Report("Placed " + Path.GetFileName(path));
            });
        }

        private void SaveAsPrefab()
        {
            var id = session.Selection[0];
            var path = session.PrefabPath(id, SourceFolder);
            void Save() => Attempt(() =>
            {
                // As in other editors, the entity it was made from becomes its first copy.
                session.LinkToPrefab(id, session.SavePrefab(id, SourceFolder, true));
                assets.Show(AssetCatalog.Scan(SourceFolder));
                Report("Saved " + path);
            });
            if (!File.Exists(path)) Save();
            else StudioShell.Confirm("Flint Studio", $"Write over {Path.GetFileName(path)}?", "Write over", Save);
        }

        private void Copy()
        {
            GUIUtility.systemCopyBuffer = session.CopySelection();
            Report(session.Selection.Count == 1 ? "Copied the entity" : $"Copied {session.Selection.Count} entities");
        }

        /// <summary>Opens the menu of the scene view at a point of the window, for the point of the view under it.</summary>
        internal void OpenSceneMenu(Vector2 at, Vector2 local) => ShowSceneMenu(SceneItems(local), at);

        // What the menu that opens at a point of the scene view offers; greyed out as things are when it opens.
        private IReadOnlyList<SceneMenuItem> SceneItems(Vector2 local)
        {
            var items = new List<SceneMenuItem>
            {
                new SceneMenuItem("Add entity here", true, () => Attempt(() =>
                {
                    var at = new Unity.Mathematics.float2(local.x, local.y);
                    if (scene.ThreeD)
                    {
                        session.AddSpaceEntity(Snapped(scene.Space.GroundAt(at)));
                        return;
                    }

                    var world = SceneViewport.Snap(scene.Viewport.ScreenToWorld(at), scene.SnapStep);
                    session.AddEntity(world.x, world.y);
                })),
                new SceneMenuItem("Paste here", GUIUtility.systemCopyBuffer.Contains("flint.scene"), () => Attempt(() =>
                {
                    var at = new Unity.Mathematics.float2(local.x, local.y);
                    if (scene.ThreeD) session.PasteAt(GUIUtility.systemCopyBuffer, Snapped(scene.Space.GroundAt(at)));
                    else session.PasteAt(GUIUtility.systemCopyBuffer, SceneViewport.Snap(scene.Viewport.ScreenToWorld(at), scene.SnapStep));
                })),
            };
            foreach (var name in new[] { null, "Rename", "Cut", "Copy", "Duplicate", "Delete", null, "Frame selection", "Frame whole scene", "Show all hidden" })
            {
                if (name == null)
                {
                    items.Add(default);
                    continue;
                }

                var command = commands.First(c => c.Name == name);
                items.Add(new SceneMenuItem(name, command.CanRun(), () => Run(command.Name)));
            }

            return items;
        }

        private IReadOnlyList<SceneMenuItem> AssetItems(AssetEntry entry)
        {
            var placed = entry.Kind == AssetKind.Sprite || entry.Kind == AssetKind.Prefab || entry.Kind == AssetKind.Model;
            var opened = entry.Kind == AssetKind.Scene || entry.Kind == AssetKind.Animation || entry.Kind == AssetKind.Effect
                         || entry.Kind == AssetKind.Interface || entry.Kind == AssetKind.Table;
            var items = new List<SceneMenuItem>();
            if (placed || opened)
            {
                items.Add(new SceneMenuItem(placed ? "Place in the scene" : "Open", session != null, () => assets.Choose(entry)));
                items.Add(default);
            }

            if (AssetOperations.HasOwnFile(entry.Kind))
            {
                items.Add(new SceneMenuItem("Rename…", true, () => assets.BeginRename(entry)));
                items.Add(new SceneMenuItem("Delete", true, () => DeleteAsset(entry)));
                items.Add(default);
            }

            items.Add(new SceneMenuItem("Copy name", true, () => GUIUtility.systemCopyBuffer = entry.Name));
            items.Add(new SceneMenuItem("Open its folder", true,
                () => Application.OpenURL(new Uri(Path.GetDirectoryName(Path.GetFullPath(entry.Path))).AbsoluteUri)));
            return items;
        }

        private void DropDown(IReadOnlyList<SceneMenuItem> items, Vector2 at)
        {
            var menu = new GenericMenu();
            foreach (var item in items)
                if (item.Title == null) menu.AddSeparator(string.Empty);
                else if (item.Enabled) menu.AddItem(new GUIContent(item.Title), false, () => item.Run());
                else menu.AddDisabledItem(new GUIContent(item.Title));
            menu.DropDown(new Rect(at, Vector2.zero));
        }

        // Every command with keys, and what the pointer does in the scene view, which no command names.
        private IReadOnlyList<StudioCommand> Shortcuts()
        {
            var list = commands.Where(c => c.Shortcut.Length > 0).ToList();
            foreach (var (what, how) in new[]
            {
                ("Every command", "⌘K"), ("Zoom the scene", "wheel"), ("Pan the scene", "right drag"), ("Orbit in 3D", "right drag"),
                ("Add to the selection", "⇧ click"), ("Snap the other way while dragging", "hold ⌘"), ("Nudge the selection", "arrows"),
                ("Menu of the scene", "right click"),
            })
                list.Add(new StudioCommand(what, how, () => { }, () => false));
            return list;
        }

        private VisualElement MenuBar()
        {
            var bar = new VisualElement { name = "menu-bar" };
            bar.AddToClassList("menu-bar");
            foreach (var menu in StudioMenus.All)
            {
                var shown = menu;
                var button = new Button { name = "menu-" + menu.Title.ToLowerInvariant(), text = menu.Title };
                button.AddToClassList("menu-title");
                button.clicked += () => OpenMenu(shown.Commands(commands.Select(c => c.Name).ToList()), button.worldBound);
                bar.Add(button);
            }

            return bar;
        }

        // A menu of commands by name; those that make no sense now are greyed out.
        private void OpenMenu(IReadOnlyList<string> names, Rect at)
        {
            var menu = new GenericMenu();
            foreach (var name in names)
            {
                if (name == null)
                {
                    menu.AddSeparator(string.Empty);
                    continue;
                }

                var command = commands.First(c => c.Name == name);
                var label = new GUIContent(command.Shortcut.Length == 0 ? name : $"{name}    {command.Shortcut}");
                if (command.CanRun()) menu.AddItem(label, false, () => Run(command.Name));
                else menu.AddDisabledItem(label);
            }

            menu.DropDown(at);
        }

        private VisualElement Toolbar()
        {
            var bar = new VisualElement();
            bar.AddToClassList("toolbar");
            sceneChoice = new DropdownField { tooltip = "Scene file" };
            sceneChoice.style.width = 180;
            sceneChoice.RegisterValueChangedCallback(e => Switch(SourceFolder + "/" + e.newValue));
            bar.Add(sceneChoice);
            var create = new Button { text = "New ▾", tooltip = "New scene from a genre template" };
            create.clicked += () =>
            {
                var menu = new GenericMenu();
                foreach (var template in SceneTemplates.All)
                {
                    var id = template.Id;
                    menu.AddItem(new GUIContent(template.Title, template.Description), false, () => NewScene(id));
                }

                menu.DropDown(create.worldBound);
            };
            bar.Add(create);
            save = Button("Save", "⌘S", "Save");
            undo = Button("↶ Undo", "⌘Z", "Undo");
            redo = Button("↷ Redo", "⇧⌘Z", "Redo");
            bar.Add(save);
            bar.Add(undo);
            bar.Add(redo);
            unsaved = new Label("● Unsaved") { name = "unsaved-mark" };
            unsaved.AddToClassList("unsaved-mark");
            unsaved.style.visibility = Visibility.Hidden;
            bar.Add(unsaved);
            var spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            bar.Add(spacer);
            bar.Add(new Button(() => palette.Open()) { text = "⌘K  Commands" });
            bar.Add(new Button(() => Run("Run game")) { text = "Run game", tooltip = "Save, compile and play the main scene with the game's own code" });
            var play = new Button(() => Run("Play")) { text = "▶  Play scene", tooltip = "Save, compile and try this scene: arrows steer the entity called player  ⌥⌘P" };
            play.AddToClassList("play");
            bar.Add(play);
            return bar;
        }

        private VisualElement ToolRail()
        {
            var rail = new VisualElement();
            rail.AddToClassList("tool-rail");
            toolButtons.Clear();
            foreach (var (tool, key) in Tools)
            {
                var button = new ToolbarToggle { tooltip = $"{ShortNames[(int)tool]}  ({key})", value = tool == SceneTool.Select };
                button.AddToClassList("tool");
                var chosen = tool;
                button.RegisterValueChangedCallback(_ => UseTool(chosen));
                // Its own element: the toggle's text sits beside a check mark that is not shown.
                var face = new VisualElement { pickingMode = PickingMode.Ignore };
                face.AddToClassList("tool-face");
                face.Add(new ToolIcon(tool));
                var letter = new Label(key) { pickingMode = PickingMode.Ignore };
                letter.AddToClassList("tool-key");
                face.Add(letter);
                button.Add(face);
                toolButtons[tool] = button;
                // A gap sets the tile tools apart from the entity tools.
                if (tool == SceneTool.Paint) button.AddToClassList("tool-group");
                rail.Add(button);
            }

            return rail;
        }

        // What the view shows: the device frame on the left, grid helpers on the right.
        private VisualElement ViewBar()
        {
            var bar = new VisualElement();
            bar.AddToClassList("view-bar");
            const string off = "No screen frame";
            var titles = new List<string> { off };
            titles.AddRange(DeviceScreen.All.Select(s => s.Title));
            var chosen = DeviceScreen.Find(screenId);
            var picker = new DropdownField(titles, chosen == null ? off : chosen.Title)
                { name = "screen", tooltip = "Frame what a device shows when the game's camera starts" };
            var turn = new ToolbarToggle { name = "landscape", text = "Sideways", value = screenLandscape };
            var height = new FloatField("Height")
                { name = "view-height", value = screenHeight, tooltip = "How many world units the game's camera shows from top to bottom" };

            void Apply()
            {
                var screen = DeviceScreen.Find(screenId);
                turn.SetEnabled(screen != null && screen.CanTurn);
                height.SetEnabled(screen != null);
                scene.ShowScreen(screen, screenLandscape, screenHeight);
                ShowStatistics();
                MeasureIfShown();
            }

            picker.RegisterValueChangedCallback(e =>
            {
                screenId = DeviceScreen.All.FirstOrDefault(s => s.Title == e.newValue)?.Id;
                Apply();
            });
            turn.RegisterValueChangedCallback(e => { screenLandscape = e.newValue; Apply(); });
            height.RegisterValueChangedCallback(e =>
            {
                if (!(e.newValue > 0) || float.IsInfinity(e.newValue))
                {
                    height.SetValueWithoutNotify(screenHeight);
                    return;
                }

                screenHeight = e.newValue;
                Apply();
            });
            bar.Add(picker);
            bar.Add(turn);
            bar.Add(height);
            bar.Add(Button("Frame screen", "⇧S", "Frame screen"));
            var spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            bar.Add(spacer);
            bar.Add(Button("Frame", "F", "Frame selection"));
            var snap = new DropdownField(Snaps.Select(s => s.label).ToList(), 0) { tooltip = "Grid snapping; hold ⌘ while dragging for the opposite" };
            snap.RegisterValueChangedCallback(e => { scene.SnapStep = Snaps.First(s => s.label == e.newValue).step; scene.Redraw(); });
            bar.Add(snap);
            spaceToggle = new ToolbarToggle { text = "3D", tooltip = "Show the 3D entities from a camera that orbits" };
            spaceToggle.RegisterValueChangedCallback(e => ShowSpace(e.newValue));
            bar.Add(spaceToggle);
            var grid = new ToolbarToggle { text = "Grid", value = true };
            grid.RegisterValueChangedCallback(e => { scene.Grid = e.newValue; scene.Redraw(); });
            bar.Add(grid);
            Apply();
            return bar;
        }

        private void MeasureIfShown()
        {
            if (performance != null && tabs.Current == performance) performance.Refresh();
        }

        private ToolbarButton Button(string text, string shortcut, string command) =>
            new ToolbarButton(() => Run(command)) { text = text, tooltip = $"{command}  {shortcut}" };

        internal List<StudioCommand> CreateCommands()
        {
            bool Open() => session != null;
            bool Selected() => session != null && session.Selection.Count > 0;
            bool Linked() => Selected() && session.Selection.Any(id => session.Document.Find(id).Prefab != null);
            var list = new List<StudioCommand>
            {
                new StudioCommand("Save", "⌘S", () => Attempt(() => { session.Save(); Report("Saved " + scenePath); }), Open),
                new StudioCommand("Undo", "⌘Z", () => session.Undo(), () => Open() && session.CanUndo),
                new StudioCommand("Redo", "⇧⌘Z", () => session.Redo(), () => Open() && session.CanRedo),
                new StudioCommand("Add entity", "⇧⌘N", () => Attempt(() =>
                {
                    if (scene.ThreeD)
                    {
                        session.AddSpaceEntity(Snapped(scene.Space.Looked));
                        return;
                    }

                    var at = SceneViewport.Snap(scene.Viewport.Center, scene.SnapStep);
                    session.AddEntity(at.x, at.y);
                }), Open),
                new StudioCommand("Keyboard shortcuts", "⌘/", () => shortcuts.Open()),
                new StudioCommand("Rename", "F2", () => hierarchy.BeginRename(session.Selection[0]), () => Selected() && session.Selection.Count == 1),
                new StudioCommand("Cut", "⌘X", () => Attempt(() => GUIUtility.systemCopyBuffer = session.CutSelection()), Selected),
                new StudioCommand("Copy", "⌘C", Copy, Selected),
                new StudioCommand("Paste", "⌘V", () => Attempt(() => session.Paste(GUIUtility.systemCopyBuffer)), Open),
                new StudioCommand("Duplicate", "⌘D", () => Attempt(session.DuplicateSelection), Selected),
                new StudioCommand("Delete", "⌫", () => Attempt(session.DeleteSelection), Selected),
                new StudioCommand("Select all entities", "⌘A", () => session.SelectAll(), Open),
                new StudioCommand("Restore deleted asset", "", RestoreAsset, () => AssetOperations.LatestDeleted(TrashFolder) != null),
                new StudioCommand("Parent selection", "", () => Attempt(session.ParentSelection),
                    () => Selected() && session.Selection.Count > 1),
                new StudioCommand("Unparent", "", () => Attempt(session.UnparentSelection), Selected),
                new StudioCommand("Save as prefab", "", SaveAsPrefab, () => Selected() && session.Selection.Count == 1),
                new StudioCommand("Apply to prefab", "", () => Attempt(() => Report("Saved " + session.ApplyToPrefab(session.Selection[0]))),
                    () => Linked() && session.Selection.Count == 1),
                new StudioCommand("Revert to prefab", "", () => Attempt(session.RevertSelectionToPrefab), Linked),
                new StudioCommand("Unpack prefab", "", () => Attempt(session.UnpackSelection), Linked),
                new StudioCommand("Hide selection", "", () =>
                {
                    foreach (var id in session.Selection.ToArray())
                        if (!session.IsHidden(id)) session.ToggleHidden(id);
                }, Selected),
                new StudioCommand("Show all hidden", "", () => session.ShowAll(), () => Open() && session.AnyHidden),
                new StudioCommand("Frame selection", "F", () => scene.Frame(true), Open),
                new StudioCommand("View: 3D", "", () => ShowSpace(!scene.ThreeD), Open),
                new StudioCommand("Frame whole scene", "⇧F", () => scene.Frame(false), Open),
                new StudioCommand("Frame screen", "⇧S", () =>
                {
                    var view = scene.ScreenView;
                    if (view.HasValue) scene.Viewport.Frame(view.Value, 1.15f);
                    scene.Redraw();
                }, () => Open() && scene.ScreenView.HasValue),
                new StudioCommand("Open UI designer", "", () => UiDesignerWindow.Open()),
                new StudioCommand("Open animation editor", "", () => AnimationEditorWindow.Open()),
                new StudioCommand("Open effect editor", "", () => EffectEditorWindow.Open()),
                new StudioCommand("Open table editor", "", () => TableEditorWindow.Open()),
                new StudioCommand("Open sorting layers", "", () => LayersWindow.Open()),
                new StudioCommand("Open mixer", "", () => MixerWindow.Open()),
                new StudioCommand("Open input map", "", () => InputMapWindow.Open()),
                new StudioCommand("Reload sprites", "", Reload),
                new StudioCommand("Toggle hierarchy", "", () => ToggleDock("dock-left")),
                new StudioCommand("Toggle inspector", "", () => ToggleDock("dock-right")),
                new StudioCommand("Toggle assets", "", () => ToggleDock("dock-bottom")),
                new StudioCommand("Show inspector", "", () => tabs.Show(inspector)),
                new StudioCommand("Show assets", "", () => lower.Show(assets)),
                new StudioCommand("Show animation", "", () => lower.Show(timeline)),
                new StudioCommand("Show console", "", () => lower.Show(console)),
                new StudioCommand("Show performance", "", () => tabs.Show(performance)),
                new StudioCommand("Show atlas", "", () =>
                {
                    tabs.Show(atlas);
                    atlas.Refresh();
                }),
                new StudioCommand("Import picture…", "", () =>
                {
                    StudioShell.PickPicture(file => Import(new[] { file }));
                }),
                new StudioCommand("Slice sprite sheet…", "", () => StudioShell.PickPicture(SliceSheet)),
                new StudioCommand("Reload scene from disk", "", () => Load(scenePath, null), () => Open() && !session.IsDirty),
                new StudioCommand("Play", "⌥⌘P", PlayScene, Open),
                new StudioCommand("Run game", "", RunGame, Open),
            };
            foreach (var (tool, key) in Tools)
            {
                var chosen = tool;
                list.Add(new StudioCommand("Tool: " + tool, key, () => UseTool(chosen), Open));
            }

            foreach (var template in SceneTemplates.All)
            {
                var id = template.Id;
                list.Add(new StudioCommand("New scene: " + template.Title, "", () => NewScene(id)));
            }

            return list;
        }

        /// <summary>Opens another scene file, after asking about unsaved changes.</summary>
        internal void OpenScene(string path) => Switch(path.Replace('\\', '/'));

        internal SceneViewPanel SceneView => scene;

        // How the menu of the scene view is put on screen.
        internal Action<IReadOnlyList<SceneMenuItem>, Vector2> ShowSceneMenu;

        internal void Run(string name)
        {
            var command = commands?.FirstOrDefault(c => c.Name == name);
            if (command != null && command.CanRun()) command.Run();
        }

        // Runs an edit and shows why it was refused instead of throwing into the console.
        private void Attempt(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception) when (exception is FlintAssetException || exception is IOException)
            {
                Report(exception.Message, true);
                inspector.Refresh();
            }
        }

        private static List<string> Scenes() => Directory.Exists(SourceFolder)
            ? Directory.GetFiles(SourceFolder, "*.scene.json").Select(p => p.Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal).ToList()
            : new List<string>();

        // With strict, a refused source folder is thrown to the caller, which puts it right.
        private void LoadPreview(bool strict = false)
        {
            preview?.Dispose();
            preview = null;
            try
            {
                preview = new ScenePreview(SourceFolder);
                atlas?.Refresh();
            }
            catch (Exception exception) when (!strict)
            {
                Debug.LogException(exception);
                Report("The sprites could not be loaded: " + exception.Message, true);
            }
        }

        private void Switch(string path)
        {
            if (path == scenePath) return;
            sceneChoice.SetValueWithoutNotify(Path.GetFileName(scenePath));
            LeavingScene(() =>
            {
                viewHalfHeight = 0;
                Load(path, null);
            });
        }

        private void Load(string path, string restore, string restoreTiles = null, string restoreTimeline = null)
        {
            Attempt(() =>
            {
                var schema = ContentSchemas.Create();
                // The content compiler reads prefabs from the source folder, so the Studio does too.
                var next = StudioSession.Open(path, schema, SourceFolder);
                if (!string.IsNullOrEmpty(restore) || !string.IsNullOrEmpty(restoreTiles) || !string.IsNullOrEmpty(restoreTimeline))
                {
                    // Unsaved work of before a script reload, against what the files hold now.
                    var document = string.IsNullOrEmpty(restore) ? next.Document
                        : SceneDocument.Restore(restore, File.ReadAllText(path), schema, SourceFolder);
                    var tiles = string.IsNullOrEmpty(restoreTiles) ? next.Tiles
                        : TilemapDocument.Restore(restoreTiles,
                            File.Exists(next.TilesPath) ? File.ReadAllText(next.TilesPath) : TilemapDocument.Empty().ToJson());
                    var clips = string.IsNullOrEmpty(restoreTimeline) ? next.Timeline
                        : TimelineDocument.Restore(restoreTimeline,
                            File.Exists(next.TimelinePath) ? File.ReadAllText(next.TimelinePath) : TimelineDocument.Empty().ToJson());
                    next = new StudioSession(document, path, tiles, clips);
                }
                scenePath = path;
                session = next;
                session.Changed += Refresh;
                sceneChoice.choices = Scenes().Select(Path.GetFileName).ToList();
                sceneChoice.SetValueWithoutNotify(Path.GetFileName(path));
                scene.Brush = 0;
                hierarchy.Show(session);
                inspector.Show(session);
                timeline.Show(session);
                scene.Viewport.Center = viewCenter;
                scene.Viewport.HalfHeight = viewHalfHeight > 0 ? viewHalfHeight : 16;
                scene.Space.Reset();
                ShowSpace(SceneSpace.Has3D(session.Document));
                scene.Show(session);
                Report("Opened " + path, note: false);
                Refresh();
                if (viewHalfHeight <= 0) scene.schedule.Execute(() => scene.Frame(false));
            });
        }

        private void Refresh()
        {
            if (session == null) return;
            var document = session.Document;
            unsavedText = document.IsDirty ? document.ToJson() : null;
            unsavedTiles = session.Tiles.IsDirty ? session.Tiles.ToJson() : null;
            unsavedTimeline = session.Timeline.IsDirty ? session.Timeline.ToJson() : null;
            hasUnsavedChanges = session.IsDirty;
            ShowPalette();
            saveChangesMessage = $"{Path.GetFileName(scenePath)} has unsaved changes.";
            hierarchy.Refresh();
            inspector.Refresh();
            timeline.Refresh();
            scene.Redraw();
            save.SetEnabled(session.IsDirty);
            unsaved.style.visibility = session.IsDirty ? Visibility.Visible : Visibility.Hidden;
            undo.SetEnabled(session.CanUndo);
            redo.SetEnabled(session.CanRedo);
            undo.tooltip = session.CanUndo ? $"Undo {session.UndoName}  ⌘Z" : "Nothing to undo";
            redo.tooltip = session.CanRedo ? $"Redo {session.RedoName}  ⇧⌘Z" : "Nothing to redo";
            problems.Clear();
            if (preview != null) problems.AddRange(session.Problems(name => preview.Info(name) != null, name => preview.Space.Knows(name),
                name => preview.Space.MaterialNames.Contains(name)));
            problemList.RefreshItems();
            problemList.style.display = problems.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            MeasureIfShown();
            ShowStatistics();
        }

        private void ShowStatistics()
        {
            if (session == null || statistics == null) return;
            var tiles = 0;
            for (var y = 0; y < session.Tiles.Size.y; y++)
            for (var x = 0; x < session.Tiles.Size.x; x++)
                if (session.Tiles.KindAt(session.Tiles.Min + new Unity.Mathematics.int2(x, y)) >= 0) tiles++;
            var seen = scene.ThreeD && preview != null
                ? $"{preview.Space.InstanceCount} meshes in view · {preview.Space.DrawCalls}/10 draw calls · "
                : $"{preview?.QuadCount ?? 0} sprites in view · {preview?.DrawCalls ?? 0}/10 draw calls · ";
            statistics.text = $"{session.Document.Entities.Count} entities · {tiles} tiles · {session.Selection.Count} selected · "
                              + seen
                              + (problems.Count == 0 ? "no problems" : $"{problems.Count} problem(s)");
        }

        private void Logged(string message, string trace, LogType type) => log.Add(
            type == LogType.Log ? ConsoleLevel.Info : type == LogType.Warning ? ConsoleLevel.Warning : ConsoleLevel.Error, message, trace);

        // With a note, it is also shown over the editor for a moment.
        private void Report(string message, bool error = false, bool note = true)
        {
            log.Add(error ? ConsoleLevel.Error : ConsoleLevel.Info, message);
            if (note) toasts?.Show(message, error);
            if (status == null) return;
            status.text = message;
            status.EnableInClassList("error", error);
        }

        // The scene is saved and compiled first, so play mode never loses or misses an edit.
        private void PlayScene()
        {
            Attempt(() =>
            {
                if (session.IsDirty) session.Save();
                ContentCompiler.CompileGame();
                ScenePlayer.Play(Path.GetFileNameWithoutExtension(scenePath) + ".bytes");
            });
        }

        private void RunGame()
        {
            Attempt(() =>
            {
                if (session.IsDirty) session.Save();
                ContentCompiler.CompileGame();
#if UNITY_EDITOR
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(SceneBootstrap.MainScenePath);
                EditorApplication.EnterPlaymode();
#else
                // The game's own code needs Unity to compile it: the application has that done and starts the game.
                StudioShell.Host.RunGame(Path.GetFileNameWithoutExtension(scenePath));
#endif
            });
        }

#if !UNITY_EDITOR
        internal override bool Shortcut(string command)
        {
            if (command == "Command palette") palette?.Open();
            else Run(command);
            return true;
        }
#endif

#if UNITY_EDITOR
        // Context shortcuts win over the editor's global ones while the window has focus.
        [Shortcut("Flint Studio/Save", typeof(StudioWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Run("Save");
        [Shortcut("Flint Studio/Undo", typeof(StudioWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Run("Undo");
        [Shortcut("Flint Studio/Redo", typeof(StudioWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Run("Redo");
        [Shortcut("Flint Studio/Add Entity", typeof(StudioWindow), KeyCode.N, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void AddShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Run("Add entity");
        // In a text field these keys are the field's own.
        [Shortcut("Flint Studio/Copy", typeof(StudioWindow), KeyCode.C, ShortcutModifiers.Action)]
        private static void CopyShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Edit("Copy");
        [Shortcut("Flint Studio/Cut", typeof(StudioWindow), KeyCode.X, ShortcutModifiers.Action)]
        private static void CutShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Edit("Cut");
        [Shortcut("Flint Studio/Paste", typeof(StudioWindow), KeyCode.V, ShortcutModifiers.Action)]
        private static void PasteShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Edit("Paste");

        private void Edit(string command)
        {
            if (!(rootVisualElement.focusController?.focusedElement is TextField)) Run(command);
        }

        [Shortcut("Flint Studio/Duplicate", typeof(StudioWindow), KeyCode.D, ShortcutModifiers.Action)]
        private static void DuplicateShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Run("Duplicate");
        [Shortcut("Flint Studio/Delete", typeof(StudioWindow), KeyCode.Backspace, ShortcutModifiers.Action)]
        private static void DeleteShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Run("Delete");
        [Shortcut("Flint Studio/Select All", typeof(StudioWindow), KeyCode.A, ShortcutModifiers.Action)]
        private static void SelectAllShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Run("Select all entities");
        [Shortcut("Flint Studio/Command Palette", typeof(StudioWindow), KeyCode.K, ShortcutModifiers.Action)]
        private static void PaletteShortcut(ShortcutArguments a) => ((StudioWindow)a.context).palette?.Open();
        [Shortcut("Flint Studio/Keyboard Shortcuts", typeof(StudioWindow), KeyCode.Slash, ShortcutModifiers.Action)]
        private static void ShortcutsShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Run("Keyboard shortcuts");
        [Shortcut("Flint Studio/Play", typeof(StudioWindow), KeyCode.P, ShortcutModifiers.Action | ShortcutModifiers.Alt)]
        private static void PlayShortcut(ShortcutArguments a) => ((StudioWindow)a.context).Run("Play");
#endif

        private void OnKey(KeyDownEvent e)
        {
            // Typing into a field is not a command.
            if (palette.IsOpen || e.target is TextElement) return;
            var step = Mathf.Max(scene.SnapStep, 0.0625f);
            // While a name is typed, Return belongs to its field.
            var returnInTheList = !hierarchy.Renaming && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                                  && e.target is VisualElement at && hierarchy.Contains(at);
            if (e.actionKey && e.keyCode == KeyCode.Slash) Run("Keyboard shortcuts");
            else if (e.keyCode == KeyCode.F2 || returnInTheList) Run("Rename");
            else if (e.keyCode == KeyCode.F) Run(e.shiftKey ? "Frame whole scene" : "Frame selection");
            else if (e.keyCode == KeyCode.S && e.shiftKey && !e.actionKey) Run("Frame screen");
            else if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) Run("Delete");
            else if (!e.actionKey && Tools.Any(t => t.key == e.keyCode.ToString())) UseTool(Tools.First(t => t.key == e.keyCode.ToString()).tool);
            else if (e.keyCode == KeyCode.LeftArrow && e.target == scene) Nudge(-step, 0, 0);
            else if (e.keyCode == KeyCode.RightArrow && e.target == scene) Nudge(step, 0, 0);
            else if (e.keyCode == KeyCode.UpArrow && e.target == scene) Nudge(0, 0, step);
            else if (e.keyCode == KeyCode.DownArrow && e.target == scene) Nudge(0, 0, -step);
            else return;
            e.StopPropagation();
        }

        // In space the arrows move over the ground: up is away along z.
        private void Nudge(float x, float y, float z)
        {
            if (scene.ThreeD) Attempt(() => session.NudgeSpace(new Unity.Mathematics.float3(x, y, z)));
            else Attempt(() => session.Nudge(x, y + z));
        }

        private void OnEnable()
        {
            rootVisualElement.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            Application.logMessageReceived += Logged;
        }
    }
}
